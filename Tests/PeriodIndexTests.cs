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
                int seen=0;
                for(int p=0;p<index.Pages;p++)
                {
                    var leaf=index.Page(p);
                    Check(leaf.Start==seen && leaf.Length>0 && leaf.Length<=5,"no empty or repeated archive slots");
                    if(unit==0)
                    {
                        int heading=expected[seen].Start;
                        Check(expected[seen].Span==28 && Enumerable.Range(seen+1,leaf.Length-1).All(i=>
                            expected[i].Span==7 && Period.Start(expected[i].Start,28)==heading),
                            "each month stays with its own weeks, including a partial first or last month");
                    }
                    else Check(leaf.Length==Math.Min(5,index.Count-seen),"weekly and monthly pages fill available places");
                    seen+=leaf.Length;
                }
                Check(seen==expected.Count,"archive page coverage");
                for(int i=0;i<index.Count;i++)
                {
                    var got=index[i];
                    Check(got.From==expected[i].Start && got.Span==expected[i].Span &&
                        got.To==Math.Min(last,got.From+got.Span-1),"partial periods, alignment and order");
                }
            }
            var large=new PeriodIndex(1,int.MaxValue);
            Check(large[0].To==int.MaxValue && large[large.Count-1].From==1,"large index");
            Check(large.Page(large.Pages-1).Start==large.Count-5,"constant-time lookup for earliest archive page");
            var three=new PeriodIndex(15,58);
            Check(three.Pages==3 && three.Page(0)==(0,2) && three.Page(1)==(2,5) && three.Page(2)==(7,3),
                "first-page subset must not split the preceding month");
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
