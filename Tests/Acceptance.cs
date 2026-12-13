using System;
using System.Collections.Generic;
using System.Linq;

namespace ProbablyAccountant
{
    static class Acceptance
    {
        static int assertions;
        static void Test(bool ok,string name)
        {
            if(!ok) throw new Exception(name);
            assertions++;
        }
        static Book Scenario()
        {
            var b=new Book("example",1){AssetLife=100};
            b.Opening(A.Cash,1000);
            var raw=new Part("raw","raw",1,1,A.Raw);
            b.Buy("buy",100,raw); b.Buy("buy",100,raw);
            b.Start("mix","job",raw);
            b.Power("motor","job",10);
            b.Finish("finish","job",new Part("pool","item",2));
            b.Sell("sale",150,new Part("pool","item"));
            b.Sell("sale",150,new Part("pool","item"));
            b.Power("lighting",null,5);
            b.Buy("desk",200,new Part("asset","machine",1,1,A.Equipment));
            Test(Report.WeekToDate(b).Days==0,"today excluded");
            b.Close(1,835);
            int count=b.Journal.Count;
            b.Close(1,835);
            Test(b.Journal.Count==count,"close once");
            return b;
        }
        static void Finance()
        {
            var b=Scenario();
            var r=Report.WeekToDate(b);
            Test(r.Verified && r.CashCheck==0 && r.EquityCheck==0 && r.PositionCheck==0,"three checks");
            Test(r.Revenue==150 && r.Cost==55 && r.Gross==95 && r.Expenses==5 && r.Profit==90,"profit");
            Test(r.Cash==835 && r.Inventory==55 && r.Assets==1090 && r.Equity==1090,"assets");
            Test(r.End[A.Equipment]==200 && r.End[A.Accum]==0 && r.Depreciation==0 &&
                b.Lots["asset"].Net==200 && !b.Journal.Any(e=>e.Kind==Kind.Depreciation),"equipment at cost");
            Test(r.Operating==35 && r.Investing==-200
                && r.Financing==0 && r.Cash-r.Opening[A.Cash]==-165,"cash flows");
            Test(r.Free==-165 && r.BridgeCheck==0 && r.Production==110 && r.Power==15,"FCFF");
            Test(r.Ratios().Count()==12 && r.Ratios().Single(x=>x.Key=="grossMargin").Value==95m/150,"ratios");
            Test(r.Ratios().Single(x=>x.Key=="quick").Reason=="noPayable","NA liability");
            Test(r.MeanInventory==27.5m && r.Turnover==2,"daily mean");
            b.Post("loan",A.Cash,A.Debt,60,Flow.Financing);
            b.Post("payment",A.Debt,A.Cash,20,Flow.Financing);
            b.Post("interest",A.Interest,A.Cash,3,Flow.Operating);
            Test(Report.WeekToDate(b).Cash==835,"frozen");
            b.Close(2,872);
            r=new Report(b,2,2);
            Test(r.Verified && r.Profit==-3 && r.Financing==40 && r.Operating==-3 && r.Debt==40 && r.Free==0,"principal");
            Test(r.Ratios().Single(x=>x.Key=="cashProfit").Reason=="noProfit","NA loss");
            b.Nrv["pool"]=40;
            b.Close(3,872,true);
            Test(b.Lots["pool"].Net==40 && new Report(b,3,3).BridgeCheck==0,"write down");
            b.Close(4,872,false);
            Test(b.Lots["pool"].Net==40,"retain reserve");
            b.Nrv["pool"]=60;
            b.Close(5,872,true);
            Test(b.Lots["pool"].Net==55,"cap reversal");
            b.Nrv["pool"]=40; b.Close(6,872,true);
            b.Use("lost",new Part("pool","item"),A.Loss);
            b.Close(7,872,false);
            Test(!b.Lots.ContainsKey("pool") && b.Balance(A.Goods)==0,"real loss");
            Test(Report.WeekToDate(b).Days==0 && Report.WeekToDate(b).Cash==872,"Monday");
            Test(new Report(b,1,7).Complete && !b.Journal.Any(e=>e.Kind==Kind.Transfer),"weekly");
        }
        static void Periods()
        {
            var b=new Book("dates",6);
            b.Opening(A.Cash,100); b.Opening(A.Debt,-200);
            b.Import(new Part("shoe","shoe"),55);
            b.Close(6,100);
            var r=Report.WeekToDate(b);
            Test(!r.Complete && r.Estimated && r.Revenue==0 && r.Cash==100,"partial opening");
            Test(new Report(b,6,6).Ratios().Single(x=>x.Key=="roe").Reason=="noEquity","negative equity");
            b.Close(7,100);
            while(b.Day<=30)
            {
                b.Post(b.Id("daily"),A.Cash,A.Sales,10,Flow.Operating);
                b.Close(b.Day,b.Cash);
            }
            Test(b.Journal.Count(e=>e.Kind==Kind.Transfer)==1 && b.Balance(A.Retained)==-210,"month close");
            Test(new Report(b,26,30).Profit==50 && new Report(b,22,28).Revenue==70,"cross boundary");
            Test(new Report(b,8,28).EquityCheck==0 && b.Balance(A.Sales)==-20,"roll-forward");
            b.ResumeAfterGap(34); b.Opening(A.Cash,330); b.Close(34,330);
            Test(!new Report(b,30,34).Complete && new Report(b,34,34).Revenue==0 && b.Cash==330,"disabled gap");
            b.Close(35,345); r=new Report(b,35,35);
            Test(!r.Verified && r.Unknown==15 && r.Revenue==0 && r.CashCheck==15,"suspense");
        }
        static void Costs()
        {
            var b=new Book("cost",1){AssetLife=10};
            b.Opening(A.Cash,250);
            Part Raw(decimal units)=>new Part("raw","raw",units,1,A.Raw);
            b.Buy("one",100,Raw(2)); b.Buy("two",50,Raw(3));
            b.Buy("asset",50,new Part("machine","plant",1,1,A.Equipment));
            b.Start("start","batch",Raw(3)); b.MachineJob["machine"]="batch"; b.Close(1,50);
            Test(b.Lots["batch"].Net==90 && b.Lots["raw"].Cost==60 && new Report(b,1,1).BridgeCheck==0,"WIP");
            Test(b.Lots["machine"].Net==50 && b.Balance(A.Accum)==0 && b.Balance(A.Wip)==90,
                "active production does not allocate equipment depreciation");
            // Relative weights 1:6 force a cent remainder without any depreciation in WIP.
            b.Finish("out","batch",new Part("x","x"),new Part("y","y",2,3));
            Test(b.Lots["x"].Cost==12.86m && b.Lots["y"].Cost==77.14m,"rounding");
            b.Move("split",new Part("y","y"),new Part("z","y"));
            b.Move("merge",new Part("z","y"),new Part("y","y"));
            Test(b.Lots["y"].Net==77.14m && b.Balance(A.Goods)==90,"split merge");
            b.Start("recycle","work",new Part("x","x")); b.Finish("cancel","work",new Part("x","x"));
            Test(b.Lots["x"].Net==12.86m && b.Balance(A.Wip)==0,"cancel");
            b.Use("eat",new Part("x","x"),A.Draw);
            b.Close(2,50);
            Test(new Report(b,2,2).EquityCheck==0 && b.Balance(A.Draw)==12.86m,"withdrawal");
            b.Sell("unknown",50,new Part("missing","missing"));
            b.Close(3,100);
            Test(!new Report(b,3,3).Verified && b.Cash==100,"missing cost");
            int n=b.Journal.Count;
            try{b.Buy("bad",10,new Part("one","one"),new Part("invalid","",0));}
            catch(ArgumentException){}
            Test(!b.Lots.ContainsKey("one") && n==b.Journal.Count,"atomic");
        }
        static void Branches()
        {
            var b=Scenario();
            var files=new Dictionary<string,byte[]>();
            string Save()=>Storage.Encode(b,(k,v)=>files.Add(k,v),k=>files.TryGetValue(k,out var v)?v:null);
            Book Load(string token)=>Storage.Decode(token,"example",k=>files[k]);
            string past=Save();
            b.Sell("later",100,new Part("pool","item")); b.Close(2,935);
            string future=Save(); b=Load(past);
            Test(b.Day==2 && b.Cash==835 && b.Lots["pool"].Cost==55 && !b.Journal.Any(e=>e.Id=="later"),"rollback");
            b.Sell("later",50,new Part("pool","item")); b.Close(2,885);
            Test(Load(Save()).Cash==885 && Load(future).Cash==935 && Load(past).Cash==835,"fork");
        }
        public static int Main()
        {
            try {
                Finance(); Periods(); Costs(); Branches();
                StorageTests.Run(); AnalyticsTests.Run(); DailyTests.Run(); LeaseAndBaseTests.Run(); CsvTests.Run();
                ContinuityTests.Run(); ConsumptionTests.Run(); CraftTests.Run();
                BridgeTests.Run(); FinanceTests.Run(); ChartTests.Run(); ReconciliationTests.Run();
                PeriodIndexTests.Run(); LiquidBasisTests.Run(); JournalRowTests.Run();
                ProductionCardTests.Run(); PairedTests.Run(); ReportExportTests.Run(); ShopSummaryTests.Run(); StatementTests.Run();
                StockEvidenceTests.Run(); DocumentExportTests.Run();
                Console.WriteLine("PASS: "+assertions+" acceptance checks + storage, DCF, T-account, lease, BASE, CSV, continuity, FCFF, reconciliation and chart suites.");
                return 0;
            } catch(Exception error) { Console.Error.WriteLine(error); return 1; }
        }
    }
}
