using System;

namespace ProbablyAccountant
{
    internal static class PdfTrendTests
    {
        static void Check(bool ok,string name)
        {
            if(!ok) throw new Exception("PDF trend: "+name);
        }
        static bool Blank(PdfTrend t,int i)=>t.Revenue[i]==null && t.Profit[i]==null &&
            t.Operating[i]==null && t.Cash[i]==null;

        internal static void Run()
        {
            var b=new Book("break",3);
            b.Close(3,0);
            b.ResumeAfterGap(6);
            b.Opening(A.Cash,50);
            b.Close(6,50);
            b.Post("expense",A.Expense,A.Cash,3,Flow.Operating);
            b.Close(7,47);
            var daily=new PdfTrend(b,new Report(b,1,7));
            Check(daily.Step==1 && daily.Periods.Length==5 && daily.Periods[0].From==3 &&
                daily.Revenue[0]==0 && daily.Profit[0]==0 && daily.Operating[0]==0 && daily.Cash[0]==0,
                "retain real zeros and exclude dates before installation");
            Check(Blank(daily,1) && Blank(daily,2) && Blank(daily,3) && daily.Periods[3].To==6,
                "missing days and the replacement opening interrupt all lines");
            var single=new PdfTrend(b,new Report(b,7,7));
            Check(single.Periods.Length==1 && single.Periods[0].From==7 && single.Periods[0].To==7 &&
                single.Revenue[0]==0 && single.Profit[0]==-3 && single.Operating[0]==-3 && single.Cash[0]==47 &&
                daily.Cash[4]==single.Cash[0],"one observed day after a break");

            var sales=new Book("sales",2);
            sales.Opening(A.Cash,100);
            for(int day=2;day<=786;day++)
            {
                sales.Post(sales.Id("sale"),A.Cash,A.Sales,10,Flow.Operating);
                sales.Post(sales.Id("expense"),A.Expense,A.Payable,2);
                sales.Post(sales.Id("inventory"),A.Raw,A.Cash,3,Flow.Operating);
                sales.Close(day,sales.Cash);
            }
            void Grouped(int days,int step)
            {
                var t=new PdfTrend(sales,new Report(sales,1,days+1));
                Check(t.Step==step && t.Periods.Length==(days+step-1)/step,"interval size for "+days+" days");
                for(int i=0;i<t.Periods.Length;i++)
                {
                    int n=Math.Min(step,days-i*step);
                    var p=t.Periods[i];
                    Check(p.From==2+i*step && p.To==p.From+n-1,"contiguous intervals and clipped final date");
                    Check(t.Revenue[i]==10*n && t.Profit[i]==8*n && t.Operating[i]==7*n &&
                        t.Cash[i]==100+7*(p.To-1),"actual flow totals and ending cash for "+p.From+"-"+p.To);
                }
            }
            Grouped(28,1);
            Grouped(29,7);
            Grouped(196,7);
            Grouped(197,28);
            Grouped(784,28);
            Grouped(785,56);

            b.ResumeAfterGap(int.MaxValue-1);
            b.Close(int.MaxValue-1,0);
            var sparse=new PdfTrend(b,new Report(b,1,int.MaxValue-1));
            int last=sparse.Periods.Length-1;
            Check(last<28 && sparse.Step%28==0 && sparse.Periods[0].From==3 &&
                sparse.Periods[last].To==int.MaxValue-1 && Blank(sparse,0) && Blank(sparse,last),
                "huge gaps stay bounded and partially observed intervals are blank");
        }
    }
}
