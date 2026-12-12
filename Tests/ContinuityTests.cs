using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;

namespace ProbablyAccountant
{
    internal static class ContinuityTests
    {
        static void Check(bool ok,string message)
        {
            if(!ok) throw new Exception("Continuity: "+message);
        }

        sealed class History
        {
            readonly Dictionary<string,byte[]> files=new Dictionary<string,byte[]>();
            byte[] Read(string path) => files.TryGetValue(path,out var bytes)?bytes:null;
            internal string Save(Book book) => Storage.Encode(book,files.Add,Read);
            internal Book Load(string token) => Storage.Decode(token,"run",Read);
            internal Book Replay(Book book) => Load(Save(book));
        }

        // Synthetic 0.1.0 fixture from 4e01fc5. Cash 200, two ore costing 40,
        // sales 100 on days 1 and 8, all ore + 5 direct power into WIP on day 14.
        // Do not regenerate this with the current encoder in a round-trip test.
        static void Legacy()
        {
            const string token=
                "pa1i.c2f807b62178e90b4ab790d3803cc757dd4b257c34392fcabae551724de44563.H4sIAAAAAAAEAGMuKs1jZG"+
                "Bg4GeAAh4GZMDEAJJkzspPYgQRTIwMqECXgVggAiJA2jnzC1LzMvPSlQ3RDYMCRihm4D6BKYVighEje35RqsLh6UZ4DW"+
                "Lk1sCQYgZqBMmxFSfmpCobMzJw4nUKXwq6DMQpbMWpiTn6QJ+Awg896BgYEUyoSiMCKpnhKo0JqGSBqzQhoJIVrtKUgE"+
                "o2uEozAirZ4SrNCajkAKkGB7KhITmhzAG3yYKATZxwlZYEVHKB3QSOOQMCSrkRSgnFMg9CKaFo5kUoJRTPfEDMmplXUF"+
                "rCyA/MgQqP2iYoQBM9CwMWAAtMJkbsiR5sXm5+SX4ROEez4TUDnHZQZMCa+BDOx5H4GD9lB7a8THrB98jev4qBQRLuHQ"+
                "DCRKy5cAQAAA==";
            var history=new History();
            var b=history.Load(token);
            var old=b.LastClose(14).Seal;
            Check(b.Day==15 && b.Cash==395 && b.Lots["job"].Cost==45 && old.Model==1 &&
                old.Valuation==3785.2978017080452801446898674m && Dcf.AtClose(b,old)?.Equity==old.Valuation,
                "0.1.0 model, active WIP and cash");
            b.Power("motor","job",5);
            b.Finish("output","job",new Part("bar","bar"));
            b.Sell("sale",80,new Part("bar","bar"));
            b.Close(15,475);
            b=history.Replay(b);
            Check(b.LastClose(15).Seal.Model==Dcf.CurrentModel && b.LastClose(14).Seal.Model==1 &&
                Dcf.AtClose(b,b.LastClose(14).Seal)?.Equity==old.Valuation &&
                new Report(b,15,15).Profit==35 && b.Cash==475 && b.Lots.Count==0,"mixed models after upgrade");
            Check(history.Load(token).Lots["job"].Qty==1,"old checkpoint after continuation");

            b.Post("abandoned",A.Cash,A.Sales,70,Flow.Operating);
            b.ResumeAfterGap(19);
            b.Opening(A.Cash,500);
            while(b.Day<=49)
            {
                b.Post(b.Id("daily"),A.Cash,A.Sales,10,Flow.Operating);
                b.Close(b.Day,b.Cash);
            }
            b=history.Replay(b);
            Check(b.LastClose(14).Seal.Valuation==old.Valuation &&
                Dcf.AtClose(b,b.LastClose(19).Seal)?.Reason=="dcfGap" &&
                Dcf.AtClose(b,b.LastClose(48).Seal)?.Reason=="dcfGap" &&
                b.LastClose(49).Seal.Valuation.HasValue,"gap blocks only samples that include it");
            foreach(var seal in b.Journal.Where(e=>e.Kind==Kind.Seal))
                Check(Dcf.AtClose(b,seal)!=null,"replay historical forecast across restarts "+seal.Day);
        }

        static void MissingDays()
        {
            var history=new History();
            var b=new Book("run",4);
            b.Opening(A.Cash,100);
            b.Issue("mortgage.terms");
            b.Import(new Part("old","old"),15);
            b.Post("closed",A.Cash,A.Sales,5,Flow.Operating);
            b.Close(4,105);
            b.Post("open",A.Cash,A.Sales,70,Flow.Operating);
            b=history.Replay(b);
            var daily=new Report(b,4,4);
            Check(daily.Opening.Inventory==15 && daily.Debit[A.Goods]==0 && daily.EquityCheck==0 &&
                daily.Missing && daily.Estimated,"warning interrupted opening");
            var open=new Report(b,4,5);
            Check(open.Days==1 && open.Gap && open.Cash==105 && open.Profit==5 &&
                new TAccount(b,A.Cash,5,5).Closing==175,"working day leaked into reports");
            b.ResumeAfterGap(8);
            b.Opening(A.Cash,240);
            var empty=Report.WeekToDate(b);
            Check(empty.Gap && empty.Days==0 && empty.Cash==105,"no closing at end of missing week");
            b.Post("restart",A.Cash,A.Sales,8,Flow.Operating);
            b.Close(8,248);
            b=history.Replay(b);
            Check(!b.IsClosed(5) && b.IsClosed(8) && !b.IsClosed(9) &&
                b.Entries(5,7).Single().Id=="open" && !b.Entries(7,6).Any(),"restored range index");
            var old=new Report(b,1,7);
            Check(old.Gap && !old.Verified && old.Cash==105 && old.Revenue==5 && old.Operating==5,
                "unsealed historical tail in first partial week");
            var across=new Report(b,4,8);
            Check(across.Gap && !across.Complete && across.Days==2 && across.Revenue==13 &&
                across.Operating==13 && across.Cash==248 && across.Inventory==0 &&
                across.GapCash==135 && across.GapEquity==120 && across.CashCheck==0 &&
                across.EquityCheck==0,"gap combined activity and changes between sealed segments");
            var resumed=new Report(b,8,8);
            Check(resumed.Gap && resumed.Opening[A.Cash]==240 && resumed.Opening.Inventory==0 &&
                resumed.CashCheck==0 && resumed.EquityCheck==0,"restart uses new opening");
            foreach(A a in Enum.GetValues(typeof(A)))
            {
                Check(across.Opening[a]+across.Debit[a]-across.Credit[a]==across.End[a] &&
                    across.End[a]==b.Balance(a),"gap reversal and trial balance "+a);
                Check(new TAccount(b,a,8,8).Closing==b.Balance(a),"gap working balance "+a);
            }
            b.Close(9,248);
            var next=new Report(b,9,9);
            Check(next.Verified && !next.Estimated && next.Cash==248,"old estimated stock after gap");
        }

        static void RepeatedGaps()
        {
            var b=new Book("run",24);
            var goods=new Part("unit","goods");
            b.Opening(A.Cash,100);
            b.Import(goods,20,false);
            b.Sell("first",40,goods);
            b.Close(24,140);
            b.Post("abandoned.sale",A.Cash,A.Sales,900,Flow.Operating);
            b.ResumeAfterGap(26);
            b.Opening(A.Cash,500);
            b.Import(new Part("abandoned","stock"),99);
            // This replacement was itself abandoned before a close.
            b.ResumeAfterGap(28);
            b.Opening(A.Cash,250);
            b.Issue("import.warning");
            b.Opening(A.Debt,-50);
            b.Import(new Part("unit","goods",2),70,false);
            b.Sell("second",89,goods);
            b.Close(28,339);
            // An upgrade on the first day of the next month admits capital
            // today. It must not be absorbed into the previous restart.
            b.OpenCommissary(40,true);
            b.AdvanceGeorgioLoan(9,9);
            b.Post("third",A.Cash,A.Sales,20,Flow.Operating);
            b.Close(29,350);
            b.Post("abandoned.fee",A.Expense,A.Cash,45,Flow.Operating);
            b.ResumeAfterGap(32);
            b.Opening(A.Cash,115);
            b.OpenCommissary(20,false);
            b.Opening(A.Debt,-10);
            b.Post("reward",A.Cash,A.Other,7,Flow.Operating);
            b.Close(32,125); // 3 unclassified, independent of either gap.
            b=new History().Replay(b);

            var empty=new Report(b,25,27);
            Check(empty.Gap && empty.Days==0 && empty.Cash==140 && empty.Opening[A.Cash]==140 &&
                empty.GapCash==0 && !empty.Estimated,"no seal in range keeps the last closed position");
            Check(new TAccount(b,A.Cash,25,25).Closing==1040 && new TAccount(b,A.Cash,26,26).Closing==500,
                "working ledger retains both abandoned days");
            var priorMonth=new Report(b,1,28);
            Check(priorMonth.Days==2 && priorMonth.Gap && !priorMonth.Estimated &&
                priorMonth.GapCash==110 && priorMonth.GapEquity==130 && priorMonth.End[A.Prepaid]==0,
                "an abandoned estimated lot and a later capital voucher stay outside the closed month");
            for(int start=25;start<=28;start++)
            {
                var part=new Report(b,start,29);
                Check(part.Gap && !part.Verified && part.Days==2 && part.Expected==30-start &&
                    part.Opening[A.Cash]==250 && part.Opening.Equity==270 && part.Opening.Inventory==70 &&
                    b.Journal[part.FirstPosting].Id=="second" && part.GapCash==0 && part.GapEquity==0 &&
                    part.Cash==350 && part.Equity==374 && part.Profit==74 && part.Activity[A.Capital]==-30 &&
                    part.CashCheck==0 && part.EquityCheck==0 && part.BridgeCheck==0,
                    "first observed opening excludes abandoned days "+start);
                foreach(A a in Enum.GetValues(typeof(A)))
                    Check(b.Journal.Take(part.OpeningLimit(b)).SelectMany(e=>e.Lines).Sum(l=>l.Delta(a))==
                        part.Opening[a],"opening voucher trace "+a);
            }
            var month=new Report(b,29,31);
            Check(month.Days==1 && month.Gap && month.Opening[A.Cash]==339 && month.Opening[A.Prepaid]==0 &&
                month.End[A.Prepaid]==30 && month.Investing==-9 && month.Operating==20 && month.Cash==350 &&
                month.EquityCheck==0 && month.CashCheck==0 && month.GapCash==0 && month.GapEquity==0,
                "month opening and trailing unsealed activity");
            var all=new Report(b,24,32);
            Check(all.Gap && !all.Complete && all.Days==4 && all.GapCash==-125 && all.GapEquity==-124 &&
                all.Operating==156 && all.Investing==-9 && all.Profit==101 && all.Cash==125 &&
                all.Unknown==3 && all.CashCheck==3 && all.EquityCheck==0 && all.BridgeCheck==0 &&
                all.Ratios().All(x=>!x.Value.HasValue) &&
                Navigation.Compare(all,new Report(b,29,29))==Comparison.Incomplete,
                "keep the actual cash discrepancy and block comparison");
            var starts=Reconciliation.Daily(b,all,t=>t.Assets);
            Check(starts.Select(p=>p.Start).SequenceEqual(new decimal[]{120,320,374,130}) &&
                starts.Average(p=>p.Mean)==all.MeanAssets && all.MeanAssets==252.75m &&
                all.MeanInventory==24.375m && all.MeanEquity==224.875m,
                "use each observed opening exactly once in daily means");
            foreach(A a in Enum.GetValues(typeof(A)))
                Check(all.Opening[a]+all.Debit[a]-all.Credit[a]==all.End[a] &&
                    all.End[a]==new TAccount(b,a,24,32).Closing,"all restart trial legs "+a);
        }

        static void Power()
        {
            var history=new History();
            var b=new Book("run",28);
            b.Opening(A.Cash,200);
            b.Import(new Part("cell","energy",4,1,A.Energy),16);
            var raw=new Part("ore","ore",2,1,A.Raw);
            b.Buy("ore",40,raw);
            b.Power("service/28/POWER_SERVICE",null,5);
            var fixedFee=b.Journal.Last();
            b.Use("power.draw#1",new Part("cell","energy",2,1,A.Energy),A.Expense);
            var draw=b.Journal.Last();
            b.Power("converter#1",null,7);
            var converter=b.Journal.Last();
            b.Start("smelt","furnace",raw);
            var foreign=history.Replay(b);
            Check(!foreign.ReclassifyPower("furnace",draw) && !b.ReclassifyPower("furnace",fixedFee) &&
                !b.ReclassifyPower("missing",converter),"foreign, fixed and unmatched power");
            Check(b.ReclassifyPower("furnace",draw) && b.ReclassifyPower("furnace",converter) &&
                !b.ReclassifyPower("furnace",draw),"one reclassification per meter");
            b=history.Replay(b);
            Check(!b.ReclassifyPower("furnace",b.Journal.Single(x=>x.Id==converter.Id)) &&
                b.Lots["furnace"].Estimated && b.Lots["furnace"].Cost==55,"same-day reload");
            b.Close(28,148);
            var r=new Report(b,28,28);
            Check(r.Verified && r.Profit==-5 && r.Production==55 && r.Power==20 &&
                r.Operating==-52 && r.BridgeCheck==0 && r.End[A.Retained]==5,
                "fixed service expensed, direct energy capitalised once");
            string checkpoint=history.Save(b);
            b.Finish("out","furnace",new Part("bars","bars",2));
            b.Sell("sold",55,new Part("bars","bars"));
            b.Close(29,203);
            Check(new Report(b,29,29).Profit==27.5m && b.Lots["bars"].Net==27.5m,"cross-month cost release");
            var branch=history.Load(checkpoint);
            Check(!branch.ReclassifyPower("furnace",branch.Journal.Single(x=>x.Id==converter.Id)) &&
                branch.Lots["furnace"].Cost==55 && !branch.Lots.ContainsKey("bars"),"old branch power");
            branch.Finish("out","furnace");
            branch.Close(29,148);
            Check(new Report(branch,29,29).Profit==-55 && history.Load(checkpoint).Balance(A.Wip)==55 &&
                history.Replay(b).Cash==203,"cancelled production isolated from successful branch");

            var energy=new Part("gift","energy",1,1,A.Energy);
            b.Gift("free",energy);
            b.Start("job","fresh");
            b.Use("power.draw#2",energy,A.Expense);
            Check(b.ReclassifyPower("fresh",b.Journal.Last()) && !b.Lots["fresh"].Missing,"known free power");
            b.Use("power.draw#3",energy,A.Expense);
            Check(b.ReclassifyPower("fresh",b.Journal.Last()) && b.Lots["fresh"].Missing,"unknown power");
        }

        static void Comparisons()
        {
            var history=new History();
            var b=new Book("run",6);
            b.Opening(A.Cash,100);
            for(int day=6;day<=59;day++)
            {
                b.Post(b.Id("sale"),A.Cash,A.Sales,day,Flow.Operating);
                b.Close(day,b.Cash);
            }
            b.Post("today",A.Cash,A.Sales,5000,Flow.Operating);
            b=history.Replay(b);
            var first=new Report(b,1,28);
            var second=new Report(b,29,56);
            var current=Report.WeekToDate(b);
            var priorWeek=new Report(b,50,52);
            var priorMonth=new Report(b,29,31);
            Check(!first.Gap && first.StartsLate && first.Observed && first.Balanced && first.Days==23 && !first.Verified && first.Profit==391 &&
                first.Opening[A.Cash]==100 && first.Cash==491,"partial first month");
            Check(!first.Complete && first.RecordedFrom==6 && !first.Provisional && first.MarginsAvailable &&
                first.Ratios().Single(x=>x.Key=="netMargin").Value==1 &&
                Navigation.Compare(second,first)==Comparison.Incomplete &&
                Navigation.GapDescription(second,first)=="compareOpening" &&
                !b.HasCloseGap(1,28) && new Reconciliation(b,1,28).FirstMissing==0,
                "first-month evidence supports actual ratios but not a full month comparison");
            Check(second.Verified && second.Profit==1190 && second.End[A.Retained]==-1581 &&
                second.End.Earnings==0 && second.Cash==1681,"second month and cumulative earnings");
            Check(current.Verified && current.Days==3 && current.Profit==174 && current.Cash==1855 &&
                current.Profit-priorWeek.Profit==21 && current.Profit-priorMonth.Profit==84,
                "same elapsed days in prior week and month");
            Check(b.Cash==6855 && b.Journal.Count(e=>e.Kind==Kind.Transfer)==2 &&
                new Report(b,29,59).Profit==1364,"current day or closing transfer in period activity");
        }

        static void Lease()
        {
            var history=new History();
            var b=new Book("run",7);
            b.Opening(A.Cash,400);
            b.LeaseOpening(70,100);
            b=history.Replay(b);
            b.LeaseOpening(70,100);
            Check(b.Balance(A.RentDue)==-160,"opening rent replay");
            b.RentPayment(170);
            b=history.Replay(b);
            b.RentPayment(170);
            b.RentGrace(170);
            b.LeaseClose(true,77,170);
            b.Close(7,230);
            var r=new Report(b,7,7);
            Check(r.Verified && r.Profit==-10 && r.Operating==-170 && r.End.Due==0 && r.BridgeCheck==0,
                "settled rent cannot be reopened by a late duplicate");
        }

        static void Atomic()
        {
            var b=new Book("run",1);
            b.Opening(A.Cash,decimal.MinValue);
            var part=new Part("item","item");
            try { b.Buy("purchase",1,part); throw new Exception("missing overflow"); }
            catch(OverflowException) { }
            Check(!b.Lots.ContainsKey(part.Key) && b.Journal.Count==1 && b.Balance(A.Goods)==0,
                "failed purchase mutated inventory");
            b.Opening(A.Cash,decimal.MaxValue);
            b.Buy("purchase",1,part);
            b.Start("start","batch",part);
            try { b.Start("circular","batch",new Part("batch","batch")); throw new Exception("self-consumption"); }
            catch(ArgumentException) { }
            Check(b.Lots["batch"].Cost==1 && b.Balance(A.Wip)==1,"retry after exception");
        }

        static void LongRun()
        {
            var history=new History();
            bool benchmark=Environment.GetEnvironmentVariable("PA_STORAGE_BENCHMARK")=="1";
            int days=benchmark?1000:112;
            var b=new Book("run",1);
            b.Opening(A.Cash,1000);
            var watch=Stopwatch.StartNew();
            for(int day=1;day<=days;day++)
            {
                for(int j=0;j<10;j++)
                {
                    var p=new Part("item"+j,"item");
                    b.Buy(b.Id("buy"),10,p);
                    b.Sell(b.Id("sell"),15,p);
                }
                b.Close(day,1000+day*50);
            }
            watch.Stop();
            double elapsed=watch.Elapsed.TotalMilliseconds;
            b=history.Replay(b);
            watch.Restart();
            decimal total=0;
            for(int i=1;i<=days;i++) total+=new Report(b,i,i).Cash;
            watch.Stop();
            Check(total==1000m*days+25m*days*(days+1),"individual daily balances");
            if(benchmark) Console.WriteLine($"Live closes: {days} days, {b.Journal.Count} vouchers, {elapsed:F1} ms, "+
                $"daily queries {watch.Elapsed.TotalMilliseconds:F1} ms, summed cash {total}");
            for(int start=1;start<=days;start+=Period.Week)
            {
                int end=Math.Min(days,start+Period.Week-1);
                var r=new Report(b,start,end);
                Check(r.Verified && r.Cash==1000+end*50 && r.Profit==50*r.Days &&
                    r.MeanAssets==1000+25*(start-1+end) && r.BridgeCheck==0,"weekly replay "+start);
                Check(new TAccount(b,A.Cash,start,end).Closing==r.Cash,"indexed T account "+start);
                if(end>=14)
                {
                    var seal=b.LastClose(end).Seal;
                    Check(seal.Valuation.HasValue && Dcf.AtClose(b,seal)?.Equity==seal.Valuation,"DCF replay "+start);
                }
            }
        }

        internal static void Run()
        {
            Legacy();
            MissingDays();
            RepeatedGaps();
            Comparisons();
            Power();
            Lease();
            Atomic();
            LongRun();
        }
    }
}
