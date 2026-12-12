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
        internal static bool Pending(Entry e) => e.Kind != Kind.Seal &&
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
                default: return true;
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

        // Use exactly the same sequence of day seals and opening balances
        // as the report. Missing days must never turn into synthetic zeroes.
        internal static List<(int Index,decimal Start,decimal End,decimal Mean)> Daily(
            Book book, Report period, Func<Totals,decimal> read)
        {
            var result = new List<(int,decimal,decimal,decimal)>();
            decimal start = read(period.Opening);
            for (int i=period.FirstPosting; i<period.AfterPostings; i++)
            {
                var e = book.Journal[i];
                if (e.Kind==Kind.Gap && book.IsClosed(e.Day))
                    start = read(Report.RestartOpening(book,i,period.AfterPostings));
                if (e.Kind!=Kind.Seal) continue;
                decimal end = read(book.LastClose(e.Day).End);
                result.Add((i,start,end,(start+end)/2));
                start = end;
            }
            return result;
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
