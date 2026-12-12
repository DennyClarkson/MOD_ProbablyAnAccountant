using System;
using System.Collections.Generic;

namespace ProbablyAccountant
{
    // Keep only the runs that actually fold. In particular an unfiltered
    // journal never needs a second array of every voucher number.
    internal sealed class JournalRows
    {
        internal readonly struct Range
        {
            internal readonly int First, Last;
            internal int Count => Last - First + 1;
            internal Range(int first, int last) { First = first; Last = last; }
        }

        readonly int start;
        readonly List<int> matches;
        readonly List<(int row, Range range, int hidden)> folds;
        internal readonly int Vouchers, Rows;
        int Index(int position) => matches == null ? start + position : matches[position];

        // Deliberately limit folding to known quantity-only sources. An
        // empty posting on a transfer, a sale, or an error is not a free item.
        static int Source(Entry entry)
        {
            if (entry.Estimated || entry.Missing || entry.Lines.Count != 0 || entry.InternalCost.HasValue ||
                string.IsNullOrEmpty(entry.Item)) return 0;
            if (entry.Kind == Kind.Gift && entry.Id.StartsWith("scavenge#", StringComparison.Ordinal)) return 1;
            if (entry.Kind != Kind.Use) return 0;
            if (entry.Id.StartsWith("afterhours.abandon#", StringComparison.Ordinal)) return 2;
            if (entry.Id.StartsWith("front.clear#", StringComparison.Ordinal)) return 3;
            return 0;
        }

        internal JournalRows(List<Entry> journal, int lo, int hi, List<int> matches = null, bool group = true)
        {
            start = lo;
            this.matches = matches;
            Vouchers = Rows = matches?.Count ?? Math.Max(0, hi - lo);
            if (!group || Vouchers < 2) return;
            int hidden = 0;
            for (int pos = 0; pos < Vouchers; pos++)
            {
                int first = Index(pos);
                var head = journal[first];
                int source = Source(head);
                if (source == 0) continue;
                int begin = pos;
                while (pos + 1 < Vouchers)
                {
                    int next = Index(pos + 1);
                    // A search may omit a member even within the same day.
                    if (next != first + pos - begin + 1 || journal[next].Day != head.Day ||
                        Source(journal[next]) != source) break;
                    pos++;
                }
                if (pos == begin) continue;
                if (folds == null) folds = new List<(int,Range,int)>();
                int row = begin - hidden;
                hidden += pos - begin;
                folds.Add((row, new Range(first, Index(pos)), hidden));
            }
            Rows = Vouchers - hidden;
        }

        // The quiet-day preview uses the same memo definition and runs
        // as the journal, including gaps left by policy and close records.
        internal static JournalRows Memos(Book book,int from,int to)
        {
            int lo=book.FirstIndex(from);
            int hi=to>=book.Day?book.Journal.Count:book.FirstIndex(to+1);
            var matches=new List<int>();
            for(int i=lo;i<hi;i++)
                if(PairedLedger.Memo(book.Journal[i])) matches.Add(i);
            return new JournalRows(book.Journal,lo,hi,matches);
        }

        internal Range Newest(int position)
        {
            if (position < 0 || position >= Rows) throw new ArgumentOutOfRangeException(nameof(position));
            int row = Rows - position - 1, lo = 0, hi = folds?.Count ?? 0;
            while (lo < hi)
            {
                int mid = lo + (hi - lo) / 2;
                if (folds[mid].row == row) return folds[mid].range;
                if (folds[mid].row < row) lo = mid + 1; else hi = mid;
            }
            int index = Index(row + (lo == 0 ? 0 : folds[lo - 1].hidden));
            return new Range(index, index);
        }
    }
}
