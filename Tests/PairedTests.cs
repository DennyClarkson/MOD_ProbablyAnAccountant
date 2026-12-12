using System;
using System.Linq;

namespace ProbablyAccountant
{
    internal static class PairedTests
    {
        static void Check(bool ok,string test)
        {
            if(!ok) throw new Exception("Paired ledger: "+test);
        }

        static void Compare(Book book,int from,int to)
        {
            var all=new PairedLedger(book,from,to,null,0,5);
            decimal opening=0,closing=0,dr=0,cr=0;
            foreach(A a in Enum.GetValues(typeof(A)))
            {
                var old=new TAccount(book,a,from,to);
                var page=new PairedLedger(book,from,to,a,0,5);
                decimal Net(PairedLedger.Balance pair) => (pair.Left??0)-(pair.Right??0);
                Check(Net(page.Opening)==old.Open && Net(page.Closing)==old.Closing &&
                    page.Dr==old.Dr && page.Cr==old.Cr && page.NonCash==old.NonCash,"account "+a);
                opening+=Math.Max(0,old.Open);
                closing+=Math.Max(0,old.Closing);
                dr+=old.Dr;
                cr+=old.Cr;
            }
            Check(all.Opening.Left==opening && all.Opening.Right==opening &&
                all.Closing.Left==closing && all.Closing.Right==closing && dr==cr &&
                all.Dr==dr && all.Cr==cr,"trial balance "+from+".."+to);
        }

        static void CheckGrouping()
        {
            var b=new Book("mixed",1);
            b.Opening(A.Cash,12000);
            for(int k=1;k<=13;k++)
            {
                int n=1+(k*7)%11;
                var order=Enumerable.Range(0,n).Select(i=>new Part("fruit/"+k+"/"+i,"fruit")).ToArray();
                b.Buy(b.Id("order"),10*n,order);
                b.Sell(b.Id("sale"),13*n,order);
                if(k%4==0) b.Close(b.Day,b.Cash);
            }
            // Both sides of a sale must stay together when they fit.
            foreach(A? a in new A?[]{null,A.Cash,A.Goods,A.Cost,A.Sales,A.Interest})
            foreach(int size in new[]{1,2,3,4,5,6,10,28,4096})
            foreach(var period in new[]{(1,b.Day),(2,3),(b.Day,b.Day)})
            {
                var all=b.Entries(period.Item1,period.Item2)
                    .SelectMany(e=>e.Lines.Where(l=>!a.HasValue || l.Debit==a || l.Credit==a)).ToList();
                var last=new PairedLedger(b,period.Item1,period.Item2,a,int.MaxValue,size);
                int count=0;
                var seen=new System.Collections.Generic.Dictionary<int,int>();
                for(int i=0;i<last.Pages;i++)
                {
                    var page=new PairedLedger(b,period.Item1,period.Item2,a,i,size);
                    Check(page.Page==i && page.Pages==last.Pages && page.Dr==last.Dr && page.Cr==last.Cr &&
                        page.Count==all.Count && page.Rows.Count<=size && (page.Rows.Count!=0 || page.Count==0),
                        "mixed voucher page limits");
                    foreach(var row in page.Rows)
                    {
                        Check(row.Line==all[count++],"no omitted or duplicated line");
                        if(seen.TryGetValue(row.Index,out int first) && first!=i)
                            Check(b.Journal[row.Index].Lines.Count(l=>!a.HasValue || l.Debit==a || l.Credit==a)>size,
                                "only oversized vouchers may wrap");
                        seen[row.Index]=i;
                    }
                    if(i==last.Pages-1) Check(page.Rows.SequenceEqual(last.Rows) && last.Page==i,"clamp to final mixed page");
                }
                Check(count==all.Count,"all matching lines present");
            }
            Compare(b,1,b.Day);
            Compare(b,2,3);
            Compare(b,b.Day,b.Day);
        }

        public static void Run()
        {
            var b=new Book("paired",6);
            b.Opening(A.Cash,100);
            var fruit=new Part("one","apple");
            b.Buy("same price",30,fruit,new Part("two","apple"),new Part("three","pear"));
            b.Close(6,b.Cash);
            b.Sell("sale",25,fruit);
            b.Gift("gift",new Part("four","pear"));
            b.Issue("unknown");
            b.BaseReceipt("estimate",new Part("five","pear"),7);
            var first=new PairedLedger(b,1,7,null,-1,5);
            var last=new PairedLedger(b,1,7,null,int.MaxValue,5);
            var rows=first.Rows.Concat(last.Rows).ToList();
            Check(first.Page==0 && last.Page==1 && first.Pages==2 && first.Count==7 &&
                first.Dr==172 && last.Cr==172 && last.Dr==first.Dr,"whole period totals on both pages");
            Check(rows.Select(x=>x.Line).SequenceEqual(b.Journal.SelectMany(e=>e.Lines)) &&
                rows.Select(x=>x.Index).SequenceEqual(new[]{0,1,1,1,3,3,6}),"voucher and split order across pages");
            Check(rows[1].Left==A.Goods && rows[1].Right==A.Cash && rows[1].Line.Amount==10 &&
                rows[2].Line.Item=="two" && rows[3].Line.Item=="three","equal-price purchases");
            Check(rows[4].Left==A.Cash && rows[4].Right==A.Sales &&
                rows[5].Left==A.Cost && rows[5].Right==A.Goods,"revenue followed by cost");
            Check(first.Pending==2 && first.Estimates==3 && first.Memos==2 &&
                b.Journal.Where(e=>Reconciliation.Match(e,Reconciliation.MemoOnly))
                    .Select(e=>e.Id).SequenceEqual(new[]{"gift","unknown"}),"memo and quality links");
            foreach(var span in new[]{(1,7),(6,6),(7,7),(1,5)})
            foreach(var item in PairedLedger.ByAccount(b,span.Item1,span.Item2))
            {
                var one=new PairedLedger(b,span.Item1,span.Item2,item.Account,0,int.MaxValue);
                var set=item.Ledger;
                Check(one.Pending==set.Pending && one.Estimates==set.Estimates && one.Observed==set.Observed &&
                    one.Opening.Left==set.Opening.Left && one.Opening.Right==set.Opening.Right &&
                    one.Dr==set.Dr && one.Cr==set.Cr && one.NonCash==set.NonCash &&
                    one.Closing.Left==set.Closing.Left && one.Closing.Right==set.Closing.Right &&
                    one.Rows.SequenceEqual(set.Rows),"bulk and individual postings for "+item.Account);
            }
            var cash=new PairedLedger(b,6,7,A.Cash,0,5);
            Check(cash.Rows.Count==5 && cash.Rows[0].Left==A.Capital && cash.Rows[0].Right==null &&
                cash.Rows[1].Right==A.Goods && cash.Rows[1].Left==null && cash.Rows[4].Left==A.Sales &&
                cash.Estimates==2 && cash.Pending==0,"one chronological side per cash line");
            var sales=new PairedLedger(b,7,7,A.Sales,0,5);
            Check(sales.Closing.Left==null && sales.Closing.Right==25 && cash.Closing.Left==95 &&
                cash.Closing.Right==null,"signed balances");
            Compare(b,1,7);
            Compare(b,7,7);
            b.Close(7,b.Cash);
            var idle=new PairedLedger(b,8,8,null,19,5);
            Check(idle.Observed && idle.Pages==1 && idle.Page==0 && idle.Rows.Count==0 &&
                idle.Opening.Left==idle.Closing.Left && idle.Dr==0,"idle live day");
            b.Post("tail",A.Expense,A.Cash,4,Flow.Operating);
            b.ResumeAfterGap(12);
            b.Opening(A.Cash,200);
            Check(!new PairedLedger(b,9,11,null,0,5).Observed,"missing dates are not idle days");
            var restart=new PairedLedger(b,12,12,A.Cash,0,5);
            Check(restart.Opening.Left==91 && restart.Closing.Left==200 && restart.Pending==1,
                "unsealed tail and restart");
            Compare(b,8,12);
            Compare(b,12,12);

            // A monthly view can span many pages and an exact page boundary.
            var dense=new Book("month",1);
            dense.Opening(A.Cash,1000000000.01m);
            dense.Opening(A.Debt,-100);
            for(int day=1;day<=Period.Month;day++)
            {
                dense.Post("expense/"+day,A.Expense,A.Cash,2.05m,Flow.Operating);
                dense.Post("sale/"+day,A.Cash,A.Sales,5.10m,Flow.Operating);
                dense.Close(day,dense.Cash);
            }
            dense.Opening(A.Cash,99);
            var month=dense.Entries(1,Period.Month).SelectMany(e=>e.Lines).ToList();
            // Both income transfers are postings in the working ledger.
            for(int i=0;i<12;i++)
            {
                var page=new PairedLedger(dense,1,Period.Month,null,i,5);
                Check(page.Pages==12 && page.Page==i && page.Rows.Select(row=>row.Line)
                    .SequenceEqual(month.Skip(i*5).Take(5)) && page.Dr==1000000500.41m &&
                    page.Cr==page.Dr,"full month page "+i);
            }
            Compare(dense,1,Period.Month);
            Check(first.Rows.Count==4 && last.Rows.Count==3 && last.Rows[0].Index==last.Rows[1].Index,
                "do not leave cost on the next page");
            CheckGrouping();
        }
    }
}
