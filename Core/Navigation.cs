using System;

namespace ProbablyAccountant
{
    internal enum Comparison { Absent, Incomplete, Unequal, Unverified, Ready }

    // The unit by which we step (a week or a month) is independent from the
    // number of days actually displayed. Reversing the step restores the same
    // cut-off even when browsing a partial week from a closed statement.
    internal static class Navigation
    {
        // Keep an explicitly chosen day when changing scale. A closed weekly
        // view on Monday is intentionally empty, while the day button can
        // always step back to yesterday if a prior close exists.
        internal static (int From,int To) PeriodAt(int day,int span,int today,bool live,int firstDay=1)
        {
            if(day<1 || day>today || span!=1 && span!=Period.Week && span!=Period.Month)
                throw new ArgumentOutOfRangeException();
            if(span==1 && !live && day==today && today>firstDay) day--;
            int first=Period.Start(day,span);
            return (first,End(first,span,live?today:today-1,0));
        }

        // A calendar-aligned range can straddle the installation date or a
        // disabled period. Keep both drilldowns, but never subtract partial sums.
        internal static Comparison Compare(Report current, Report prior)
        {
            if (prior==null || current==null || current.Days==0 || prior.Days==0) return Comparison.Absent;
            if (!current.Complete || !prior.Complete) return Comparison.Incomplete;
            if (current.Expected!=prior.Expected) return Comparison.Unequal;
            if (!current.Verified || !prior.Verified || current.BridgeCheck!=0 || prior.BridgeCheck!=0)
                return Comparison.Unverified;
            return Comparison.Ready;
        }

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
