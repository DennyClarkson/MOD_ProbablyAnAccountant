using System;
using System.Linq;

namespace ProbablyAccountant
{
    internal static class StatementTests
    {
        static int count;
        static void Check(bool ok,string reason)
        {
            if(!ok) throw new Exception("Statements: "+reason);
            count++;
        }

        static Book History(int amount)
        {
            var b=new Book("statements",1);
            b.Opening(A.Cash,300);
            for(int i=1;i<=30;i++)
            {
                if(i==8)
                {
                    b.Post("equipment",A.Equipment,A.Cash,18,Flow.Investing);
                    b.ReversePost("equipment");
                    b.Post("rent",A.Rent,A.RentDue,6);
                    b.Post("paid",A.RentDue,A.Cash,6,Flow.Operating);
                }
                if(i==20)
                {
                    b.Post("loan",A.Cash,A.Debt,14,Flow.Financing);
                    b.Post("repaid",A.Debt,A.Cash,14,Flow.Financing);
                }
                if(i==28)
                {
                    var p=new Part("sold","fruit");
                    b.Buy("purchase",6,p);
                    b.Sell("sale",amount,p);
                    b.Post("interest",A.Interest,A.Cash,2,Flow.Operating);
                    b.Post("fee",A.Expense,A.Cash,amount,Flow.Operating);
                }
                b.Close(i,b.Cash);
            }
            return b;
        }

        internal static void Run()
        {
            var b=History(45);
            var first=new ReportWindow(b,22,28,7,false);
            var now=first.Current;
            var before=first.Prior;
            var all=StatementLayout.Sheets;
            bool Show(string key,int sheet,Report current,Report earlier=null,bool full=false,bool legacy=false)
                =>all[sheet].Single(l=>l.Key==key).Show(current,earlier,legacy,full);
            Check(all.Length==4 && StatementLayout.Titles.Length==4 &&
                all.SelectMany(s=>s).All(x=>x.Accounts.Length>0 && x.Accounts.Distinct().Count()==x.Accounts.Length &&
                (x.Filter==ActivityFilter.All || x.Movement!=null)),"definitions have unambiguous links");
            Check(now.Revenue==45 && now.Profit==-8 && now.End.Earnings==0,"closing changes balances only");
            Check(Show("aGoods",1,now) && !Show("aRaw",1,now) && Show("aRaw",1,now,full:true),
                "sold out accounts stay visible, inactive ones can expand");
            Check(!Show("xCurrentAssets",1,now,before) && !Show("xCurrentDue",1,now,before) &&
                Show("xCurrentAssets",1,now,before,full:true) && Show("xCurrentDue",1,now,before,full:true),
                "duplicate subtotals can be expanded");
            Check(Show("aDebt",1,now,before) && !Show("aDebt",1,now) && Show("fFinancing",2,now,before) &&
                before.Financing==0,"prior borrowing repaid in full remains traceable");
            Check(!Show("discrepancy",2,now) && Show("discrepancy",2,now,full:true) &&
                Show("positionCheck",1,now,full:true),"normal checks can be expanded");
            Check(!Show("aAccum",1,now,full:true) && !Show("aDepreciation",0,now,full:true) &&
                Show("aDepreciation",0,now,full:true,legacy:true),"legacy only depreciation");
            var paid=new Report(b,8,14);
            Check(Show("fInvesting",2,paid) && Show("aEquipment",1,paid) && paid.Investing==0 &&
                Show("aRentDue",1,paid) && paid.End[A.RentDue]==0,"cancelled purchase and settled rent");
            foreach(var report in new[]{now,before,paid,new Report(b,1,28)})
            {
                var entries=b.Entries(report.From,report.To).Where(e=>
                    CashMovements.Matches(b,e,ActivityFilter.Activity)).ToArray();
                foreach(var line in all[0])
                {
                    decimal effect=entries.Sum(e=>ShopSummary.Contribution(e,line.Accounts));
                    string[] subtract={"aCost","aExpense","aRent","aDepreciation","aLoss","expenses","aInterest"};
                    Check((subtract.Contains(line.Key)?-effect:effect)==line.Read(report),"profit detail "+line.Key);
                }
                foreach(var line in all[2].Where(line=>line.Movement.HasValue))
                {
                    decimal amount=entries.Where(e=>Report.InFlow(b,e,line.Movement.Value) &&
                        CashMovements.Matches(b,e,line.Filter,line.Movement))
                        .Sum(e=>CashMovements.Amount(e,line.Filter,line.Movement));
                    Check(amount==line.Read(report),"cash detail "+line.Key);
                }
            }
            var refresh=new ReportWindow(b,22,28,7,false,reuse:first);
            Check(ReferenceEquals(now,refresh.Current) && ReferenceEquals(before,refresh.Prior),"switch sheet");
            var back=new ReportWindow(b,15,21,7,false,reuse:first);
            Check(ReferenceEquals(before,back.Current) && back.Prior.From==8,"prior becomes current");
            var shortWeek=new ReportWindow(b,29,30,7,false,reuse:first);
            Check(shortWeek.Prior.From==22 && shortWeek.Prior.To==23,"same weekdays only");
            var fullWeek=new ReportWindow(b,29,30,7,true,reuse:shortWeek);
            Check(ReferenceEquals(shortWeek.Current,fullWeek.Current) && fullWeek.Prior.To==28 &&
                Navigation.Compare(fullWeek.Current,fullWeek.Prior)==Comparison.Unequal,"changed comparison only");
            Check(new ReportWindow(b,22,28,7,false,false,first).Prior==null,"single report does not retain prior");
            var other=History(70);
            Check(other.Cash==b.Cash && other.Journal.Count==b.Journal.Count &&
                new ReportWindow(other,22,28,7,false,reuse:first).Current.Revenue==70,
                "same cash and record count on a different branch");
            var plot=new ChartWindow();
            var weeks=new ChartPage(1,30,true,28);
            var selected=weeks.Columns[weeks.Selected];
            Report Point(Book branch)
            {
                plot.Prepare(branch,weeks,first.Shift);
                return plot.Read(selected,weeks.Selected,false);
            }
            var firstPoint=Point(b);
            Check(firstPoint.Revenue==now.Revenue && ReferenceEquals(firstPoint,Point(b)) &&
                ChartWindow.Days(b,1,30)==30 && ChartWindow.Days(b,31,30)==0,
                "chart reuses only the exact local reading");
            var oldPoint=plot.Read(selected.Earlier(first.Shift),weeks.Selected,true);
            Check(oldPoint.From==15 && firstPoint.From==22 && !ReferenceEquals(firstPoint,oldPoint) &&
                ReferenceEquals(firstPoint,Point(b)),"chart comparison has its own slot");
            Check(Point(other).Revenue==70 && Point(b).Revenue==45,
                "chart repaints on branch changes even with identical day, cash and count");
            var priorIndex=Point(b);
            b.RestoreIndex();
            Check(!ReferenceEquals(priorIndex,Point(b)),"chart drops values on an in-place index restore");
            var days=new ChartPage(1,30,false,28);
            plot.Prepare(b,days,30);
            Check(plot.Read(days.Columns[days.Selected],days.Selected,false).Days==1 &&
                Point(b).Days==7,"switching interval discards incompatible samples");
            Check(!ReferenceEquals(new ReportWindow(b,22,28,7,false,reuse:first).Current,now),
                "in-place index replacement invalidates both periods");
            var empty=new ReportWindow(b,31,30,1,false);
            Check(empty.Prior==null && empty.Current.Cash==b.Cash,"last balance only before a close");
            b.Post("unposted",A.Cash,A.Sales,14,Flow.Operating);
            var open=new ReportWindow(b,31,30,1,false,reuse:empty);
            Check(open.Current.Revenue==0 && open.Current.Cash==b.Cash-14,"open activity stays out of sealed reports");
            b.Close(31,b.Cash);
            Check(new ReportWindow(b,31,31,1,false,reuse:empty).Current.Revenue==14,
                "newly closed days become visible");
            b.Reconcile(b.Cash+3);
            b.Reconcile(b.Cash-3);
            b.Close(32,b.Cash);
            var mixed=new Report(b,32,32);
            Check(mixed.Unknown==0 && Show("fUnclassified",2,mixed) && Show("xUnassigned",1,mixed),
                "unclassified movement never hidden by netting");
            Console.WriteLine("Statements: "+count+" checks for two periods, folding, drill-down and branch isolation passed.");
        }
    }
}
