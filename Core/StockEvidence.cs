using System;
using System.Collections.Generic;
using System.Globalization;

namespace ProbablyAccountant
{
    // A physical count can prove an addition/removal and a valuation basis.
    // It cannot prove a cash payment, a recipe or a gift. Keep the immutable
    // voucher and its suspense leg. These links are rebuilt on every restore.
    internal enum CountNote : byte
    {
        None, Addition, Removal, Stored, SameItem, OldMemo, Unpriced, OldEnergy, Partial, Repriced
    }

    internal static class StockEvidence
    {
        internal static bool IsStock(A a)=>a==A.Goods || a==A.Raw || a==A.Wip || a==A.Energy;

        // Both sides cancel in cash minus profit. Neither side is a source or
        // use of cash. Apply per line, including for a mixed voucher.
        internal static bool CountPair(Line line)
        {
            if(line.Flow!=Flow.None) return false;
            A other=line.Credit==A.Suspense?line.Debit:line.Debit==A.Suspense?line.Credit:A.Cash;
            return IsStock(other) || other==A.Equipment;
        }
        internal static bool OpeningCorrection(Entry e,Line line)=>line.Flow==Flow.None &&
            line.Debit==A.Suspense && line.Credit==A.Capital && e.Kind==Kind.Post &&
            e.Id.StartsWith("stock.correction/",StringComparison.Ordinal);
        internal static bool Classified(Entry e)=>e.Counted==CountNote.Addition ||
            e.Counted==CountNote.Removal || e.Counted==CountNote.Stored ||
            e.Counted==CountNote.SameItem || e.Counted==CountNote.OldMemo || e.Counted==CountNote.Repriced;
        internal static bool Group(Entry e)=>e.Counted!=CountNote.None;
        internal static bool Extra(Entry e)=>e.Counted==CountNote.OldMemo;

        // A cost warning does not mean the cash receipt itself is untracked.
        // Use only the voucher's own evidence, never a later sale price.
        internal static string Explanation(Entry e)
        {
            switch(e.Counted)
            {
                case CountNote.Addition: return "explainCountBasis";
                case CountNote.Removal: return "explainCountDisposal";
                case CountNote.OldMemo: return "explainCountMemo";
                case CountNote.SameItem: return "explainMatchBasis";
                case CountNote.Stored: return "explainCountEnergy";
                case CountNote.Repriced: return "explainPriceRemaining";
                case CountNote.OldEnergy: return "explainPriorEnergy";
                case CountNote.Unpriced: return "explainNoCountPrice";
                case CountNote.Partial: return "explainCountPartial";
            }
            if(e.ProvisionalSale) return e.HasSaleCost?"explainSalePartial":"explainSaleNoCost";
            if(!e.Missing) return null;
            if(e.Id.StartsWith("power.draw#",StringComparison.Ordinal) ||
                e.Id.StartsWith("power.production#",StringComparison.Ordinal) ||
                e.Id.StartsWith("power.batch/",StringComparison.Ordinal)) return "explainPowerPartial";
            if(e.Id.StartsWith("material.transfer#",StringComparison.Ordinal)) return "explainTransferPartial";
            if(e.Kind==Kind.Start || e.Kind==Kind.Finish) return "explainProcessPartial";
            return null;
        }

        internal static bool LotKey(string detail,out string key,out decimal units)
        {
            units=0; key=null;
            if(string.IsNullOrEmpty(detail) || Book.MultipleDetails(detail)) return false;
            int split=detail.LastIndexOf(" ×",StringComparison.Ordinal);
            if(split<=0 || !decimal.TryParse(detail.Substring(split+2),NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture,out units) || units<=0) return false;
            key=detail.Substring(0,split);
            string body=key.StartsWith("power/",StringComparison.Ordinal)?key.Substring(6):key;
            if(body.StartsWith("pool/",StringComparison.Ordinal)) return body.Length>5;
            if(!body.StartsWith("item/",StringComparison.Ordinal)) return false;
            int at=body.IndexOf('/',5);
            return at>5 && at+1<body.Length && int.TryParse(body.Substring(5,at-5),NumberStyles.None,
                CultureInfo.InvariantCulture,out int id) && id>0;
        }
    }

    internal sealed partial class Book
    {
        // Some older counts recorded charge units without a cost. A later
        // physical count can price what remains, never what was already used.
        // No pooling, additional receipts, restarted history or known basis.
        internal bool PriceRemaining(Part power,decimal value)
        {
            string key=power.Key;
            if(value<0 || power.Account!=A.Energy || !key.StartsWith("power/item/",StringComparison.Ordinal) ||
                !Lots.TryGetValue(key,out var lot) || lot.Type!=power.Type || lot.Account!=A.Energy ||
                lot.Cost!=0 || lot.Reserve!=0 || !lot.Missing || lot.Qty!=power.Qty || lot.Qty<=0) return false;
            int receipt=0;
            decimal left=0;
            foreach(int i in MentionIndices(key,0,Journal.Count))
            {
                var e=Journal[i];
                if(receipt==0)
                {
                    if(e.Counted!=CountNote.OldEnergy || e.Day>=Day ||
                        !StockEvidence.LotKey(e.Item,out string k,out left) || k!=key) return false;
                    receipt=i+1;
                    continue;
                }
                string detail=e.Item;
                if(e.Kind==Kind.Start && e.Id.StartsWith("power.production#",StringComparison.Ordinal))
                {
                    int arrow=detail.IndexOf(" ← ",StringComparison.Ordinal);
                    if(arrow<=0) return false;
                    detail=detail.Substring(arrow+3);
                }
                else if(e.Kind!=Kind.Use || !e.Id.StartsWith("power.draw#",StringComparison.Ordinal)) return false;
                if(e.Lines.Count!=0 || !e.Missing || !StockEvidence.LotKey(detail,out string used,out decimal units) ||
                    used!=key || units>=left) return false;
                left-=units;
            }
            if(receipt==0 || left!=lot.Qty) return false;
            for(int i=Journal.Count-1;i>=receipt;i--)
                if(Journal[i].Kind==Kind.Gap) return false;
            Record(Id("energy.remaining/"+receipt.ToString(CultureInfo.InvariantCulture)),Kind.Base,key,d=>{
                var basis=d.Get(key);
                basis.Cost=Round(value);
                basis.Missing=false;
                basis.Estimated=d.E.Estimated=true;
                d.Pair(A.Energy,A.Suspense,basis.Cost,Flow.None,key);
            });
            return true;
        }

        // Only individually numbered count receipts can be matched to a
        // later removal. Any intervening mention, including a free disposal,
        // invalidates the link. A new day never changes the earlier receipt.
        Dictionary<string,int> countedItems;
        decimal countedBalance;
        void IndexCount(Entry entry,int next)
        {
            entry.Counted=CountNote.None;
            entry.RelatedVoucher=0;
            if(entry.Kind==Kind.Gap)
            {
                countedItems=null;
                countedBalance=0;
                return;
            }
            bool Starts(string source)=>entry.Id.StartsWith(source+"#",StringComparison.Ordinal);
            bool receipt=entry.Kind==Kind.Base && (Starts("inventory.in") || Starts("material.basis"));
            bool energy=entry.Kind==Kind.Base && Starts("energy.base");
            bool oldCharge=entry.Kind==Kind.Adjust && Starts("energy.in");
            bool partial=entry.Kind==Kind.Use && Starts("inventory.partial");
            bool removal=partial || entry.Kind==Kind.Use && Starts("inventory.out");
            string key=null;
            decimal units=0;
            int before=0;
            if((receipt || removal || energy || oldCharge) && StockEvidence.LotKey(entry.Item,out key,out units))
            {
                var line=entry.Lines.Count==1?entry.Lines[0]:null;
                bool measured=line!=null && line.Item==key && line.Amount>0 && StockEvidence.CountPair(line);
                if(energy && key.StartsWith("power/",StringComparison.Ordinal) && entry.Estimated &&
                    (measured && line.Debit==A.Energy || entry.Lines.Count==0 && !entry.Missing))
                    entry.Counted=CountNote.Stored;
                else if(receipt && entry.Estimated && measured && line.Credit==A.Suspense)
                    entry.Counted=CountNote.Addition;
                else if(receipt && entry.Lines.Count==0 && entry.Missing)
                    entry.Counted=CountNote.Unpriced;
                else if(oldCharge && entry.Lines.Count==0 && key.StartsWith("power/",StringComparison.Ordinal))
                    entry.Counted=CountNote.OldEnergy;
                else if(removal && (measured && line.Debit==A.Suspense || entry.Lines.Count==0))
                {
                    entry.Counted=partial || !measured && entry.Missing?CountNote.Partial:CountNote.Removal;
                    if(countedItems!=null && units==1 && countedItems.TryGetValue(key,out before))
                    {
                        var first=Journal[before-1];
                        if(first.Item==entry.Item && first.Lines.Count==entry.Lines.Count &&
                            (line==null || first.Lines[0].Amount==line.Amount && first.Lines[0].Debit==line.Credit))
                        {
                            entry.RelatedVoucher=before;
                            if(entry.Counted==CountNote.Removal && first.Counted==CountNote.Addition)
                                entry.Counted=CountNote.SameItem;
                        }
                    }
                }
                if(receipt && next>1)
                {
                    var previous=Journal[next-2];
                    if(previous.Day==entry.Day && (previous.Counted==CountNote.OldEnergy || previous.Counted==CountNote.Stored) &&
                        StockEvidence.LotKey(previous.Item,out string power,out _) && power=="power/"+key)
                        entry.RelatedVoucher=next-1;
                }
            }
            const string priced="energy.remaining/";
            if(entry.Kind==Kind.Base && entry.Estimated && entry.Id.StartsWith(priced,StringComparison.Ordinal) &&
                entry.Id.IndexOf('#')>priced.Length && int.TryParse(entry.Id.Substring(priced.Length,
                    entry.Id.IndexOf('#')-priced.Length),NumberStyles.None,CultureInfo.InvariantCulture,out int source) &&
                source>0 && source<next && Journal[source-1].Counted==CountNote.OldEnergy &&
                StockEvidence.LotKey(Journal[source-1].Item,out string oldKey,out _) && oldKey==entry.Item &&
                (entry.Lines.Count==0 && !entry.Missing || entry.Lines.Count==1 && entry.Lines[0].Debit==A.Energy &&
                 entry.Lines[0].Credit==A.Suspense && entry.Lines[0].Item==oldKey))
            {
                entry.Counted=CountNote.Repriced;
                entry.RelatedVoucher=source;
            }
            if(entry.Kind==Kind.Issue && Starts("inventory.reason") && next>1 && entry.Lines.Count==0)
            {
                var previous=Journal[next-2];
                if(previous.Day==entry.Day && previous.Kind==Kind.Use && previous.Counted!=CountNote.None &&
                    StockEvidence.LotKey(previous.Item,out string original,out _) && original==entry.Item)
                {
                    entry.Counted=CountNote.OldMemo;
                    entry.RelatedVoucher=next-1;
                }
            }
            if(countedItems?.Count>0)
            {
                foreach(var item in DetailKeys(entry)) countedItems.Remove(item);
                foreach(var line in entry.Lines) if(!string.IsNullOrEmpty(line.Item)) countedItems.Remove(line.Item);
            }
            if(receipt && units==1 && entry.Counted!=CountNote.None && key.StartsWith("item/",StringComparison.Ordinal))
                (countedItems??(countedItems=new Dictionary<string,int>(StringComparer.Ordinal)))[key]=next;
            foreach(var line in entry.Lines)
                if(StockEvidence.CountPair(line) || StockEvidence.OpeningCorrection(entry,line))
                    countedBalance-=line.Delta(A.Suspense);
        }
    }
}
