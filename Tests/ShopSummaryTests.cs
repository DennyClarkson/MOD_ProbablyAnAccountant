using System;
using System.Linq;

namespace ProbablyAccountant
{
    internal static class ShopSummaryTests
    {
        static int checks;
        static void Check(bool condition,string meaning)
        {
            if(!condition) throw new Exception("Shop summary: "+meaning);
            checks++;
        }

        static ShopSummary Verify(Book book,int from,int to)
        {
            var day=new ShopSummary(book,from,to);
            var lines=book.Entries(from,to).ToList();
            foreach(var filter in new[]{ActivityFilter.Received,ActivityFilter.Paid})
            {
                var matches=lines.Where(e=>CashMovements.Matches(book,e,filter)).ToList();
                Check(matches.All(e=>e.Kind!=Kind.Opening && e.Kind!=Kind.Transfer && e.Kind!=Kind.Gap &&
                    (e.Day==book.Day || book.IsClosed(e.Day))),"only observed events");
                foreach(Flow? flow in new Flow?[]{null,Flow.Operating,Flow.Investing,Flow.Financing})
                {
                    decimal sum=matches.Where(e=>CashMovements.Matches(book,e,filter,flow))
                        .Sum(e=>CashMovements.Amount(e,filter,flow));
                    var part=flow==Flow.Operating?day.Moves.Operating:flow==Flow.Investing?
                        day.Moves.Investing:day.Moves.Financing;
                    decimal total=filter==ActivityFilter.Received?
                        (flow.HasValue?part.Received:day.Moves.Received):-(flow.HasValue?part.Paid:day.Moves.Paid);
                    Check(total==sum,"journal sum matches selected direction and flow");
                }
            }
            var journal=lines.Where(e=>CashMovements.Matches(book,e,ActivityFilter.Activity)).ToList();
            decimal Profit(params A[] accounts)=>journal.Sum(e=>ShopSummary.Contribution(e,accounts));
            Check(Profit(A.Sales)==day.Revenue && Profit(A.Cost)==-day.Activity[A.Cost] &&
                Profit(A.Sales,A.Cost)==day.Gross && Profit(A.Rent)==-day.Activity[A.Rent] &&
                Profit(Book.Income)==day.Profit,"each drilldown adds to its selected profit component");
            Check(day.CashChange==day.Moves.Received-day.Moves.Paid+day.Moves.Unknown.Net,"cash movements");
            var detail=day.Differences().ToList();
            var grouped=detail.SelectMany(x=>x.Accounts).Concat(Book.Income).Append(A.Cash).ToArray();
            Check(grouped.Length==Enum.GetValues(typeof(A)).Length && grouped.Distinct().Count()==grouped.Length,
                "every account assigned exactly once");
            Check(detail.All(x=>x.Effect==Profit(x.Accounts)),"each cash-to-profit adjustment has matching transactions");
            Check(day.CashChange==day.Profit+day.Differences().Sum(x=>x.Effect),"profit to cash");
            if(to<book.Day)
            {
                var report=new Report(book,from,to);
                Check(day.Profit==report.Profit && day.Gross==report.Gross && day.Revenue==report.Revenue,"statement totals");
                if(from==to && report.Days==1 && book.IsClosed(to))
                {
                    var receipt=DayReceipt.Lines(book,report);
                    Check(receipt.Length<=4 && receipt.Sum(c=>c.Amount)==day.Profit,"daily receipt explains total");
                    var mapped=receipt.SelectMany(c=>c.Accounts).ToArray();
                    Check(mapped.Distinct().Count()==mapped.Length && Book.Income.All(a=>
                        mapped.Contains(a)==(day.Activity[a]!=0)),"no omitted or repeated contributors");
                    foreach(var component in receipt)
                    {
                        var matches=journal.Where(e=>ShopSummary.Touches(e,component.Accounts)).ToArray();
                        Check(component.Amount==Profit(component.Accounts) && matches.Length==component.Vouchers &&
                            matches.Length>0,"receipt amount and count match sources");
                        Check(component.Source==(matches.Length==1?book.Journal.IndexOf(matches[0]):-1),
                            "direct links require exactly one voucher");
                    }
                }
                if(report.Complete)
                    Check(day.Cash==report.Cash && day.CashChange==report.Cash-report.Opening[A.Cash],"closed cash");
            }
            return day;
        }

        internal static void Run()
        {
            void Change(decimal value,decimal prior,string key,decimal? amount)
            {
                var change=Navigation.ProfitChange(value,prior);
                Check(change.Key==key && change.Amount==amount,"change "+value+" vs "+prior);
            }
            Change(-66.66m,-143.57m,"lossShrank",76.91m);
            Change(-17,-14,"lossGrew",3);
            Change(-17,14,"profitToLoss",31);
            Change(4,-14,"lossToProfit",18);
            Change(4,3,"profitRose",1);
            Change(4,7,"profitFell",3);
            Change(4,4,"profitUnchanged",null);
            Change(-2,-2,"profitUnchanged",null);
            Change(0,0,"profitUnchanged",null);
            Change(0,5,"profitToEven",5);
            Change(0,-8,"lossToEven",8);
            Change(-2,0,"lossGrew",2);
            Change(2,0,"profitRose",2);
            Check(Navigation.PeriodAt(1,1,1,false)==(1,0),"no fictitious close on day one");
            Check(Navigation.PeriodAt(29,1,29,false,29)==(29,28),"first session in a late save has no yesterday");
            Check(Navigation.PeriodAt(29,7,29,false)==(29,28) && Navigation.PeriodAt(29,28,29,false)==(29,28),
                "new week and month wait for the first close");
            Check(Navigation.PeriodAt(29,1,29,false)==(28,28) && Navigation.PeriodAt(29,1,29,true)==(29,29),
                "closed and working daily cutoffs");
            Check(Navigation.PeriodAt(16,7,17,false)==(15,16) && Navigation.PeriodAt(16,7,17,true)==(15,17) &&
                Navigation.PeriodAt(16,28,37,true)==(1,28),"change scale around selected day");
            Check(Navigation.OpeningPeriod(22,21,7,2,22) && Navigation.OpeningPeriod(22,22,7,2,22) &&
                !Navigation.OpeningPeriod(22,22,7,2,23) && !Navigation.OpeningPeriod(22,21,1,2,22),
                "first trading morning and live week only");
            Check(Navigation.OpeningPeriod(29,28,28,2,29) && !Navigation.OpeningPeriod(1,21,28,2,22) &&
                Navigation.OpeningPeriod(1,10,28,11,11) && !Navigation.OpeningPeriod(8,14,7,11,22) &&
                !Navigation.OpeningPeriod(22,20,7,2,22),"new month or first session, never a stale selection");
            var b=new Book("summary",27);
            Check(Navigation.PreviousPeriod(b,1)==null && Navigation.PreviousPeriod(b,7)==null &&
                Navigation.PreviousPeriod(b,28)==null,"do not invent history for a new ledger");
            b.Opening(A.Cash,80);
            b.LeaseOpening(70,0);
            var part=new Part("fruit","pear");
            b.Import(part,25,true);
            var open=Verify(b,27,27);
            Check(open.Open && open.Days==1 && open.Estimated && open.Cash==80 && open.Profit==0 &&
                open.Moves.Received==0 && open.Moves.Paid==0,"import is not a receipt");
            b.Sell("sale",36,part);
            b.Buy("stock",5,new Part("pear2","pear"));
            b.Post("insurance",A.Expense,A.Cash,2,Flow.Operating);
            b.LeaseClose(true,70,0);
            var trading=Verify(b,27,27);
            Check(trading.Gross==11 && trading.Profit==-1 && trading.CashChange==29 &&
                trading.Differences().Single(x=>x.Key=="whyRent").Effect==10 &&
                trading.Differences().Single(x=>x.Key=="whyStock").Effect==20,"cash up while trading at a loss");
            b.Close(27,b.Cash);
            var sealedDay=Verify(b,27,27);
            Check(!sealedDay.Open && sealedDay.Estimated && sealedDay.Profit==trading.Profit,"seal preserves totals");
            b.RentPayment(70);
            b.Post("loan",A.Cash,A.Debt,100,Flow.Financing);
            b.Post("interest",A.Interest,A.Cash,5,Flow.Operating);
            b.Post("machine",A.Equipment,A.Cash,30,Flow.Investing);
            var yesterday=new Report(b,27,27);
            var month=new ShopSummary(b,27,28,yesterday);
            Check(month.Profit==-16 && month.Moves.Received==136 && month.Moves.Paid==112 &&
                yesterday.Profit==-1 && yesterday.Moves.Paid==7,"open preview leaves prior report untouched");
            b.Close(28,b.Cash);
            month=Verify(b,27,28);
            Check(Navigation.PreviousStart(b,7)==22 && Navigation.PreviousStart(b,28)==1 &&
                Navigation.PreviousStart(b,3)==0 && Navigation.PreviousStart(b,1)==28,
                "opening links stay on their own calendar grain");
            var gapBook=new Book("inactive",1);
            gapBook.Opening(A.Cash,4);
            gapBook.Close(1,4);
            gapBook.Day=22;
            Check(Navigation.PreviousStart(gapBook,7)==0 && Navigation.PreviousPeriod(gapBook,1)==null,
                "do not call an older close yesterday or last week");
            var lastWeek=Navigation.PreviousPeriod(b,7);
            var lastMonth=Navigation.PreviousPeriod(b,28);
            Check(lastWeek.From==22 && lastWeek.To==28 && lastWeek.Days==2 && !lastWeek.Gap && lastWeek.StartsLate &&
                lastMonth.From==1 && lastMonth.To==28 && lastMonth.Days==2 && !lastMonth.Gap && lastMonth.StartsLate &&
                lastWeek.Profit==month.Profit && lastMonth.Profit==month.Profit &&
                Navigation.PreviousPeriod(b,1).Profit==month.Profit-yesterday.Profit,
                "partial prior week, prior month and yesterday have different dated scopes");
            Check(month.Profit==-16 && month.Moves.Operating.Paid==82 && month.Moves.Investing.Paid==30 &&
                month.Moves.Financing.Received==100,"month-end closing and rent payment");
            b.Post("cancel",A.Expense,A.Cash,12,Flow.Operating);
            b.ReversePost("cancel");
            b.Reconcile(b.Cash+20);
            b.Reconcile(b.Cash-20);
            var cancelled=Verify(b,29,29);
            Check(cancelled.Moves.HasUnknown && cancelled.Moves.Unknown.Net==0 && cancelled.Provisional &&
                cancelled.Moves.Paid==12 && cancelled.Moves.Received==12,"unclassified offsets kept separate from refunds");
            b.Close(29,b.Cash);
            Check(Verify(b,29,29).Moves.HasUnknown,"net zero does not hide unknown activity");
            b.Post("unfinished",A.Cash,A.Sales,1000,Flow.Operating);
            b.ResumeAfterGap(34);
            b.Opening(A.Cash,600);
            b.Post("new sale",A.Cash,A.Sales,90,Flow.Operating);
            var resumed=Verify(b,27,34);
            Check(resumed.Gap && resumed.Cash==690 && resumed.Days==4 && resumed.Profit==74 &&
                resumed.Moves.Received==238,"abandoned tail and replacement opening");
            Check(!Verify(b,30,31).Cash.HasValue && !Verify(b,27,33).Cash.HasValue,"missing closing day never reuses a stale balance");
            b.Close(34,b.Cash);
            Check(Verify(b,27,34).Profit==74,"same result after restart close");
            Check(Verify(b,35,35).Cash==690 && Verify(b,35,35).Profit==0,"quiet new day");

            var clean=new Report(b,27,28);
            var gap=new Report(b,33,34);
            Check(Navigation.GapDescription(gap,clean,true)=="gapCurrent" &&
                Navigation.GapDescription(clean,gap,true)=="gapPrior" &&
                Navigation.GapDescription(gap,gap,true)=="gapBoth" &&
                Navigation.GapDescription(gap,clean)=="compareThisGap" &&
                Navigation.GapDescription(clean,gap)=="comparePriorGap" &&
                Navigation.GapDescription(gap,gap)=="compareGap","distinguish one gap from two");

            var multi=new Book("busy-month-end",28);
            multi.Opening(A.Cash,45);
            multi.Post("receipt-1",A.Cash,A.Sales,20,Flow.Operating);
            multi.Post("receipt-2",A.Cash,A.Sales,5,Flow.Operating);
            multi.Post("overhead",A.Expense,A.Cash,16,Flow.Operating);
            multi.Post("interest",A.Interest,A.Cash,4,Flow.Operating);
            multi.Post("other",A.Cash,A.Other,4,Flow.Operating);
            multi.Post("loss",A.Loss,A.Cash,6,Flow.Operating);
            multi.Close(28,multi.Cash);
            Verify(multi,28,28);
            var busy=DayReceipt.Lines(multi,new Report(multi,28,28));
            Check(busy.Length==4 && busy[0].Amount==25 && busy[0].Source==-1 && busy[0].Vouchers==2 &&
                busy[1].Amount==-16 && busy[2].Amount==-6 && busy[3].Amount==0 && busy[3].Vouchers==2 &&
                busy[3].Accounts.Length==2,"top three, cancelling remainder and month-end transfer");
            bool rejected=false;
            try { DayReceipt.Lines(multi,new Report(multi,27,28)); } catch(ArgumentException) {rejected=true;}
            Check(rejected,"a week cannot appear as a daily receipt");
            Verify(b,34,34);
            Verify(b,28,28);

            var mixed=new Entry {Day=35,Kind=Kind.Post};
            mixed.Lines.Add(new Line {Debit=A.Cash,Credit=A.Sales,Amount=90,Flow=Flow.Operating});
            mixed.Lines.Add(new Line {Debit=A.Expense,Credit=A.Cash,Amount=20,Flow=Flow.Operating});
            mixed.Lines.Add(new Line {Debit=A.Cash,Credit=A.Debt,Amount=50,Flow=Flow.Financing});
            Check(CashMovements.Amount(mixed,ActivityFilter.Received)==140 &&
                CashMovements.Amount(mixed,ActivityFilter.Paid)==-20 &&
                CashMovements.Amount(mixed,ActivityFilter.Received,Flow.Operating)==90 &&
                CashMovements.Amount(mixed,ActivityFilter.All)==120 &&
                !CashMovements.Matches(b,mixed,ActivityFilter.Paid,Flow.Financing),"multi-direction journal breakdown");
            Check(ShopSummary.Contribution(mixed,Book.Income)==70 &&
                ShopSummary.Contribution(mixed,new[]{A.Expense})==-20 &&
                ShopSummary.Contribution(mixed,new[]{A.Sales})==90,"same voucher, different profit components");
            mixed.Kind=Kind.Transfer;
            Check(ShopSummary.Contribution(mixed,Book.Income)==0,"closing transfers are not profit");
            Console.WriteLine("Shop summary: "+checks+" checks for open and closed profit, cash, gaps, and source vouchers passed.");
        }
    }
}
