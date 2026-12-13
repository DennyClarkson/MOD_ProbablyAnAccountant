using System;

namespace ProbablyAccountant
{
    // Fit the entire selected history on one page. Group from the first
    // covered date so only the final interval can be shorter than Step.
    internal sealed class PdfTrend
    {
        internal readonly int Step;
        internal readonly ChartPeriod[] Periods;
        internal readonly decimal?[] Revenue, Profit, Operating, Cash;

        internal PdfTrend(Book book,Report now)
        {
            long first=Math.Max(now.From,book.First);
            long days=Math.Max(0,now.To-first+1);
            const int capacity=ChartPage.Capacity, pageDays=capacity*Period.Month;
            Step=days<=capacity?1:days<=capacity*Period.Week?Period.Week:
                (int)((days+pageDays-1)/pageDays)*Period.Month;
            int count=(int)((days+Step-1)/Step);
            Periods=new ChartPeriod[count];
            Revenue=new decimal?[count];
            Profit=new decimal?[count];
            Operating=new decimal?[count];
            Cash=new decimal?[count];
            for(int i=0;i<count;i++,first+=Step)
            {
                Periods[i]=new ChartPeriod((int)first,(int)Math.Min(now.To,first+Step-1));
                var p=Periods[i].Read(book);
                if(p?.Observed!=true) continue;
                Revenue[i]=p.Revenue;
                Profit[i]=p.Profit;
                Operating[i]=p.Operating;
                Cash[i]=p.Cash;
            }
        }
    }
}
