using System;
using System.Collections.Generic;
using System.Linq;

namespace ProbablyAccountant
{
    internal static class PeriodIndexTests
    {
        static void Check(bool ok,string message)
        {
            if(!ok) throw new Exception("Period index: "+message);
        }

        internal static void Run()
        {
            // Compare random-access positions against a chronological walk.
            foreach(int first in new[]{1,2,7,8,18,28,29,30,47,56,70})
            foreach(int last in Enumerable.Range(first-1,101))
            foreach(int unit in new[]{0,7,28})
            {
                var expected=new List<(int Start,int Span)>();
                int week=0,month=0;
                for(int d=last;d>=first;d--)
                {
                    if(unit!=7 && month!=Period.Start(d,28))
                        expected.Add((month=Period.Start(d,28),28));
                    if(unit!=28 && week!=Period.Start(d,7))
                        expected.Add((week=Period.Start(d,7),7));
                }
                var index=new PeriodIndex(first,last,unit);
                Check(index.Count==expected.Count,"count");
                for(int i=0;i<index.Count;i++)
                {
                    var got=index[i];
                    Check(got.From==expected[i].Start && got.Span==expected[i].Span &&
                        got.To==Math.Min(last,got.From+got.Span-1),"partial periods, alignment and order");
                }
            }
            var large=new PeriodIndex(1,int.MaxValue);
            Check(large[0].To==int.MaxValue && large[large.Count-1].From==1,"large index");
            var b=new Book("continuity",2);
            b.Opening(A.Cash,100);
            b.Close(2,100);
            b.Close(3,100);
            b.ResumeAfterGap(9);
            b.Opening(A.Cash,100);
            b.Close(9,100);
            b.Close(10,100);
            foreach(int first in Enumerable.Range(1,10))
            foreach(int last in Enumerable.Range(first-1,12-first))
                Check(b.HasCloseGap(first,last)==(last>=first && new Report(b,first,last).Gap),"close gap flag");
            b.RestoreIndex();
            Check(b.HasCloseGap(9,10) && !b.HasCloseGap(10,10),"reload gap flag");
        }
    }
}
