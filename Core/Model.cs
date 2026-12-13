using System;
using System.Collections.Generic;
using System.Linq;

namespace ProbablyAccountant
{
    internal enum A : byte
    {
        Cash, Raw, Wip, Goods, Energy, Receivable, Prepaid, Equipment, Accum,
        Payable, Debt, Capital, Draw, Retained, Sales, Cost, Expense, Depreciation,
        Interest, Loss, Other, Suspense, Rent, RentDue, Shop
    }
    internal enum Flow : byte { None, Operating, Investing, Financing, Unclassified }
    internal enum Kind : byte
    {
        Opening, Buy, Sell, Use, Start, Finish, Power, Move, Gift, Post, Issue, Adjust,
        Depreciation, Impairment, Transfer, Seal, Policy, Gap, Reversal, Rent, Grace, RentPayment, Base
    }
    internal sealed class Part
    {
        public string Key, Type;
        public decimal Qty;
        public readonly decimal Weight;
        // A weight only apportions an existing total. UnitBase can also be
        // a measured zero, or null when no price can be established.
        public readonly decimal? UnitBase;
        // A physical observation for this operation only. The recycler and its
        // unfinished work retain separate, independently saved lots.
        internal decimal? RecyclerProgress = null;
        public decimal AllocationWeight => Weight > 0 ? Weight : 1;
        public A Account;
        public Part(string key, string type, decimal qty=1, decimal weight=0, A account=A.Goods)
            : this(key,type,qty,weight,account,weight>0 ? weight : (decimal?)null) { }
        public Part(string key, string type, decimal qty, decimal weight, A account, decimal? unitBase)
        {
            Key=key; Type=type; Qty=qty; Weight=weight; Account=account;
            UnitBase=account==A.Wip || unitBase<0 ? null : unitBase;
        }
    }
    internal sealed class Lot
    {
        public string Type;
        public A Account;
        public decimal Qty, Cost, Reserve;
        public bool Missing, Estimated;
        public int Life, Used;
        // Optional split within this lot. Included in Cost and Reserve already.
        internal BottleCost? Shell;
        public decimal Net => Cost-Reserve;
        // Keep the original cost flag independent of a reversible write-down.
        // Legacy equipment also uses Reserve, for accumulated depreciation.
        internal bool EstimatedBasis(decimal allowance) =>
            Estimated || (Account==A.Raw || Account==A.Goods) && allowance>0;
        internal bool HasEstimatedCost => EstimatedBasis(Reserve);
        public Lot Copy() => (Lot)MemberwiseClone();
    }
    internal sealed class Line
    {
        public A Debit, Credit;
        public decimal Amount;
        public Flow Flow;
        public string Item="";
        public decimal Delta(A a) => (Debit==a ? Amount : 0)-(Credit==a ? Amount : 0);
    }
    internal sealed class Entry
    {
        public int Day;
        public string Id="", Item="";
        public Kind Kind;
        public bool Estimated, Missing;
        internal CountNote Counted;
        internal int RelatedVoucher;
        internal bool ReviewMissing=>Missing && !StockEvidence.Classified(this);
        internal bool ProvisionalSale=>Kind==Kind.Sell && Missing && Lines.Any(l=>l.Credit==A.Sales);
        internal bool HasSaleCost=>Lines.Any(l=>l.Debit==A.Cost);
        public List<Line> Lines=new List<Line>();
        // Nonposting amounts for changes of lot within one account.
        public decimal? InternalCost;
        internal bool CanTransfer => Kind==Kind.Move || Kind==Kind.Start || Kind==Kind.Finish;
        internal bool FreeReceipt => (Kind==Kind.Gift || Kind==Kind.Buy) && !Missing &&
            Lines.Count==0 && !InternalCost.HasValue && !string.IsNullOrEmpty(Item);

        // A confirmed removal with no monetary line has zero carrying cost.
        // A gap, an unrecognized use or a nonposting transfer is not proof of zero.
        internal bool ZeroExit => !Estimated && Lines.Count==0 && !InternalCost.HasValue && StockExit;
        internal bool StockExit
        {
            get
            {
                if(Kind!=Kind.Use || Missing || string.IsNullOrEmpty(Item)) return false;
                int token=Id.IndexOf('#');
                if(token<=0) return false;
                switch(Id.Substring(0,token))
                {
                    case "theft": case "seizure": case "trash": case "repo":
                    case "afterhours.abandon": case "front.clear":
                    case "story.serpico.food": case "story.eleanor.food": case "permit.delivery":
                    case "story.eleanor.crate": case "story.lou.handover":
                    case "story.lou.return": case "story.cartel.delivery":
                    case "repair.extractor": case "repair.reactor": case "repair":
                    case "personal": case "personal.use": case "meal": case "supplement":
                    case "prize.ticket": case "vending.cost": case "harvest.clear":
                        return true;
                    default: return false;
                }
            }
        }
        internal decimal? SaleGross
        {
            get
            {
                if (Kind!=Kind.Sell || Missing) return null;
                bool sale=false;
                decimal total=0;
                foreach(var line in Lines)
                {
                    sale|=line.Credit==A.Sales || line.Debit==A.Cost;
                    total+=line.Delta(A.Sales)+line.Delta(A.Cost);
                }
                return sale?-total:(decimal?)null;
            }
        }
        // Historical valuation and policy belong to their own day.
        public bool Impairment;
        public decimal Rate;
        public decimal? Valuation;
        public int Model=1;
    }
    internal static class Period
    {
        public const int Week=7, Month=4*Week;
        public static int Start(int day,int length) => day-(day-1)%length;
        public static int Number(int day,int length) => 1+(day-1)/length;
    }
    internal sealed partial class Book
    {
        public string Run;
        public int First, Day;
        public Dictionary<string,Lot> Lots=new Dictionary<string,Lot>();
        public List<Entry> Journal=new List<Entry>();
        // In the live ledger sealed entries are immutable. Any in-place
        // history replacement must rebuild the indexes, including this one.
        internal List<string> SavedChunks;
        internal string SavedRun;
        public bool Impairment;
        public int AssetLife; // v1 file compatibility only. No depreciation schedule.
        public decimal Rate=0.12m;
        // Transient state and indexes are rebuilt, never shared between loads.
        public Dictionary<string,decimal> Nrv=new Dictionary<string,decimal>();
        public Dictionary<string,string> MachineJob=new Dictionary<string,string>();
        readonly HashSet<string> ids=new HashSet<string>();
        readonly decimal[] balances=new decimal[Enum.GetValues(typeof(A)).Length];
        // One balance snapshot per actual close, not per elapsed day. In particular
        // the unclosed tail of a disabled mod is not a substitute for a day seal.
        internal sealed class Closing
        {
            internal int Next;
            internal Entry Seal;
            internal Totals End;
            internal bool OpeningEstimate;
            internal decimal CountedBalance;
        }
        readonly List<Closing> closes=new List<Closing>();
        bool openingEstimate;
        internal bool HasLegacyDepreciation { get; private set; }
        void IndexEntry(Entry e,int next)
        {
            IndexGeorgio(e);
            IndexCount(e,next);
            // Preserve old accounts even after disposal or a month close.
            // This flag follows the journal, never the currently open window.
            if(!HasLegacyDepreciation)
                HasLegacyDepreciation=e.Kind==Kind.Depreciation ||
                    balances[(int)A.Accum]!=0 || balances[(int)A.Depreciation]!=0;
            if(e.Kind==Kind.Gap) openingEstimate=false;
            if(e.Kind==Kind.Opening) openingEstimate|=e.Estimated;
            // Since model 3 the seal records whether the remaining lots
            // include estimates. Rebuild this from history, never today's stock.
            if(e.Kind==Kind.Seal && e.Model>=3) openingEstimate=e.Estimated;
            if(e.Kind==Kind.Seal) closes.Add(new Closing {
                Next=next, Seal=e, End=new Totals(balances), OpeningEstimate=openingEstimate, CountedBalance=countedBalance
            });
        }
        internal Closing CloseAt(int index)=>closes[index];
        internal int ClosedThrough(int through)
        {
            int lo=0,hi=closes.Count;
            while(lo<hi)
            {
                int mid=lo+(hi-lo)/2;
                if(closes[mid].Seal.Day<=through) lo=mid+1;
                else hi=mid;
            }
            return lo;
        }
        internal Closing LastClose(int through)
        {
            int count=ClosedThrough(through);
            return count==0?null:closes[count-1];
        }
        // Live indexes need only the continuity warning. Avoid building two
        // complete financial reports before a search over the entire book.
        internal bool HasCloseGap(int from,int to)
        {
            from=Math.Max(from,First);
            if(to<from) return false;
            if(ClosedThrough(to)-ClosedThrough(from-1)!=to-from+1) return true;
            int first=FirstIndex(from);
            return first<Journal.Count && Journal[first].Kind==Kind.Gap;
        }
        internal bool IsClosed(int day) => LastClose(day)?.Seal.Day==day;
        internal int FirstIndex(int from)
        {
            int lo=0,hi=Journal.Count;
            while(lo<hi)
            {
                int mid=lo+(hi-lo)/2;
                if(Journal[mid].Day<from) lo=mid+1;
                else hi=mid;
            }
            return lo;
        }
        // Inclusive, in voucher order. Includes open days for the daily books.
        internal IEnumerable<Entry> Entries(int from,int to)
        {
            for(int i=FirstIndex(from);i<Journal.Count && Journal[i].Day<=to;i++)
                yield return Journal[i];
        }
        public decimal Balance(A a) => balances[(int)a];
        public decimal Cash => Balance(A.Cash);
        internal bool HasPosting(string id) => ids.Contains(id);
        public string Id(string source) => source+"#"+(Journal.Count+1);
        public Book(string run,int day)
        {
            if (string.IsNullOrEmpty(run) || day<1) throw new ArgumentException();
            Run=run; First=Day=day;
        }
        public void RestoreIndex()
        {
            SavedChunks=null;
            voucherLookup=null;
            ids.Clear();
            closes.Clear();
            georgioEntries.Clear();
            countedItems=null; countedBalance=0;
            openingEstimate=HasLegacyDepreciation=false;
            Array.Clear(balances,0,balances.Length);
            int last=First,next=0,sealedDay=0;
            foreach(var e in Journal)
            {
                if (e.Day<last || e.Day>Day || e.Day==sealedDay || string.IsNullOrWhiteSpace(e.Id) || !ids.Add(e.Id))
                    throw new InvalidOperationException("Invalid journal");
                if(e.Kind==Kind.Seal)
                {
                    if(e.Day==Day || e.Lines.Count!=0) throw new InvalidOperationException("Invalid day seal");
                    sealedDay=e.Day;
                }
                last=e.Day;
                foreach(var line in e.Lines)
                {
                    if (line.Amount<0) throw new InvalidOperationException("Negative line");
                    balances[(int)line.Debit]+=line.Amount;
                    balances[(int)line.Credit]-=line.Amount;
                }
                IndexEntry(e,++next);
            }
        }
    }
}
