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

        // A week or month can have no closed day yet. The shop home may
        // show today's activity in that case. Statements keep their cutoff.
        internal static bool OpeningPeriod(int from,int to,int span,int first,int today)
        {
            return (span==Period.Week || span==Period.Month) && (to==today-1 || to==today) &&
                from==Period.Start(today,span) && Math.Max(first,from)==today;
        }

        // Never label an older week as "last week" across an installation
        // gap. A partially observed period keeps its actual coverage flag.
        internal static int PreviousStart(Book book,int span)
        {
            if(span!=1 && span!=Period.Week && span!=Period.Month) return 0;
            int end=Period.Start(book.Day,span)-1;
            int start=end-span+1;
            if(start<1 || end<book.First || (book.LastClose(end)?.Seal.Day??0)<start) return 0;
            return start;
        }

        internal static Report PreviousPeriod(Book book,int span)
        {
            int start=PreviousStart(book,span);
            return start>0?new Report(book,start,start+span-1):null;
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

        // Describe a change in plain language. An increase from -143 to -66
        // is a smaller loss, not a profit. Zero is a distinct break-even case.
        internal static (string Key,decimal? Amount) ProfitChange(decimal current,decimal prior)
        {
            if(current==prior) return ("profitUnchanged",null);
            decimal amount=Math.Abs(current-prior);
            if(current==0) return (prior<0?"lossToEven":"profitToEven",amount);
            if(current<0)
                return (prior>0?"profitToLoss":current>prior?"lossShrank":"lossGrew",amount);
            return (prior<0?"lossToProfit":current>prior?"profitRose":"profitFell",amount);
        }

        internal static string GapDescription(Report current,Report prior,bool brief=false)
        {
            if(!current.Gap && !prior.Gap && (current.StartsLate || prior.StartsLate))
                return brief?"shortOpening":"compareOpening";
            if(!current.Gap) return brief?"gapPrior":"comparePriorGap";
            if(!prior.Gap) return brief?"gapCurrent":"compareThisGap";
            return brief?"gapBoth":"compareGap";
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
