using System;
using System.Linq;
using static ProbablyAccountant.L;

namespace ProbablyAccountant
{
    internal static partial class Reader
    {
        static string EstimateBasis(Entry e)
        {
            if (!e.Estimated || e.Kind==Kind.Seal || e.Kind==Kind.Gap) return null;
            if (e.Id.StartsWith("commissary.open#",StringComparison.Ordinal)) return T("stampBasis");
            if (e.Kind==Kind.Rent || e.Id.StartsWith("opening.rent#",StringComparison.Ordinal)) return T("basisRent");
            if (e.Id.StartsWith("power.batch/service/",StringComparison.Ordinal)) return T("basisPower");
            if (e.Kind==Kind.Finish && e.Id.StartsWith("deconstruct.finish#",StringComparison.Ordinal)) return T("basisNight");
            if (e.Id.StartsWith("personal.drink#",StringComparison.Ordinal)) return T("basisBottle");
            if (e.Id.StartsWith("liquid.",StringComparison.Ordinal)) return T("liquidBasis");
            if (e.Id.StartsWith("water.",StringComparison.Ordinal)) return T("waterBasis");
            if (e.Id.StartsWith("harvest.start#",StringComparison.Ordinal)) return T("basisGrow");
            switch (e.Kind)
            {
                case Kind.Opening: return T("basisOpen");
                case Kind.Buy: return T("basisPurchase");
                case Kind.Sell:
                    return ProbablyAccountant.Book.DetailKeys(e)
                        .Where(k=>!k.StartsWith(ProbablyAccountant.Book.RecyclingPrefix,StringComparison.Ordinal))
                        .Skip(1).Any()?T("basisSaleSplit"):T("basisSale");
                case Kind.Finish:
                    return ProbablyAccountant.Book.DetailKeys(e).Skip(2).Any()?T("basisOutputs"):T("basisInherit");
                case Kind.Adjust:
                case Kind.Base: return e.Missing?null:T("basisBase");
                case Kind.Impairment: return T("basisImpair");
                case Kind.Start:
                case Kind.Move: return T("basisInherit");
                default: return T("basisPartial");
            }
        }

        static bool ZeroExit(Entry e) => e.Kind==Kind.Use && e.Lines.Count==0 && !e.Missing &&
            (e.Id.StartsWith("afterhours.abandon#",StringComparison.Ordinal)
            || e.Id.StartsWith("repair.extractor#",StringComparison.Ordinal)
            || e.Id.StartsWith("repair.reactor#",StringComparison.Ordinal)
            || e.Id.StartsWith("story.serpico.food#",StringComparison.Ordinal)
            || e.Id.StartsWith("front.clear#",StringComparison.Ordinal));

        // Zero-value items do not have a debit or credit to click. Link
        // their keys without manufacturing an amount for the T-account.
        static void QuantityLinks(Entry e,int index)
        {
            if(e.Kind!=Kind.Gift && e.Kind!=Kind.Move && e.Kind!=Kind.Use && e.Kind!=Kind.Sell &&
                e.Kind!=Kind.Buy && e.Kind!=Kind.Opening) return;
            var keys=ProbablyAccountant.Book.DetailKeys(e).Where(key=>
                (key.StartsWith("item/",StringComparison.Ordinal) || key.StartsWith("pool/",StringComparison.Ordinal)
                || key.StartsWith("power/",StringComparison.Ordinal)) && !e.Lines.Any(l=>l.Item==key))
                .Distinct().ToList();
            if(keys.Count==0) return;
            Compact(T("quantityTrace"),889,true);
            for(int j=0;j<keys.Count;j+=3)
            {
                Row();
                foreach(string key in keys.Skip(j).Take(3)) LotLink(key,291,index);
                End();
            }
        }

        static void TransferNote(int index)
        {
            var e=Book.Journal[index];
            decimal? amount=Book.TransferCost(index);
            if(!amount.HasValue) return;
            Row();Shade(true);
            Text(T("memoCost"),442,true);Figure(N(amount.Value),148,true);
            Compact(T(e.InternalCost.HasValue?"memoOnly":"memoReceipt"),286);
            End();
            Text(T("memoHint"),890);
        }

        static void RelatedVouchers(int index)
        {
            var e=Book.Journal[index];
            if(e.Kind==Kind.Gap || e.Kind==Kind.Opening || e.Kind==Kind.Seal ||
                e.Kind==Kind.Transfer || e.Kind==Kind.Policy || e.Kind==Kind.Gift ||
                e.Id.StartsWith("stock.correction/",StringComparison.Ordinal)) return;
            var previous=Book.RelatedBefore(index,3).ToList();
            if(previous.Count==0) return;
            ui.AddSpace(6);
            Rule(904,1);
            Text(T("priorEvidence"),892,true);
            foreach(int n in previous)
            {
                var source=Book.Journal[n];
                void Open()=>Navigate("voucher",x=>x.Selected=n);
                Row();
                Button(VoucherId(n),Open,110);
                Compact(T("day",source.Day),96);
                Link(Summary(source),Open,226);
                var names=ItemNames.Details(source.Item,Book,n);
                Compact(ItemNames.Brief(names,37),312);
                Hint(names.Replace("<","(").Replace(">",")"));
                Compact(source.Missing?T("missingShort"):source.Estimated?T("estShort"):
                    source.Kind==Kind.Gift || ZeroExit(source)?T("freeShort"):"",112,source.Missing);
                End();
            }
        }
    }
}
