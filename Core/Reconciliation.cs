using System;
using System.Collections.Generic;
using System.Linq;

namespace ProbablyAccountant
{
    // Daily seals describe outstanding conditions, not additional business
    // events. Keep the index of source vouchers separate from those snapshots.
    internal sealed class Reconciliation
    {
        internal const int All = 0, Unresolved = 1, Estimated = 2, Corrected = 3, MemoOnly = 4;
        internal const int SaleCost=5, Making=6, PowerCost=7, CountCost=8, CashDifference=9, Other=10;
        internal static readonly string[] Filters={"anyQuality","missingShort","estShort","corrections","tMemoFilter",
            "qSale","qMake","qEnergy","qCount","qCash","qOther"};

        // Only a cash line with no known purpose belongs in the cash bucket.
        // An incomplete cost can flow through many steps without another payment.
        internal static int Category(Entry e)
        {
            if(!Pending(e)) return All;
            if(e.Lines.Any(l=>l.Flow==Flow.Unclassified && (l.Debit==A.Cash || l.Credit==A.Cash)))
                return CashDifference;
            if(e.ProvisionalSale) return SaleCost;
            if(e.Counted==CountNote.OldEnergy || e.Kind==Kind.Power ||
                e.Id.StartsWith("power.",StringComparison.Ordinal)) return PowerCost;
            if(StockEvidence.Group(e)) return CountCost;
            if(e.Kind==Kind.Start || e.Kind==Kind.Finish ||
                e.Id.StartsWith("material.",StringComparison.Ordinal) ||
                e.Id.StartsWith("dismantle.",StringComparison.Ordinal) ||
                e.Id.StartsWith("deconstruct.",StringComparison.Ordinal) ||
                e.Id.StartsWith("recycle.",StringComparison.Ordinal) ||
                e.Id.StartsWith("card.write.",StringComparison.Ordinal) ||
                e.Id.StartsWith("module.restore.",StringComparison.Ordinal) ||
                e.Id.StartsWith("module.strip.",StringComparison.Ordinal)) return Making;
            return Other;
        }
        internal static string Reason(Entry e)
        {
            string basis=StockEvidence.Explanation(e);
            if(basis!=null) return basis;
            if(e.Kind==Kind.Gap) return "explainGap";
            if(e.Kind==Kind.Seal) return "explainSeal";
            if(e.Id.StartsWith("commissary.",StringComparison.Ordinal)) return "explainStamp";
            if(e.Id.StartsWith("liquid.check",StringComparison.Ordinal)) return "liquidReview";
            if(e.Id.StartsWith("water.",StringComparison.Ordinal) && e.Missing) return "waterReview";
            if(e.Id.StartsWith("upgrade",StringComparison.Ordinal) && e.Missing) return "improveReview";
            if(e.Id.StartsWith("repair.",StringComparison.Ordinal) && e.Missing) return "repairReview";
            if(e.Id.StartsWith("theft.mismatch",StringComparison.Ordinal) ||
                e.Id.StartsWith("seizure.mismatch",StringComparison.Ordinal) ||
                e.Id.StartsWith("repo.mismatch",StringComparison.Ordinal) ||
                e.Id.StartsWith("trash.mismatch",StringComparison.Ordinal)) return "removalReview";
            if(e.Id.StartsWith("front.clear.",StringComparison.Ordinal)) return "explainFront";
            if(e.Id.StartsWith("afterhours.",StringComparison.Ordinal)) return "explainOuting";
            if(e.Id.StartsWith("dismantle.",StringComparison.Ordinal)) return "explainDismantle";
            if(e.Id.StartsWith("deconstruct.review#",StringComparison.Ordinal) ||
                e.Id.StartsWith("deconstruct.pending#",StringComparison.Ordinal)) return "explainStrip";
            if(e.Id.StartsWith("recycle.orphan",StringComparison.Ordinal) ||
                e.Id.StartsWith("recycle.review#",StringComparison.Ordinal) ||
                e.Id.StartsWith("recycle.pending#",StringComparison.Ordinal)) return "explainRecycle";
            if(e.Id.StartsWith("mortgage.",StringComparison.Ordinal)) return "explainMortgage";
            if(e.Id.StartsWith("power.unmatched",StringComparison.Ordinal)) return "explainPower";
            if(e.Kind==Kind.Adjust && e.Lines.Any(l=>l.Flow==Flow.Unclassified)) return "explainCash";
            if(e.Kind==Kind.Base) return "explainBase";
            if(e.Id.StartsWith("inventory.",StringComparison.Ordinal)) return "explainStock";
            if(e.Id.StartsWith("print.",StringComparison.Ordinal) || e.Id.StartsWith("recipe.",StringComparison.Ordinal)
                || e.Id.StartsWith("wine.",StringComparison.Ordinal)) return "explainInput";
            if(e.Kind==Kind.Opening) return "explainOpening";
            return "explainOther";
        }
        internal static bool Pending(Entry e) => e.Kind != Kind.Seal && !StockEvidence.Classified(e) &&
            (e.Missing || e.Kind == Kind.Gap || e.Kind == Kind.Adjust || e.Kind == Kind.Issue);
        internal static bool Estimate(Entry e) => e.Kind != Kind.Seal && e.Estimated;
        internal static bool Correction(Entry e) => e.Kind == Kind.Reversal ||
            e.Id.StartsWith("stock.correction/", StringComparison.Ordinal);
        internal static bool Match(Entry e,int filter)
        {
            switch (filter)
            {
                case Unresolved: return Pending(e);
                case Estimated: return Estimate(e);
                case Corrected: return Correction(e);
                case MemoOnly: return PairedLedger.Memo(e);
                case All: return true;
                default: return filter>=SaleCost && filter<=Other && Category(e)==filter;
            }
        }

        internal readonly List<int> Issues = new List<int>();
        internal readonly List<int> Estimates = new List<int>();
        internal readonly List<int> Corrections = new List<int>();
        internal readonly int FirstMissing, LastMissing;
        internal readonly int? FirstUnclearSeal;
        internal Reconciliation(Book b, int from, int to)
        {
            from = Math.Max(from, b.First);
            if (to < from) return;
            int next = from;
            int limit = to == int.MaxValue ? b.Journal.Count : b.FirstIndex(to + 1);
            for (int i = b.FirstIndex(from); i < limit; i++)
            {
                var e = b.Journal[i];
                if (e.Kind == Kind.Seal)
                {
                    if (e.Missing && !FirstUnclearSeal.HasValue) FirstUnclearSeal = e.Day;
                    if (FirstMissing == 0 && next < e.Day) { FirstMissing = next; LastMissing = e.Day - 1; }
                    next = e.Day + 1;
                    continue;
                }
                if (Pending(e)) Issues.Add(i);
                if (Estimate(e)) Estimates.Add(i);
                if (Correction(e)) Corrections.Add(i);
            }
            if (FirstMissing == 0 && next <= to) { FirstMissing = next; LastMissing = to; }
        }

        // One indexed close per recorded day. A report and its evidence
        // have the same lifetime. A new close or a restored book rebuilds
        // the reader before a page can access a different set of vouchers.
        internal static DailySeries Daily(Book book,Report period,Func<Totals,decimal> read) =>
            new DailySeries(book,period,read);

        internal sealed class DailySeries : IReadOnlyList<(int Index,decimal Start,decimal End,decimal Mean)>
        {
            readonly Book book;
            readonly Report period;
            readonly int first;
            readonly Func<Totals,decimal> read;
            public int Count=>period.Days;

            internal DailySeries(Book book,Report period,Func<Totals,decimal> read)
            {
                this.book=book; this.period=period; this.read=read;
                first=book.ClosedThrough(period.To)-period.Days;
            }

            public (int Index,decimal Start,decimal End,decimal Mean) this[int index]
            {
                get
                {
                    if(index<0 || index>=Count) throw new ArgumentOutOfRangeException(nameof(index));
                    var close=book.CloseAt(first+index);
                    var opening=index==0?period.Opening:book.CloseAt(first+index-1).End;
                    if(period.Gap && index>0)
                    {
                        // A restart can replace the opening between real
                        // closes. Do not carry the abandoned balance through.
                        int i=book.FirstIndex(close.Seal.Day);
                        if(book.Journal[i].Kind==Kind.Gap)
                            opening=Report.RestartOpening(book,i,close.Next);
                    }
                    decimal start=read(opening),end=read(close.End);
                    return (close.Next-1,start,end,(start+end)/2);
                }
            }

            public IEnumerator<(int Index,decimal Start,decimal End,decimal Mean)> GetEnumerator()
            {
                for(int i=0;i<Count;i++) yield return this[i];
            }
            System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator()=>GetEnumerator();
        }

        // Search by complete line key, never by an unanchored text prefix.
        // Limit results to the original review date even after time advances.
        internal static int[] Sources(Book b, int to, Line correction)
        {
            if (correction == null || correction.Debit != A.Suspense || correction.Credit != A.Capital ||
                string.IsNullOrEmpty(correction.Item)) return Array.Empty<int>();
            var found = new List<int>();
            for (int i = 0; i < b.Journal.Count && b.Journal[i].Day <= to; i++)
            {
                var e = b.Journal[i];
                if (e.Kind == Kind.Base && e.Lines.Any(l => l.Item == correction.Item &&
                    l.Credit == A.Suspense && l.Amount == correction.Amount)) found.Add(i);
            }
            return found.ToArray();
        }
    }
}
