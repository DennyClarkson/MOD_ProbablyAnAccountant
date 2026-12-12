using System;

namespace ProbablyAccountant
{
    // Newest month followed by its weeks in reverse order. A calendar
    // interval exists even if its first few days predate the book. Report
    // determines actual coverage, so a missing interval never becomes zero.
    internal sealed class PeriodIndex
    {
        const int Weeks=Period.Month/Period.Week;
        readonly int through, unit, lastMonth, lastWeek, newestWeeks;
        internal readonly int Count;

        internal PeriodIndex(int first,int through,int unit=0)
        {
            if(first<1 || unit!=0 && unit!=Period.Week && unit!=Period.Month)
                throw new ArgumentOutOfRangeException();
            this.through=through;
            this.unit=unit;
            if(through<first) return;
            lastWeek=Period.Number(through,Period.Week);
            lastMonth=Period.Number(through,Period.Month);
            newestWeeks=1+(lastWeek-1)%Weeks;
            if(unit!=Period.Month) Count+=1+lastWeek-Period.Number(first,Period.Week);
            if(unit!=Period.Week) Count+=1+lastMonth-Period.Number(first,Period.Month);
        }

        internal (int From,int To,int Span) this[int index]
        {
            get
            {
                if(index<0 || index>=Count) throw new ArgumentOutOfRangeException(nameof(index));
                int span=unit, number;
                if(unit!=0) number=(unit==Period.Month?lastMonth:lastWeek)-index;
                else
                {
                    int older=index-newestWeeks-1;
                    int month=older<0?lastMonth:lastMonth-1-older/(Weeks+1);
                    int slot=older<0?index:older%(Weeks+1);
                    span=slot==0?Period.Month:Period.Week;
                    number=slot==0?month:(older<0?lastWeek:month*Weeks)-slot+1;
                }
                int start=(number-1)*span+1;
                return (start,(int)Math.Min(through,(long)start+span-1),span);
            }
        }
    }
}
