using System;

namespace ProbablyAccountant
{
    // The unit by which we step (a week or a month) is independent from the
    // number of days actually displayed. Reversing the step restores the same
    // cut-off even when browsing a partial week from a closed statement.
    internal static class Navigation
    {
        internal static int Adjacent(int from, int span, int direction, int first, int last, int matched)
        {
            if (span != 1 && span != Period.Week && span != Period.Month) return -1;
            if (Period.Start(from,span)!=from) return -1;
            int start = from + span * direction;
            return start < 1 || start > last || End(start, span, last, matched) < first ? -1 : start;
        }
        internal static int End(int from, int span, int last, int matched)
        {
            int days = matched > 0 ? Math.Min(matched, span) : span;
            return (int)Math.Min(last, (long)from + days - 1);
        }
    }
}
