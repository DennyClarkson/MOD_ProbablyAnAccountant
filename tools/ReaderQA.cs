using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static ProbablyAccountant.L;

namespace ProbablyAccountant
{
    internal static partial class Reader
    {
        // Compiled only for -ReaderQA. Never assigns Main.Current or asks
        // the game to simulate transactions, save, or change player settings.
        static Book fixture;
        static bool ran;
        static void RunInspection()
        {
            if(ran) return;
            ran=true;
            var source=Main.Current;
            var view=v;
            var language=Language;
            int count=0, labels=0, warnings=0;
            // Record both the callback and the time until pending canvas
            // layout is flushed. Do not mistake deferring work for saving it.
            var renderedPages=new List<(string Page,double Millis,double ThroughLayout,int Collections)>();
            var indexTurns=new List<(string Page,double Millis,double ThroughLayout,int Collections)>();
            var reportTurns=new List<(string Page,double Millis,double ThroughLayout,int Collections)>();
            var turns=new List<(string Page,double Millis,double ThroughLayout,int Collections)>();
            var listTurns=new List<(string Page,double Millis,double ThroughLayout,int Collections)>();
            int blankChecks=0,emptyRows=0;
            void Timing(string group,List<(string Page,double Millis,double ThroughLayout,int Collections)> samples)
            {
                if(samples.Count==0) return;
                var ordered=samples.Select(s=>s.Millis).OrderBy(x=>x).ToArray();
                var settled=samples.Select(s=>s.ThroughLayout).OrderBy(x=>x).ToArray();
                string Quantile(double q)=>ordered[(int)Math.Ceiling(q*ordered.Length)-1].ToString("0.00",
                    System.Globalization.CultureInfo.InvariantCulture);
                Main.Warn("QA time "+group+" n="+ordered.Length+" median="+Quantile(.5)+" p95="+Quantile(.95)+
                    " max="+Quantile(1)+" ms gc="+samples.Sum(s=>s.Collections)+
                    " canvasMedian="+settled[(settled.Length-1)/2].ToString("0.00",System.Globalization.CultureInfo.InvariantCulture)+
                    " canvasP95="+settled[(int)Math.Ceiling(.95*settled.Length)-1].ToString("0.00",System.Globalization.CultureInfo.InvariantCulture));
            }
            var recorded=new HashSet<string>();
            var pages=new List<(string,View)>();
            var summaryKeys=ModHelper.ReadModFileText(Id,"Localization/en.csv").Split('\n')
                .Select(s=>s.Split(',')[0]).Where(s=>s.StartsWith("txn",StringComparison.Ordinal) ||
                    s.StartsWith("svc",StringComparison.Ordinal) || s=="repo" ||
                    s.Length>1 && s[0]=='k' && char.IsUpper(s[1])).ToArray();
            int summaries=0;
            var test=new Book("synthetic-reader-check",1);
            test.Opening(A.Cash,100000m);
            test.Import(new Part("test/coffee","beans",5),100m);
            int fill=-1, sale=-1, missing=-1, rental=-1, giftSale=-1, redeem=-1, purchase=-1, guide=-1, left=-1, paid=-1, loan=-1, tap=-1, pour=-1;
            for(int d=1;d<=57;d++)
            {
                var p=new Part("printed.sample.item.0000000000000000000000000000000000000","probe");
                test.Buy(test.Id("test"),200.25m,p);
                test.Sell(test.Id("test.sale"),345.67m,p);
                test.Post(test.Id("test.service"),A.Expense,A.Cash,20,Flow.Operating);
                if(d>=8 && d<=55)
                {
                    if(d%7!=0) test.LeaseClose(true,209,d>=22 && d<=28?209:0);
                    else if(d==21) test.RentGrace(209);
                    else
                    {
                        paid=test.Journal.Count;
                        test.RentPayment(d==28?418:209);
                    }
                }
                if(d==28) test.Post(test.Id("report.reward"),A.Cash,A.Other,70,Flow.Operating);
                if(d==57)
                {
                    test.Issue("recipe.unfinished#57","recipe#47");
                    test.BaseReceipt("inventory.in#57",new Part("item/115/water_ration_small","water_ration_small"),5);
                    var bottle=new Part("item/398/wine_bottle","wine_bottle");
                    var water=new Part("item/114/water_ration","water_ration");
                    test.Gift("bottle",bottle);
                    test.Buy("bulk",36,new Part(water.Key,water.Type,1,2),new Part("item/116/water_ration","water_ration",1,1));
                    fill=test.Journal.Count;
                    test.BottleInputs(test.Id("wine.water"),bottle,new[]{water},false);
                    var berry=new Part("item/401/wine_berry","wine_berry");
                    test.Gift(test.Id("gift"),berry);
                    test.BottleInputs(test.Id("wine.start"),bottle,new[]{berry},true);
                    test.Finish(test.Id("wine.finish"),bottle.Key,bottle);
                    sale=test.Journal.Count;
                    test.Sell(test.Id("test.sale"),116,bottle);
                    test.Buy(test.Id("bulk"),48,new Part("item/760/wine_berry","wine_berry"),
                        new Part("item/761/wine_berry","wine_berry"),new Part("item/762/wine_berry","wine_berry"));
                    guide=test.Journal.Count;
                    test.Gift(test.Id("story.mentor.grant"),new Part("item/744/aug_id_guide","aug_id_guide"));
                    var found=new Part("pool/junk","junk");
                    for(int i=0;i<13;i++) test.Gift(test.Id("scavenge"),found);
                    left=test.Journal.Count;
                    for(int i=0;i<11;i++) test.Use(test.Id("afterhours.abandon"),found,A.Loss);
                    missing=test.Journal.Count;
                    test.Issue(test.Id("power.unmatched"),"print/item/501/printer");
                    rental=test.Journal.Count;
                    test.LeaseClose(true,209,0);
                }
                test.Close(d,test.Cash);
            }
            test.ResumeAfterGap(60);
            test.Opening(A.Cash,300);
            var zero=new Part("item/14/processed_meat","processed_meat");
            test.Import(zero,25,true);
            giftSale=test.Journal.Count;
            test.Sell(test.Id("zero"),0,zero);
            var stamp=new Part("item/77/food_stamp","food_stamp");
            test.Buy(test.Id("stamp"),17,stamp);
            redeem=test.Journal.Count;
            test.Move(test.Id("commissary.redeem"),stamp,ProbablyAccountant.Book.CommissaryPoints(40));
            purchase=test.Journal.Count;
            test.Move(test.Id("commissary.buy"),ProbablyAccountant.Book.CommissaryPoints(12),
                new Part("item/42/topical_bandage_item","topical_bandage_item"));
            test.LeaseOpening(210,90);
            test.LeaseClose(false,0,0);
            test.Post("mortgage.down/60",A.Shop,A.Cash,100,Flow.Investing);
            loan=test.Journal.Count;
            test.Post("mortgage.loan/60",A.Shop,A.Debt,800);
            var jug=new Part("item/111/large_bottled_water","large_bottled_water",1,50);
            var jar=new Part("item/112/large_bottled_water","large_bottled_water",1,10);
            test.Buy("jug",20,jug);
            test.Buy("jar",10,jar);
            pour=test.Journal.Count;
            test.Pour(jug,jar,true,700,1000,40,null);
            tap=test.Journal.Count;
            test.Tap(jug,false);
            test.Close(60,test.Cash);
            test.Post("mortgage.principal/3",A.Debt,A.Cash,100,Flow.Financing);
            test.Post("mortgage.interest/3",A.Interest,A.Cash,5,Flow.Operating);
            test.Power("service/61/POWER_SERVICE",null,6);
            test.Post("service/61/INSURANCE_SERVICE",A.Expense,A.Cash,5,Flow.Operating);
            test.Post("service/61/JANITORIAL_SERVICE",A.Expense,A.Cash,4,Flow.Operating);
            test.Buy("discount",7,new Part("item/1002/nutrifruit","nutrifruit"));
            for(int n=1;n<=43;n++)
                test.Buy(test.Id("stock"),n*.01m,new Part("item/"+(2100+n)+"/wine_berry","wine_berry",n));
            foreach(var lot in test.Lots)
                test.Nrv[lot.Key]=lot.Key=="item/1002/nutrifruit"?4:lot.Value.Cost;
            test.Close(61,test.Cash,true);
            var special=new Dictionary<View,Book>();
            var monday=new Book("opening-period",2);
            monday.Opening(A.Cash,190);
            for(int day=2;day<=28;day++)
            {
                var item=new Part("test/pear"+day,"pear");
                monday.Buy(monday.Id("stock"),12.25m,item);
                monday.Sell(monday.Id("sale"),21,item);
                monday.Post("service/"+day+"/CLEANING",A.Expense,A.Cash,day==28?7:15,Flow.Operating);
                if(day==28) monday.Post("service/28/SECOND",A.Expense,A.Cash,8,Flow.Operating);
                monday.Close(day,monday.Cash);
            }
            var factory=new Book("manufacturing",26);
            factory.Opening(A.Cash,145);
            var pieces=Enumerable.Range(1,11).Select(n=>new Part("item/"+(790+n)+"/wine_berry","wine_berry")).ToArray();
            factory.Buy("lot",55,pieces);
            int feed=factory.Journal.Count;
            factory.Start(factory.Id("print.start"),"print/item/501/printer",pieces);
            factory.Close(26,factory.Cash);
            int charge=factory.Journal.Count;
            factory.Power("converter/26","print/item/501/printer",7);
            int released=factory.Journal.Count;
            factory.Finish(factory.Id("print.finish"),"print/item/501/printer",
                new Part("item/808/water_ration_small","water_ration_small",1,3),
                new Part("pool/paper","paper",1,1));
            int fallback=factory.Journal.Count;
            factory.Finish(factory.Id("mod.finish"),"absent/item/111/printer",
                new Part("pool/junk","junk",1,20),new Part("item/745/unidentified_material_extended","unknown"));
            factory.Close(27,factory.Cash);
            factory.Gift("repeat",pieces[0]);
            var firstSession=new Book("opening-session",25);
            firstSession.Opening(A.Cash,250);
            Book Visit(bool pay)
            {
                var b=new Book(pay?"rent-paid":"rent-carried",27);
                b.Opening(A.Cash,pay?300:10);
                b.LeaseOpening(229,0);
                b.Power("service/27/POWER_SERVICE",null,5);
                b.LeaseClose(true,229,0);
                b.Close(27,b.Cash);
                if(pay) b.RentPayment(229); else b.RentGrace(229);
                return b;
            }
            var loss=new Book("lost-quantity",25);
            loss.Opening(A.Cash,3);
            var scrap=new Part("pool/junk","junk");
            loss.Gift(loss.Id("scavenge"),scrap);
            loss.Close(25,3);
            loss.Use(loss.Id("theft"),scrap,A.Loss);
            loss.LeaseClose(true,229,0);
            var crate=new Book("free-order",28);
            crate.Opening(A.Cash,3);
            crate.Buy(crate.Id("RunStats.OnItemBought"),0,new Part("item/2021/luxury_supply_crate","luxury_supply_crate"));
            crate.RentGrace(229);
            var settled=Visit(true);
            var grace=Visit(false);
            var outing=new Book("quantity-only",21);
            outing.Opening(A.Cash,14);
            outing.Close(21,14);
            var junk=new Part("pool/junk","junk");
            for(int i=0;i<6;i++) outing.Gift(outing.Id("scavenge"),junk);
            for(int i=0;i<5;i++) outing.Use(outing.Id("afterhours.abandon"),junk,A.Loss);
            var counts=new Book("stock-counts",4);
            counts.Opening(A.Cash,140);
            var counted=new Part("item/321/wine_berry","wine_berry");
            counts.BaseReceipt(counts.Id("inventory.in"),counted,9);
            counts.Use(counts.Id("inventory.out"),counted,A.Suspense);
            counts.Issue(counts.Id("inventory.reason"),counted.Key);
            counts.BaseReceipt(counts.Id("inventory.in"),new Part("pool/junk","junk",12),24);
            counts.Sell(counts.Id("sale"),15);
            counts.Issue(counts.Id("dismantle.review"));
            counts.Adjust(counts.Id("energy.in"),new Part("power/item/23/test","test",2,1,A.Energy),null);
            counts.BaseReceipt(counts.Id("inventory.in"),new Part("item/19/test","test"),null);
            counts.Issue(counts.Id("other"));
            counts.Close(4,counts.Cash-1);
            // Exercise Unity's bundled ZIP writer and both translation paths
            // without writing synthetic documents to the player's exports.
            try
            {
                byte[] Asset(string file)=>ModHelper.ReadModFileBytes(Id,"Reports/"+file);
                foreach(string locale in new[]{"Auto","简体中文","English"})
                {
                    Language=locale;
                    var bytes=ReportExport.Workbook(counts,4,5,2,false,k=>T(k),Summary,Asset);
                    if(bytes.Length<1000 || bytes[0]!='P' || bytes[1]!='K') Emit("workbook "+locale);
                }
                var document=FinancialPdf.Create(counts,4,4,1,false,k=>Lookup("zh",k),k=>Lookup("en",k),Asset("ShopLedger.ttf"));
                if(document.Length<50000 || document[0]!='%') Emit("PDF document");
                Main.Warn("QA documents auto/zh/en and bilingual PDF, in memory");
            }
            catch(Exception ex) { Emit("documents "+ex); }
            finally { Language=language; }
            foreach(string lang in new[]{"English","简体中文"})
            {
                void Start(Book opening,string section,int span,bool quote=false,bool balances=false)
                {
                    int day=opening.Day;
                    var f=new View{Page=section,From=Period.Start(day,span),To=Live(section)?day:day-1,Span=span,Compare=quote,ShowBalances=balances};
                    special.Add(f,opening);
                    pages.Add((lang,f));
                }
                void Recipe(int n,int offset=0,bool plain=false)
                {
                    int day=factory.Journal[n].Day;
                    var page=new View{Page="voucher",From=day,To=day,Span=1,Selected=n,Offset=offset,AllLines=plain};
                    special.Add(page,factory);
                    pages.Add((lang,page));
                }
                void Example(Book sample,View page)
                {
                    special.Add(page,sample);
                    pages.Add((lang,page));
                }
                Example(firstSession,new View{Page="exportBook",From=25,To=25,Span=1});
                foreach(string section in new[]{"journal","review","statements","voucher","memoGroup"})
                    Example(counts,new View { Page=section,From=4,To=4,Span=1,Sheet=1,
                        Selected=section=="voucher"?2:section=="memoGroup"?1:-1,Until=section=="memoGroup"?5:0 });
                Example(counts,new View{Page="journal",From=4,To=4,Span=1,Quality=Reconciliation.CashDifference,Filters=true});
                Recipe(feed);Recipe(feed,1);Recipe(feed,plain:true);
                Recipe(charge);Recipe(released);Recipe(released,1);Recipe(released,plain:true);
                Recipe(fallback);
                Start(firstSession,"valuation",7);
                foreach(int cutoff in new[]{7,14,20,21,28})
                {
                    var sample=new View{Page="valuation",From=1,To=cutoff,Span=28};
                    special.Add(sample,monday);
                    pages.Add((lang,sample));
                }
                Start(firstSession,"overview",7);
                Start(firstSession,"overview",28,true);
                var cashChart=new View{Page="charts",From=8,To=28,Span=21,Weekly=true,Chart=Charts.FreeHistory};
                special.Add(cashChart,monday);
                pages.Add((lang,cashChart));
                Start(monday,"overview",7);
                Start(monday,"overview",28,true);
                Start(monday,"tDaily",1);
                Start(outing,"tDaily",1);
                Start(outing,"tDaily",1,balances:true);
                Start(outing,"ratios",7);
                Start(monday,"journal",1);
                foreach(string metric in new[]{"days","inv"})
                {
                    var item=new View{Page="evidence",From=1,To=28,Span=28,Offset=2,Evidence=metric};
                    special.Add(item,monday);
                    pages.Add((lang,item));
                }
                foreach(string page in new[]{"overview","statements","ratios","review","history","charts","premises"})
                {
                    var first=new View{Page=page,From=1,To=28,Span=28,Weekly=true,Expanded=-1};
                    special.Add(first,monday);
                    pages.Add((lang,first));
                }
                foreach(string page in new[]{"overview","statements","ratios","charts"})
                {
                    var second=new View{Page=page,From=8,To=14,Span=7,Weekly=true,Compare=true,Expanded=-1};
                    special.Add(second,monday);
                    pages.Add((lang,second));
                }
                Start(settled,"tDaily",1);
                Start(loss,"tDaily",1);
                Start(crate,"tDaily",1);
                Start(grace,"tDaily",1);
                Start(outing,"premises",7);
                foreach(var key in Menu.Concat(new[]{"voucher","account","review"}))
                {
                    int n=key=="statements" || key=="notes"?4:key=="charts"?10:key=="ratios"?12:1;
                    for(int i=0;i<n;i++) pages.Add((lang,new View{
                        Page=key, From=29, To=56, Span=28, Selected=key=="voucher"?3:-1, Sheet=i, Chart=i, Weekly=i%2==0,
                        Compare=true, Expanded=i, Focus=key=="account"?new[]{A.Cash}:null
                    }));
                }
                void Add(string section, int from, int to, Action<View> change=null)
                {
                    var f=new View{Page=section,From=from,To=to,Span=to-from+1};
                    change?.Invoke(f);
                    pages.Add((lang,f));
                }
                Add("notes",62,62,x=>x.Sheet=1);
                Add("notes",1,61,x=>x.Sheet=0);
                for(int i=-1;i<CostTopics.Length;i++)
                    Add("notes",1,61,x=>{x.Sheet=2;x.Expanded=i;});
                Add("journal",1,56,x=>{x.Account=1;x.CashFlow=Flow.Operating;x.SealedOnly=true;});
                Add("journal",29,56,x=>{x.Activity=ActivityFilter.Received;x.Filters=true;x.Advanced=true;x.Dates=true;});
                Add("journal",29,56,x=>{x.Activity=ActivityFilter.Paid;x.CashFlow=Flow.Operating;x.Filters=true;});
                Add("journal",29,56,x=>{x.Activity=ActivityFilter.Activity;x.Focus=ProbablyAccountant.Book.Income;x.Metric="net";});
                Add("journal",29,56,x=>{x.Activity=ActivityFilter.Activity;x.Focus=new[]{A.Cost};x.Metric="shopSoldCost";x.Filters=true;});
                Add("voucher",29,56,x=>{x.Selected=tap;x.Raw=true;});
                Add("journal",29,56,x=>{x.Activity=ActivityFilter.Activity;x.Focus=StockAccounts;x.Metric="whyStock";x.Adjustment=true;});
                Add("overview",36,37,x=>{x.Span=7;x.Full=true;});
                Add("overview",57,61,x=>x.Span=7);
                Add("overview",57,57,x=>x.Span=7);
                Add("overview",61,61);
                Add("overview",8,14,x=>{x.Explain=true;x.Dates=true;});
                Add("overview",57,56,x=>x.Span=7);
                Add("overview",58,59);
                Add("overview",57,61,x=>x.Explain=true);
                Add("overview",60,60,x=>x.Advanced=true);
                Add("overview",60,60,x=>x.Explain=true);
                Add("preview",62,62);
                Add("preview",57,62,x=>x.Explain=true);
                Add("ratios",1,1,x=>x.Expanded=3);
                Add("ratios",1,7,x=>x.Expanded=6);
                Add("ratios",36,36,x=>{x.Expanded=11;x.Span=7;x.Full=true;});
                Add("ratios",29,56,x=>{x.Expanded=-1;x.Advanced=true;});
                Add("ratios",57,61,x=>{x.Expanded=9;x.Span=7;x.Full=true;});
                Add("tDaily",62,62,x=>x.Bookmarks=true);
                Add("tDaily",57,62,x=>{x.Span=28;x.Dates=true;x.Advanced=true;});
                Add("journal",1,57,x=>x.Quality=Reconciliation.Unresolved);
                Add("review",57,57,x=>x.Span=7);
                for(int sheet=0;sheet<4;sheet++)
                {
                    Add("statements",29,56,x=>{x.Sheet=sheet; x.AllLines=true;});
                    Add("statements",1,7,x=>x.Sheet=sheet);
                }
                Add("statements",57,56,x=>x.Span=7);
                Add("statements",57,57,x=>x.Span=7);
                Add("statements",57,60,x=>x.Span=7);
                Add("statements",50,61,x=>x.Sheet=2);
                Add("statements",50,61,x=>x.Sheet=3);
                Add("review",50,61);
                Add("trial",29,56,x=>{x.Focus=ProbablyAccountant.Book.Income;x.Metric="net";x.ReadMetric=p=>p.Profit;});
                Add("trial",8,14,x=>{x.Focus=new[]{A.Sales,A.Cost};x.Metric="gross";x.ReadMetric=p=>p.Gross;});
                Add("trial",8,14,x=>{x.Focus=Operations;x.Metric="ebit";x.ReadMetric=p=>p.EBIT;});
                Add("statements",36,37,x=>{x.Span=7;x.Full=true;});
                Add("statements",61,61);
                Add("journal",57,61,x=>x.Quality=2);
                Add("voucher",60,60,x=>x.Selected=giftSale);
                foreach(int day in new[]{2,21,28,56,57,60,61})
                    Add("voucher",1,61,x=>x.Selected=test.LastClose(day).Next-1);
                Add("valuation",57,57,x=>x.Span=7);
                foreach(int day in new[]{2,14,17,56,59,61}) Add("valuation",day,day);
                for(int n=0;n<3;n++) Add("valuation",29,56,x=>{x.Sheet=1;x.Selected=n;});
                Add("charts",50,56,x=>x.Chart=Charts.ProjectionChart);
                Add("charts",57,57,x=>x.Chart=Charts.ProjectionChart);
                Add("charts",1,57,x=>x.ChartDay=22);
                Add("charts",1,57,x=>x.ChartDay=57);
                Add("charts",2,23,x=>x.Weekly=true);
                Add("charts",8,14,x=>{x.Chart=Charts.FreeHistory;x.ChartDay=11;});
                Add("charts",1,23,x=>x.Weekly=true);
                Add("charts",2,21,x=>x.Weekly=true);
                Add("charts",1,1,x=>x.Chart=8);
                Add("charts",22,23,x=>{x.ChartDay=23;x.Weekly=x.Compare=true;x.Span=7;});
                Add("charts",29,29,x=>{x.Chart=1;x.Compare=true;});
                Add("charts",35,35,x=>{x.Chart=7;x.Compare=true;});
                Add("charts",58,58,x=>x.Chart=2);
                Add("charts",61,61,x=>x.Chart=7);
                Add("charts",57,61,x=>{x.Chart=5;x.Weekly=x.Compare=true;x.Span=7;});
                Add("charts",61,61,x=>{x.Chart=7;x.Compare=true;x.Span=7;});
                foreach(string evidence in new[]{"assets","owners","inv","days"})
                    Add("evidence",29,56,x=>x.Evidence=evidence);
                Add("journal",1,57,x=>{x.Filter="item/115/water_ration_small";x.Exact=true;});
                Add("history",57,57);
                Add("history",1,61,x=>x.Offset=2);
                Add("history",1,61,x=>x.HistoryUnit=7);
                Add("history",1,61,x=>x.HistoryUnit=28);
                Add("lots",60,61,x=>x.Account=6);
                Add("lots",60,61,x=>x.Filter="nutrifruit");
                Add("lots",60,61,x=>x.Filter="water");
                Add("lots",60,61,x=>x.Filter="item/###");
                Add("lots",60,61,x=>{x.Filter="wine_berry";x.Offset=4;});
                Add("lots",60,61,x=>{x.Filter="wine_berry";x.LotSort=LotOrder.Quantity;});
                Add("journal",61,61,x=>{x.Activity=ActivityFilter.Paid;x.Offset=4;});
                Add("journal",61,61,x=>x.Filter="wine_berry");
                foreach(var key in new[]{jug.Key, jar.Key, ProbablyAccountant.Book.CommissaryKey,
                    "test/coffee", "item/760/wine_berry", "item/398/wine_bottle"})
                    Add("lotCard",62,62,x=>x.Filter=key);
                foreach(LotOrder order in Enum.GetValues(typeof(LotOrder))) Add("lots",60,61,x=>x.LotSort=order);
                foreach(int index in new[]{paid,loan,pour,tap}) Add("voucher",1,61,x=>x.Selected=index);
                Add("tDaily",1,56,x=>{x.SingleAccount=true;x.Account=Array.IndexOf(Accounts,A.RentDue);});
                Add("tDaily",1,1,x=>{x.SingleAccount=true;x.Account=Array.IndexOf(Accounts,A.Cash);});
                Add("tDaily",1,56,x=>x.Offset=int.MaxValue);
                Add("exportBook",1,62);
                Add("exportBook",62,62);
                Add("exportBook",29,56);
                Add("exportBook",29,56,x=>{
                    x.ExportFormat="Excel";
                    x.ExportPath=new string('W',90)+"/exports/D29-56-20261212-080000-1234567.xlsx";
                });
                Add("premises",8,14);
                Add("premises",15,21);
                Add("premises",1,28,x=>x.Offset=2);
                Add("premises",57,61);
                Add("premises",62,62);
                Add("premises",57,62,x=>{x.Span=7;x.Advanced=true;});
                Add("premises",62,62,x=>x.Dates=true);
                Add("premises",62,62,x=>x.Adjustment=true);
                Add("tDaily",62,62,x=>x.Adjustment=true);
                Add("premises",62,62,x=>{x.Compare=true;x.Raw=true;});
                Add("premises",62,62,x=>{x.Compare=true;x.Dates=false;});
                Add("tDaily",62,62,x=>{x.Compare=true;x.Raw=true;});
                Add("tDaily",62,62,x=>{x.Compare=true;x.Dates=true;});
                Add("journal",61,61,x=>{x.Activity=ActivityFilter.Paid;x.Services=true;x.SealedOnly=true;});
                Add("tDaily",62,62,x=>x.Advanced=true);
                Add("tDaily",62,62,x=>x.Dates=true);
                Add("premises",60,61);
                Add("voucher",60,60,x=>x.Selected=redeem);
                Add("voucher",60,60,x=>x.Selected=purchase);
                Add("journal",1,62,x=>{x.Filter=ProbablyAccountant.Book.CommissaryKey;x.Exact=true;});
                Add("journal",1,62,x=>x.Offset=3);
                Add("tDaily",1,62,x=>x.Offset=2);
                foreach(int selected in new[]{fill,sale,missing,rental,guide,left}) Add("voucher",57,57,x=>x.Selected=selected);
                Add("tDaily",8,21);
                Add("tDaily",57,57);
                Add("tDaily",57,57,x=>{x.SingleAccount=true;x.Account=Array.IndexOf(Accounts,A.Goods);});
                Add("tDaily",1,1);
                Add("tDaily",58,58);
                Add("journal",57,57,x=>x.CashFlow=Flow.None);
                Add("journal",57,57,x=>x.Individual=true);
                Add("journal",1,61,x=>x.Individual=true);
                Add("memoGroup",57,57,x=>{x.Selected=left-13;x.Until=left;});
                Add("memoGroup",57,57,x=>{x.Selected=left;x.Until=left+11;x.Offset=1;});
                Add("journal",1,62,x=>{x.Filter="item/398/wine_bottle";x.Exact=true;});
                Add("voucher",57,57,x=>x.Selected=sale-2);
                Add("voucher",57,57,x=>x.Selected=sale-1);
                Add("voucher",57,57,x=>{x.Selected=sale-1;x.AllLines=x.Raw=true;});
                for(int j=0;j<summaryKeys.Length;j+=Rows) Add("journal",1,56,x=>x.Selected=j);
            }
            bool restored=false;
            void Restore()
            {
                if(restored) return;
                restored=true;
                fixture=null;Language=language;
                if(!ReferenceEquals(Main.Current,source)) return;
                v=view;
                if(ui?.Handle?.root)
                {
                    var block=ui.Handle.ContentRoot.GetComponent<CanvasGroup>();
                    if(block) block.interactable=true;
                    Render();
                }
                if(summaries!=2*summaryKeys.Length) Emit("summary coverage="+summaries+" expected="+2*summaryKeys.Length);
                if(test.TraceCost(redeem,ProbablyAccountant.Book.CommissaryKey)!=17 ||
                    test.TraceCost(purchase,ProbablyAccountant.Book.CommissaryKey)!=5.10m) Emit("commissary transfer cost");
                if(turns.Count<8 || blankChecks<1) Emit("sheet turn coverage "+turns.Count+" blanks="+blankChecks);
                if(emptyRows<2 || listTurns.Count<24) Emit("insufficient list turns "+listTurns.Count+" blanks="+emptyRows);
                if(listTurns.Count(t=>t.Page=="evidenceTurn")<20) Emit("missing evidence turns");
                if(listTurns.Count(t=>t.Page=="historyTurn")<10) Emit("missing history turns");
                foreach(var g in listTurns.GroupBy(t=>t.Page)) Timing(g.Key,g.ToList());
                Timing("sheetTurn",turns);
                foreach(var viewMode in new[]{"draft","condensed","expanded"})
                    if(indexTurns.Count(t=>t.Page==viewMode)!=12) Emit("index coverage "+viewMode);
                Timing("menu",indexTurns);
                if(reportTurns.Count<20) Emit("statement turn coverage "+reportTurns.Count);
                Timing("reportTurn",reportTurns);
                Timing("all",renderedPages);
                foreach(var g in renderedPages.GroupBy(p=>p.Page).OrderBy(g=>g.Key)) Timing(g.Key,g.ToList());
                Main.Warn("QA result pages="+count+" labels="+labels+" summaries="+summaries+" flags="+warnings+" synthetic="+
                    test.LastClose(56).Seal.Valuation+" sourceUnchanged="+ReferenceEquals(source,Main.Current));
            }
            void Emit(string line)
            {
                if(recorded.Add(line)){Main.Warn("QA "+line);warnings++;}
            }
            void CheckMenu(string at)
            {
                bool search=v.Page=="journal" && v.Advanced && v.Dates && v.Activity==ActivityFilter.Received;
                if(!search && !(v.Page=="statements" && v.Sheet==2 && v.From==29 && v.To==56)) return;
                var owner=ui;
                var content=scroll.content;
                var draft=search?content.GetComponentInChildren<TMP_InputField>(false):null;
                string original=draft?draft.text:"";
                if(draft) draft.SetTextWithoutNotify("Pear 512");
                bool open=v.Advanced;
                for(int i=0;i<6;i++)
                {
                    int gc=GC.CollectionCount(0);
                    var timer=System.Diagnostics.Stopwatch.StartNew();
                    more.onClick.Invoke();
                    double callback=timer.Elapsed.TotalMilliseconds;
                    Canvas.ForceUpdateCanvases();
                    indexTurns.Add((search?"draft":v.AllLines?"expanded":"condensed",callback,
                        timer.Elapsed.TotalMilliseconds,GC.CollectionCount(0)-gc));
                    open=!open;
                    if(owner!=ui || content!=scroll.content || open!=v.Advanced ||
                        sections[SettingsIndex-1].gameObject.activeSelf!=open ||
                        more.GetComponentInChildren<TextMeshProUGUI>(false).text!=T(open?"lessReports":"moreReports") ||
                        search && (!draft || draft.text!="Pear 512")) Emit(at+" menu rebuilt the page");
                }
                if(draft) draft.SetTextWithoutNotify(original);
            }
            void CheckBatch(string at)
            {
                if(fixture!=factory || v.Page!="voucher") return;
                int index=v.Selected;
                var copy=v.Copy();
                var texts=scroll.content.GetComponentsInChildren<TextMeshProUGUI>(false).Select(t=>t.text).ToArray();
                string toggle=T(v.AllLines?"batchReturn":"batchPostings");
                if(!texts.Contains(toggle) || !texts.Contains(T("productionTrace"))) Emit(at+" missing cost controls");
                if(v.AllLines)
                {
                    if(!texts.Contains(T("debit")) || !texts.Contains(T("credit"))) Emit(at+" missing detail postings");
                    return;
                }
                if(index==fallback && (!texts.Contains(T("batchBase")) || !texts.Contains("—")))
                    Emit(at+" missing unpriced output");
                if(index==released && (!texts.Contains(T("batchOnce")) || !texts.Contains("62")))
                    Emit(at+" wrong output total");
                var rows=scroll.content.GetComponentsInChildren<Button>(false).Where(b=>b.name=="CSA.Record").ToArray();
                int visible=index==released?(v.Offset==1?5:9):index==feed?(v.Offset==1?2:9):0;
                if(visible!=0 && (rows.Length<visible || index==released && rows.Length!=visible)) Emit(at+" missing parts "+index);
                int size=Back.Count;
                if(index==released && v.Offset==0 || index==feed && v.Offset==0)
                {
                    rows[0].onClick.Invoke();
                    if(Back.Count!=size+1 || index==released && (v.Page!="voucher" || v.Selected!=feed) ||
                       index==feed && (v.Page!="journal" || v.Until!=feed+1 || v.To!=26 || v.Filter!=pieces[0].Key || !v.Exact))
                        Emit(at+" wrong batch source "+index);
                    if(Back.Count>size) {v=Back.Pop();Render();}
                }
                scroll.content.GetComponentsInChildren<Button>(false).First(b=>
                    b.GetComponentsInChildren<TextMeshProUGUI>(false).Any(t=>t.text==toggle)).onClick.Invoke();
                if(!v.AllLines || v.Selected!=index || Back.Count!=size) Emit(at+" wrong batch toggle");
                v=copy;Render();
            }
            void CheckHome(string at)
            {
                var root=ui.Handle.ContentRoot;
                var icons=root.GetComponentsInChildren<Image>(false).Where(i=>i.name=="CSA.MoneyIcon").ToArray();
                bool strip=v.Page=="tDaily" && v.To>=Book.First ||
                    (v.Page=="overview" || v.Page=="preview") && v.To>=v.From && (r==null || r.Days>0) ||
                    v.Page=="voucher" && v.Selected>=0 && Book.Journal[v.Selected].Kind==Kind.Seal;
                if(icons.Length!=(strip?4:0) || icons.Any(i=>i.raycastTarget || !i.sprite ||
                   !i.GetComponentInParent<Button>().interactable) || icons.Select(i=>i.sprite).Distinct().Count()!=icons.Length)
                    Emit(at+" wrong money symbols");
                if(fixture!=monday || v.Page!="tDaily" && (v.Page!="preview" || v.Span!=7)) return;
                bool red=v.Page=="tDaily";
                var initial=v.Copy();
                int countBefore=Back.Count;
                Button Find(string text)=>root.GetComponentsInChildren<Button>(false).FirstOrDefault(b=>
                    b.GetComponentsInChildren<TextMeshProUGUI>(false).Any(t=>t.text==text));
                void Click(string text)
                {
                    var b=Find(text);
                    if(!b || !b.interactable) {Emit(at+" unavailable "+text);return;}
                    b.onClick.Invoke();
                }
                if(red)
                {
                    if(Find(T("cashOnly")) || Find(T("tExample"))) Emit(at+" redundant quiet controls");
                    int index=Book.LastClose(28).Next-1;
                    Click(T("daySlip")+"  "+VoucherId(index)+"  ›");
                    if(v.Page!="voucher" || v.Selected!=index) Emit(at+" wrong home slip");
                    if(Back.Count>countBefore) {v=Back.Pop();Render();}
                    Click(T("howCash")+"  ›");
                    if(v.Page!="overview" || !v.Explain || v.From!=28 || v.To!=28) Emit(at+" wrong home cash");
                    if(Back.Count>countBefore) {v=Back.Pop();Render();}
                    foreach(var part in DayReceipt.Lines(Book,new Report(Book,28,28)))
                    {
                        Click(T("a"+part.Accounts[0]));
                        if(part.Source>=0)
                        {
                            if(v.Page!="voucher" || v.Selected!=part.Source) Emit(at+" wrong receipt voucher");
                        }
                        else if(v.Page!="journal" || v.From!=28 || v.To!=28 || v.Activity!=ActivityFilter.Activity ||
                            !v.SealedOnly || v.Focus==null || !v.Focus.SequenceEqual(part.Accounts))
                            Emit(at+" wrong receipt list");
                        if(Back.Count>countBefore) {v=Back.Pop();Render();}
                    }
                    Click(T("quietShow"));
                    if(!v.ShowBalances || !Find(T("cashOnly"))) Emit(at+" hidden accounts");
                    Click(T("quietHide"));
                }
                void Date(string key,int start,int stop,int span)
                {
                    Click(T(key));
                    var active=Find(T(key));
                    if(v.From!=start || v.To!=stop || v.Span!=span || v.Page!=(red?"tDaily":stop==29?"preview":"overview") ||
                        !active || active.name!="CSA.Active" || v.ShowBalances || v.Explain || v.Dates || v.Offset!=0)
                        Emit(at+" incorrect shortcut "+key+" "+v.Page+" "+v.From+"/"+v.To);
                }
                Date("prevMonth",1,28,28);
                Date("thisMonth",29,29,28);
                Date("prevWeek",22,28,7);
                Date("thisWeek",29,29,7);
                Date("yesterday",28,28,1);
                Date("backToday",29,29,1);
                Click(Range(29,29)+"   +");
                if(!v.Dates || !Find(T("jumpDate"))) Emit(at+" missing custom dates");
                if(!red)
                {
                    Date("yesterday",28,28,1);
                    Click(Range(28,28)+"   +");
                    var input=root.GetComponentsInChildren<TMP_InputField>(false).FirstOrDefault();
                    if(!input) Emit(at+" custom day input missing");
                    else
                    {
                        input.text="29";
                        Click(T("jumpDate"));
                        if(v.Page!="preview" || v.From!=29 || v.To!=29) Emit(at+" typed today moved back");
                    }
                }
                if(Back.Count!=countBefore) Emit(at+" date change pushed history");
                while(Back.Count>countBefore) Back.Pop();
                v=initial;Render();
            }
            void CheckTurns(RectTransform page,string at)
            {
                var buttons=page.GetComponentsInChildren<Button>(false).Where(b=>b.name=="CSA.Turn").ToArray();
                if(buttons.Length<2) return;
                var owner=ui;
                var account=v.SingleAccount?(A?)Accounts[v.Account]:null;
                var original=v.Offset;
                int step=buttons[1].interactable?1:-1;
                // Close to the end as well as ordinary sheets, with all the
                // original controls still present and the same date selected.
                var sequence=new List<(int Button,int Page)>{(step>0?1:0,original+step),(step>0?0:1,original)};
                var initial=new PairedLedger(Book,v.From,v.To,account,original,SheetRows);
                if(initial.Pages>3 && buttons.Length!=4) {Emit(at+" missing first or last sheet");return;}
                if(initial.Pages>3 && (original==0 || original==initial.Pages-1))
                {
                    sequence.Add(original==0?(3,initial.Pages-1):(2,0));
                    sequence.Add((original==0?2:3,original));
                }
                foreach(var change in sequence)
                {
                    int expected=change.Page;
                    var data=new PairedLedger(Book,v.From,v.To,account,expected,SheetRows);
                    var button=buttons[change.Button];
                    if(!button.interactable) {Emit(at+" cannot turn");return;}
                    int gc=GC.CollectionCount(0);
                    var timer=System.Diagnostics.Stopwatch.StartNew();
                    button.onClick.Invoke();
                    double click=timer.Elapsed.TotalMilliseconds;
                    Canvas.ForceUpdateCanvases();
                    timer.Stop();
                    turns.Add(("sheetTurn",click,timer.Elapsed.TotalMilliseconds,GC.CollectionCount(0)-gc));
                    if(!ReferenceEquals(owner,ui) || v.Offset!=expected || buttons[0].interactable!=(expected>0) ||
                        buttons[1].interactable!=(expected<data.Pages-1)) {Emit(at+" sheet or buttons replaced");return;}
                    if(buttons.Length==4 && (buttons[2].interactable!=buttons[0].interactable ||
                        buttons[3].interactable!=buttons[1].interactable)) Emit(at+" jump availability");
                    if(!page.GetComponentsInChildren<TextMeshProUGUI>(false).Any(t=>t.text==T("pages",expected+1,data.Pages)))
                        Emit(at+" page number");
                    if(data.Pages>7 && !page.GetComponentsInChildren<TMP_InputField>(false).Any(i=>i.text==(expected+1).ToString()))
                        Emit(at+" jump input");
                    var cells=page.GetComponentsInChildren<Button>(false).Where(b=>b.name=="CSA.Record" &&
                        b.transform.Find("CSA.Divider")?.gameObject.activeSelf==true).ToArray();
                    if(cells.Length!=SheetRows) {Emit(at+" sheet height");return;}
                    for(int k=0;k<cells.Length;k++)
                    {
                        var row=cells[k];
                        var hint=row.GetComponent<PageHint>().tooltipText;
                        var values=row.GetComponentsInChildren<TextMeshProUGUI>(false);
                        if(k>=data.Rows.Count)
                        {
                            blankChecks++;
                            if(values.Length!=0 || !string.IsNullOrEmpty(hint) || row.interactable || row.targetGraphic.raycastTarget)
                                Emit(at+" stale posting");
                            continue;
                        }
                        var entry=data.Rows[k];
                        if(!row.interactable || !row.targetGraphic.raycastTarget || !hint.StartsWith(VoucherId(entry.Index)+" ",StringComparison.Ordinal) ||
                            !values.Any(cell=>cell.text.Contains(VoucherId(entry.Index))) ||
                            values.Count(cell=>cell.name=="CSA.TNumber" && cell.text==N(entry.Line.Amount))!=(account.HasValue?1:2))
                            Emit(at+" wrong posting "+entry.Index);
                    }
                }
                if(v.Offset!=original) Emit(at+" wrong sheet restored");
            }
            void CheckListTurns(RectTransform page,string at)
            {
                var buttons=page.GetComponentsInChildren<Button>(false).Where(b=>b.name=="CSA.Turn").ToArray();
                if(buttons.Length<2) return;
                bool stock=v.Page=="lots";
                bool basis=v.Page=="evidence",days=v.Evidence=="days";
                var closes=basis?Book.Journal.Select((e,i)=>(Entry:e,Index:i))
                    .Where(x=>x.Entry.Kind==Kind.Seal && x.Entry.Day>=v.From && x.Entry.Day<=v.To).ToArray():null;
                if(stock && v.Account!=0) return;
                var owner=ui;
                var old=page.GetComponentsInChildren<Button>(false).Where(b=>b.name=="CSA.Record").ToArray();
                int part=stock?2:1,original=v.Offset;
                if(old.Length!=Rows*part) {Emit(at+" wrong initial table length");return;}
                List<KeyValuePair<string,Lot>> inventory=null;
                JournalRows journal=null;
                if(stock)
                    inventory=LotIndex.Sort(test.Lots.Where(p=>p.Key.Contains(v.Filter)),v.LotSort,k=>ItemNames.At(test,k));
                else if(basis)
                {
                    if(days && !page.GetComponentsInChildren<TextMeshProUGUI>(false).Any(t=>
                        t.text==T("evidenceDays",closes.Length,v.To-Math.Max(v.From,Book.First)+1)))
                        Emit(at+" expected calendar days before opening");
                }
                else if(v.Page=="memoGroup") journal=new JournalRows(test.Journal,v.Selected,v.Until,group:false);
                else
                {
                    int first=test.FirstIndex(v.From),limit=test.FirstIndex(v.To+1);
                    var filter=Enumerable.Range(first,limit-first).Where(i=>Match(test.Journal[i],i)).ToList();
                    journal=new JournalRows(test.Journal,first,limit,filter,!v.Exact && !v.Individual);
                }
                int total=stock?inventory.Count:basis?closes.Length:journal.Rows;
                int pages=(total+Rows-1)/Rows;
                int direction=original==pages-1?-1:1;
                var sequence=new List<(int Button,int Page)>{(direction>0?1:0,original+direction),(direction>0?0:1,original)};
                if(pages>3 && buttons.Length!=4) {Emit(at+" missing jumps");return;}
                if(pages>3 && (original==0 || original==pages-1))
                {
                    sequence.Add(original==0?(3,pages-1):(2,0));
                    sequence.Add(original==0?(2,0):(3,original));
                }
                foreach(var turn in sequence)
                {
                    var button=buttons[turn.Button];
                    if(!button.interactable) {Emit(at+" blocked page");return;}
                    int gc=GC.CollectionCount(0);
                    var timer=System.Diagnostics.Stopwatch.StartNew();
                    button.onClick.Invoke();
                    double click=timer.Elapsed.TotalMilliseconds;
                    Canvas.ForceUpdateCanvases();
                    timer.Stop();
                    listTurns.Add((v.Page+"Turn",click,timer.Elapsed.TotalMilliseconds,GC.CollectionCount(0)-gc));
                    var active=page.GetComponentsInChildren<Button>(false).Where(b=>b.name=="CSA.Record").ToArray();
                    if(!ReferenceEquals(owner,ui) || v.Offset!=turn.Page || !active.SequenceEqual(old) ||
                        buttons[0].interactable!=(v.Offset>0) || buttons[1].interactable!=(v.Offset<pages-1))
                        { Emit(at+" controls replaced or stale"); return; }
                    if(!page.GetComponentsInChildren<TextMeshProUGUI>(false).Any(t=>t.text==T("pages",turn.Page+1,pages)))
                        Emit(at+" wrong page label");
                    for(int k=0;k<Rows*part;k++)
                    {
                        int pos=turn.Page*Rows+k/part;
                        var btn=old[k];
                        var values=btn.GetComponentsInChildren<TextMeshProUGUI>(false);
                        var tip=btn.GetComponent<PageHint>().tooltipText;
                        if(pos>=total)
                        {
                            emptyRows++;
                            if(values.Length!=0 || !string.IsNullOrEmpty(tip) || btn.interactable || btn.targetGraphic.raycastTarget ||
                                btn.GetComponentsInChildren<Button>(false).Length!=1)
                                Emit(at+" retained old data");
                            continue;
                        }
                        if(values.Length==0 || string.IsNullOrEmpty(tip) || !btn.interactable || !btn.targetGraphic.raycastTarget)
                            Emit(at+" missing row");
                        if(stock)
                        {
                            var p=inventory[pos];
                            if(!tip.Contains(p.Key) || k%2==1 && !values.Any(t=>t.text==N(p.Value.Net)))
                                Emit(at+" incorrect cost or lot");
                        }
                        else if(basis)
                        {
                            var item=closes[pos];
                            if(!tip.Contains(VoucherId(item.Index)) || values[0].text!=T("day",item.Entry.Day) ||
                                btn.GetComponentsInChildren<Button>(false).Length!=(days?1:2))
                                Emit(at+" stale daily close");
                            if(days)
                            {
                                var daily=new Report(Book,item.Entry.Day,item.Entry.Day);
                                if(values.Length!=5 || values[3].text!=Signed(daily.Cash-daily.Opening[A.Cash]) ||
                                    values[4].text!=N(daily.Cash)) Emit(at+" stale daily cash");
                            }
                            else
                            {
                                decimal Read(Totals t)=>v.Evidence=="assets"?t.Assets:v.Evidence=="owners"?t.Equity:t.Inventory;
                                decimal amount=Read(Book.LastClose(item.Entry.Day).End);
                                if(values.Length!=5 || values[3].text!=AnalysisFormat.Number(amount))
                                    Emit(at+" wrong daily closing amount");
                            }
                        }
                        else
                        {
                            var batch=journal.Newest(pos);
                            if(!tip.Contains(VoucherId(batch.First)) || !tip.Contains(VoucherId(batch.Last)))
                                Emit(at+" incorrect voucher");
                        }
                    }
                }
                if(v.Offset!=original) Emit(at+" original page lost");
                if(!basis) return;
                var entry=closes[original*Rows];
                for(int i=0;i<(days?1:2);i++)
                {
                    var row=scroll.content.GetComponentsInChildren<Button>(false).First(b=>b.name=="CSA.Record");
                    var target=i==0?row:row.GetComponentsInChildren<Button>(false).Single(b=>b.name=="CSA.Link");
                    int before=Back.Count;
                    target.onClick.Invoke();
                    if(Back.Count!=before+1) { Emit(at+" no daily link"); return; }
                    if(i==0 && !days?v.Page!="trial" || v.From!=entry.Entry.Day || v.To!=v.From || v.Span!=1:
                        v.Page!="voucher" || v.Selected!=entry.Index) Emit(at+" daily evidence link");
                    v=Back.Pop(); Render(); Canvas.ForceUpdateCanvases();
                }
            }
            void CheckChartPointer(RectTransform page,string at)
            {
                var picker=page.GetComponentInChildren<PlotPicker>(false);
                bool forecast=v.Chart==Charts.ProjectionChart;
                int to=Math.Min(Book.Day-1,v.To);
                if(to<Math.Max(Book.First,v.From)) return;
                var days=new ChartPage(Math.Max(Book.First,v.From),to,v.Weekly,v.ChartDay);
                bool graph=forecast?Book.LastClose(to)?.Seal.Valuation.HasValue==true:days.Columns.Length>1;
                if(graph!=(picker!=null)) {Emit(at+" wrong pick area");return;}
                if(!graph) return;
                if(fixture==monday && v.Chart==Charts.FreeHistory &&
                    !page.GetComponentsInChildren<TextMeshProUGUI>(false).Any(t=>t.text.StartsWith(T("chartShared"),StringComparison.Ordinal)))
                    Emit(at+" equal cash flows not identified");
                var row=picker.transform.parent;
                var chart=row.GetComponentInChildren<PlotLines>();
                var columns=row.GetComponentsInChildren<Button>(false).Where(b=>b.GetComponent<PageHint>()).ToArray();
                int targets=row.GetComponentsInChildren<Button>(false).Length;
                if(targets>5 || row.GetComponentsInChildren<PlotPicker>().Length!=1) Emit(at+" per-point targets remain "+targets);
                int initial=picker.Pinned;
                if(initial!=(forecast?v.ChartPick.Future:days.Selected) || initial!=picker.Reading) Emit(at+" wrong reading on open");
                if(!forecast && v.ChartDay==0 && fixture!=monday) return;
                var saved=v.ChartPick;
                var old=ui;
                int other=initial==0?1:0;
                picker.Preview(other);
                if(picker.Reading!=other || picker.Pinned!=initial) Emit(at+" preview committed a date");
                picker.OnPointerExit(null);
                if(picker.Reading!=initial) Emit(at+" preview did not revert");
                picker.Pin(other);
                picker.Preview(initial);
                picker.OnPointerExit(null);
                if(picker.Reading!=other || picker.Pinned!=other ||
                    (forecast?v.ChartPick.Future!=other:v.ChartDay!=days.Columns[other].To))
                    Emit(at+" did not pin chosen reading");
                int ink=chart.Count;
                for(int i=0;i<columns.Length;i++)
                {
                    var link=columns[i];
                    link.onClick.Invoke();
                    if(v.ChartPick.Solo!=i+1 || chart.Count>ink+50 ||
                        picker.Pinned!=other || !ReferenceEquals(old,ui)) Emit(at+" isolate lost reading or redrew window");
                    link.onClick.Invoke();
                    if(v.ChartPick.Solo!=0 || chart.Count!=ink) Emit(at+" missing ink after restore "+i);
                }
                picker.Pin(initial);
                v.ChartPick=saved;
            }

            void CheckChartLinks(string at)
            {
                int to=Math.Min(Book.Day-1,v.To);
                if(to<Math.Max(Book.First,v.From)) return;
                var host=ui.Handle.ContentRoot;
                Button Find(string key)=>host.GetComponentsInChildren<Button>(false).FirstOrDefault(
                    b=>b.GetComponentInChildren<TextMeshProUGUI>(false)?.text==T(key));
                bool forecast=v.Chart==Charts.ProjectionChart;
                var page=new ChartPage(Math.Max(Book.First,v.From),to,v.Weekly,v.ChartDay);
                var period=page.Columns[page.Selected];
                var selector=Find("chartUsePoint");
                if(!selector || r!=null) { Emit(at+" expected lazy chart and reading link");return; }
                if(v.ChartDay==0 && !forecast && fixture!=monday && v.From!=58 && v.Chart!=Charts.ValueHistory) return;
                var depth=Back.Count;
                var before=v.ChartPick;
                selector.onClick.Invoke();
                if(Back.Count!=depth+1) { Emit(at+" chart detail not opened");return; }
                string target=forecast || Back.Peek().Chart==Charts.ValueHistory?"valuation":
                    Book.HasCloseGap(period.From,period.To)?"review":"overview";
                if(v.Page!=target || v.To!=(forecast?to:period.To) ||
                    target!="valuation" && Math.Max(v.From,Book.First)!=period.From) Emit(at+" wrong pinned detail "+v.Page);
                v=Back.Pop(); Render(); Canvas.ForceUpdateCanvases();
                if(!v.ChartPick.Equals(before)) Emit(at+" changed pinned reading on return");
                var expand=Find("chartWhole");
                if(expand && v.ChartDay>0)
                {
                    int pinned=v.ChartDay;
                    expand.onClick.Invoke();
                    if(Back.Count!=depth+1) { Emit(at+" missing full history action");return; }
                    if(v.ChartDay!=pinned || v.From!=Book.First || v.To!=Book.Day-1) Emit(at+" whole history lost reading");
                    v=Back.Pop(); Render(); Canvas.ForceUpdateCanvases();
                }
            }

            void CheckChartOptions(RectTransform page,string at)
            {
                if(!page.GetComponentsInChildren<TMP_Dropdown>(false).Any()) return;
                if(v.Chart==9)
                {
                    if(!page.GetComponentsInChildren<TextMeshProUGUI>(false).Any(t=>t.text==T("chartForecastUnit")))
                        Emit(at+" missing forecast unit");
                    return;
                }
                var keys=new[]{"chartDaily","chartWeekly","chartSingle","chartCompare"};
                var options=new Button[keys.Length];
                for(int i=0;i<keys.Length;i++)
                {
                    string label=T(keys[i]);
                    var found=page.GetComponentsInChildren<Button>(false).Where(b=>
                        b.GetComponentInChildren<TextMeshProUGUI>()?.text==label).ToArray();
                    if(found.Length!=1) { Emit(at+" chart option missing "+keys[i]); return; }
                    options[i]=found[0];
                }
                void Check()
                {
                    for(int i=0;i<options.Length;i++)
                    {
                        bool selected=i==0?!v.Weekly:i==1?v.Weekly:i==2?!v.Compare:v.Compare;
                        var b=options[i];
                        var label=b.GetComponentInChildren<TextMeshProUGUI>();
                        if(!b.interactable || !b.gameObject.activeSelf || !label || !label.isActiveAndEnabled ||
                            b.name!=(selected?"CSA.Active":"CSA.Control") ||
                            label.color!=(Color)(selected?Paper.Cream:Paper.Ink) ||
                            selected && b.colors.normalColor!=(Color)Paper.Sea)
                            Emit(at+" unreadable or inactive "+keys[i]);
                    }
                }
                Check();
                var chart=new ChartPage(Math.Max(Book.First,v.From),Math.Min(Book.Day-1,v.To),v.Weekly,v.ChartDay);
                bool bars=chart.Columns.Length==1;
                var lines=page.GetComponentsInChildren<PlotLines>(false);
                if(lines.Length!=1 || page.GetComponentsInChildren<RectTransform>(false).Any(r=>r.name=="CSA.Rule")==bars)
                    Emit(at+" missing chart or wrong reading cursor");
                var ink=page.GetComponentsInChildren<TextMeshProUGUI>(false).Select(t=>t.text).ToArray();
                if(v.Weekly && v.From==2 && v.To==23 && !ink.Contains(T("chartShort",T("chartBothShort",6,2))))
                    Emit(at+" partial week notice missing");
                if(bars)
                {
                    if(ink.Contains(T("chartHint")) || !(ink.Contains(T("chartBars")) || ink.Contains(T("chartBarsPair")) ||
                        ink.Contains(T("chartDateHint")))) Emit(at+" incorrect single period key");
                    if(v.From==58 && !ink.Contains(T("chartMissing"))) Emit(at+" missing gap caption");
                    if(v.From==61 && v.Chart==7 && !ink.Any(t=>t.Contains(T("chartNoSales"))))
                        Emit(at+" missing margin reason");
                    if(v.From==22 && (!ink.Contains(T("chartPrior",Range(15,16))) || !ink.Contains(T("chartBarsPair"))))
                        Emit(at+" incorrect earlier pair");
                }
                if(v.ChartDay==0) return;
                var day=v.ChartDay;
                bool weeks=v.Weekly, comparison=v.Compare;
                foreach(int i in new[]{weeks?0:1,comparison?2:3,weeks?1:0,comparison?3:2})
                {
                    options[i].onClick.Invoke();
                    Canvas.ForceUpdateCanvases();
                    Check();
                }
                if(day!=v.ChartDay || weeks!=v.Weekly || comparison!=v.Compare)
                    Emit(at+" date lost across chart changes");
            }

            void CheckSettings(string at)
            {
                var labels=scroll.content.GetComponentsInChildren<TextMeshProUGUI>(false);
                var buttons=scroll.content.GetComponentsInChildren<Button>(false);
                foreach(var choice in new[]{"langZh","langEn","auto","desktop","calendar"}.Concat(HelpTopics))
                {
                    var button=buttons.FirstOrDefault(b=>b.GetComponentInChildren<TextMeshProUGUI>()?.text==T(choice));
                    bool selected=choice==HelpTopics[v.Sheet] || choice==(Language=="简体中文"?"langZh":"langEn") ||
                        choice==(Main.Desktop?"desktop":"calendar");
                    if(!button || !button.interactable || button.name!=(selected?"CSA.Active":"CSA.Control"))
                        Emit(at+" settings choice "+choice);
                }
                if((v.Sheet==1)!=(r!=null)) Emit(at+" unnecessary report");
                if(v.Sheet==3 && (!labels.Any(t=>t.text==Main.Rate+"%") ||
                    !labels.Any(t=>t.text==T("helpDefault",Main.DefaultRate)))) Emit(at+" rate controls missing");
                if(v.Sheet==2)
                {
                    var starts=new[]{"apOpening","apProduction","leasePolicy","apStamps","apImpair"};
                    void ReadCosts(int selected)
                    {
                        var copy=scroll.content.GetComponentsInChildren<TextMeshProUGUI>(false).Select(t=>t.text).ToArray();
                        if(v.Expanded!=selected || starts.Where((key,i)=>copy.Contains(T(key))!=(i==selected)).Any() ||
                            CostTopics.Any(k=>!copy.Contains(T(k+"Hint")))) Emit(at+" cost topic "+selected);
                    }
                    ReadCosts(v.Expanded);
                    if(v.Expanded<0)
                        foreach(int i in new[]{4,0,2,1,3,3})
                        {
                            int expected=v.Expanded==i?-1:i;
                            var link=scroll.content.GetComponentsInChildren<Button>(false).First(b=>
                                b.name=="CSA.Record" && b.GetComponentsInChildren<TextMeshProUGUI>(false)
                                    .Any(t=>t.text==T(CostTopics[i]+"Hint")));
                            link.onClick.Invoke();
                            Canvas.ForceUpdateCanvases();
                            ReadCosts(expected);
                        }
                    return;
                }
                if(v.Sheet!=0 || v.From!=1) return;
                var pagesToOpen=new[]{"journal","overview","lots","premises","tDaily","exportBook"};
                for(int i=0;i<pagesToOpen.Length;i++)
                {
                    var links=scroll.content.GetComponentsInChildren<Button>(false).Where(b=>b.name=="CSA.Record").ToArray();
                    if(links.Length!=pagesToOpen.Length) { Emit(at+" guide row count"); return; }
                    int depth=Back.Count;
                    links[i].onClick.Invoke();
                    if(Back.Count!=depth+1) { Emit(at+" guide navigation "+i);return; }
                    if(v.Page!=pagesToOpen[i] || (i==0 || i==4) && (v.From!=Book.Day || v.To!=Book.Day) ||
                        i==1 && (v.To!=Book.Day-1 || v.From!=Period.Start(Book.Day,7)) ||
                        i==3 && v.To!=Book.Day || i==5 && (v.From!=Book.First || v.To!=Book.Day))
                        Emit(at+" incorrect quick link "+i);
                    v=Back.Pop();
                    Render();
                    Canvas.ForceUpdateCanvases();
                }
            }

            void CheckQuote(string at)
            {
                int cut=Math.Min(v.To,Book.Day-1);
                var seal=Book.IsClosed(cut)?Book.LastClose(cut).Seal:null;
                var d=Dcf.AtClose(Book,seal);
                bool priced=d?.Equity.HasValue==true;
                var texts=scroll.content.GetComponentsInChildren<TextMeshProUGUI>(false).Select(t=>t.text).ToArray();
                if(priced && v.Sheet==1)
                {
                    var path=d.Cases[v.Selected].Forecast.Select(AnalysisFormat.Number);
                    if(!texts.Contains(T("quotePath",string.Join(" · ",path)))) Emit(at+" wrong scenario");
                    return;
                }
                if(!priced)
                {
                    string why=Dcf.Status(Book.First,cut,seal,d);
                    if(!texts.Contains(T(why))) Emit(at+" missing reason "+why);
                    if(why=="dcfHistory")
                    {
                        int first=Dcf.EarliestClose(Book.First);
                        if(!texts.Contains(T("quoteFirst",Book.First,first,first-Math.Max(cut,Book.First-1)))) Emit(at+" readiness");
                    }
                    if(why=="dcfMissingClose" || d?.BlockFrom>0)
                    {
                        int start=d?.BlockFrom>0?d.BlockFrom:cut;
                        int end=d?.BlockTo>0?d.BlockTo:cut;
                        Tap(Find(T("quoteInspect",Range(start,end))),()=>v.Page=="review" && v.From==start && v.To==end);
                    }
                }
                Button Find(string key)=>scroll.content.GetComponentsInChildren<Button>(false)
                    .FirstOrDefault(b=>b.GetComponentInChildren<TextMeshProUGUI>(false)?.text==key);
                Button[] RowsHere()=>scroll.content.GetComponentsInChildren<Button>(false).Where(b=>b.name=="CSA.Record").ToArray();
                void Tap(Button action,Func<bool> success)
                {
                    if(action==null) { Emit(at+" missing button "+cut);return; }
                    int depth=Back.Count;
                    action.onClick.Invoke();
                    if(depth+1!=Back.Count) {Emit(at+" inactive quote link");return;}
                    if(!success()) Emit(at+" incorrect quote destination "+v.Page+"/"+v.From+"-"+v.To);
                    v=Back.Pop(); Render(); Canvas.ForceUpdateCanvases();
                }
                var sample=d?.ActualWeeks(Book).ToArray()??Array.Empty<Report>();
                int offset=priced?3:0;
                var rows=RowsHere();
                if(rows.Length!=offset+sample.Length) { Emit(at+" unexpected sample size "+cut);return; }
                for(int i=0;i<sample.Length;i++)
                {
                    var p=sample[i];
                    var cells=rows[offset+i].GetComponentsInChildren<TextMeshProUGUI>(false);
                    if(cells.Length!=5 || cells[0].text!=Range(p.From,p.To)+"   ›" ||
                        cells[1].text!=(p.Complete?AnalysisFormat.Reading(p.Revenue):"—") ||
                        cells[2].text!=(p.Complete?AnalysisFormat.Reading(p.Free):"—")) Emit(at+" stale observation "+p.From);
                }
                if(priced)
                {
                    for(int i=0;i<3;i++)
                        if(rows[i].GetComponentsInChildren<TextMeshProUGUI>(false).Last().text!=AnalysisFormat.Reading(d.Cases[i].Equity))
                            Emit(at+" wrong saved value "+cut);
                }
                if(cut==56 && priced)
                {
                    for(int i=0;i<3;i++)
                        Tap(RowsHere()[i],()=>v.Page=="valuation" && v.Sheet==1 && v.Selected==i && v.To==cut);
                    Tap(Find(T("quoteForecast")),()=>v.Page=="charts" && v.Chart==Charts.ProjectionChart && v.To==cut);
                    Tap(Find(T("chartHistory")),()=>v.Page=="charts" && v.From==29 && v.To==cut && v.Chart==Charts.ValueHistory);
                }
                if(d?.Weeks>0 && (cut==56 || cut==21))
                {
                    var w=sample[0];
                    Button First()=>RowsHere()[offset];
                    Button Cell(int part)=>First().GetComponentsInChildren<Button>(false)
                        .Where(b=>b.name=="CSA.Link").OrderBy(b=>b.transform.position.x).ElementAt(part);
                    bool Week()=>v.From==w.From && v.To==w.To && v.Span==7;
                    Tap(First(),()=>Week() && v.Page=="overview");
                    Tap(Cell(0),()=>Week() && v.Page=="journal" && v.Metric=="aSales" && v.SealedOnly);
                    Tap(Cell(1),()=>Week() && v.Page=="statements" && v.Sheet==3);
                    Tap(Cell(2),()=>Week() && v.Page=="review");
                    if(!priced) Tap(Find(T("quoteWeeks")),()=>v.From==d.From && v.To==d.To && v.Weekly && v.Chart==Charts.FreeHistory);
                }
            }

            void CheckSlip(string at)
            {
                int day=Book.Journal[v.Selected].Day;
                var p=new Report(Book,day,day);
                Button[] RowsOfSlip()=>scroll.content.GetComponentsInChildren<Button>(false).Where(b=>b.name=="CSA.Record").ToArray();
                var rows=RowsOfSlip();
                var amounts=new[]{p.Moves.Received,p.Moves.Paid,p.Cash,p.Profit,p.Cash,p.Inventory,-p.End[A.RentDue]};
                if(rows.Length!=7+(p.Opening[A.Debt]!=0 || p.Debt!=0?1:0))
                { Emit(at+" wrong closing slip size "+day);return; }
                for(int i=0;i<amounts.Length;i++)
                {
                    var cells=rows[i].GetComponentsInChildren<TextMeshProUGUI>(false);
                    if(cells.Last().text!=N(amounts[i])) Emit(at+" closing amount "+day+"/"+i);
                }
                string prefix=T("kTransfer")+"  ";
                bool closing=scroll.content.GetComponentsInChildren<TextMeshProUGUI>(false).Any(t=>t.text.StartsWith(prefix,StringComparison.Ordinal));
                if(closing!=(day%Period.Month==0)) Emit(at+" missing or extra monthly transfer "+day);
                if(day!=28) return;
                for(int i=0;i<8;i++)
                {
                    var target=i<7?RowsOfSlip()[i]:scroll.content.GetComponentsInChildren<Button>(false)
                        .First(b=>b.GetComponentInChildren<TextMeshProUGUI>(false)?.text.StartsWith(prefix,StringComparison.Ordinal)==true);
                    int previous=v.Selected, depth=Back.Count;
                    target.onClick.Invoke();
                    if(Back.Count!=depth+1) { Emit(at+" inactive seal link "+i);return; }
                    if(i==7?v.Page!="voucher" || v.Selected!=previous-1:
                        v.From!=day || v.To!=day || v.Span!=1 || v.Page!=new[]{"journal","journal","tDaily","overview","tDaily","trial","tDaily"}[i] ||
                        i<2 && (!v.SealedOnly || v.Activity!=(i==0?ActivityFilter.Received:ActivityFilter.Paid)) ||
                        v.Page=="tDaily" && (!v.SingleAccount || Accounts[v.Account]!=(i==6?A.RentDue:A.Cash)))
                        Emit(at+" wrong seal link "+i);
                    v=Back.Pop(); Render(); Canvas.ForceUpdateCanvases();
                }
            }

            void CheckArchive(string at)
            {
                var periods=new PeriodIndex(Book.First,Book.Day-1,v.HistoryUnit);
                if(periods.Count==0) return;
                int start=v.Offset;
                Button[] Records()=>scroll.content.GetComponentsInChildren<Button>(false).Where(b=>b.name=="CSA.Record").ToArray();
                Button[] Targets(Button row)=>row.GetComponentsInChildren<Button>(false).Where(b=>b.name=="CSA.Link")
                    .OrderBy(b=>((RectTransform)b.transform).anchoredPosition.x).ToArray();
                void Inspect(int expected)
                {
                    var rows=Records();
                    var leaf=periods.Page(expected);
                    if(v.Offset!=expected || rows.Length!=leaf.Length) {Emit(at+" wrong report page");return;}
                    var header=scroll.content.GetComponentsInChildren<TextMeshProUGUI>(false).Where(t=>t.name=="CSA.Band").ToArray();
                    if(header.Length!=6) {Emit(at+" archive heading");return;}
                    float Edge(TextMeshProUGUI l)=>l.rectTransform.TransformPoint(
                        new Vector3(l.rectTransform.rect.xMax-l.margin.z,0,0)).x;
                    for(int i=0;i<rows.Length;i++)
                    {
                        var p=periods[leaf.Start+i];
                        var facts=new Report(Book,p.From,p.To);
                        var t=rows[i].GetComponentsInChildren<TextMeshProUGUI>(false);
                        var links=Targets(rows[i]);
                        if(t.Length!=8 || links.Length!=(facts.Days>0?5:0) || t[1].text!=Range(facts.RecordedFrom,p.To) ||
                            t[2].text!=ArchiveResult(facts) || t[3].text!=(facts.Days==0?"—":N(facts.Revenue)) ||
                            t[4].text!=(facts.Days==0?"—":N(facts.Gross)) || t[5].text!=(facts.Days==0?"—":Signed(facts.Operating)))
                        {Emit(at+" stale archive amounts "+i);continue;}
                        for(int j=0;j<links.Length;j++)
                        {
                            var link=links[j];
                            if(!link.interactable || !link.targetGraphic.raycastTarget ||
                                Math.Abs(link.transform.position.x-t[j+2].transform.position.x)>1 ||
                                Math.Abs(Edge(header[j+1])-Edge(t[j+2]))>1)
                                Emit(at+" archive alignment "+i+"/"+j);
                        }
                    }
                }
                Inspect(start);
                if(periods.Pages<=1) return;
                void Turn(int expected)
                {
                    var owner=ui;
                    var controls=scroll.content.GetComponentsInChildren<Button>(false).Where(b=>b.name=="CSA.Turn").ToArray();
                    int index=expected>v.Offset?1:0;
                    if(controls.Length<2 || !controls[index].interactable) { Emit(at+" no report turn");return; }
                    int gc=GC.CollectionCount(0);
                    var timer=System.Diagnostics.Stopwatch.StartNew();
                    controls[index].onClick.Invoke();
                    double click=timer.Elapsed.TotalMilliseconds;
                    Canvas.ForceUpdateCanvases();
                    timer.Stop();
                    listTurns.Add(("historyTurn",click,timer.Elapsed.TotalMilliseconds,GC.CollectionCount(0)-gc));
                    if(!ReferenceEquals(owner,ui)) Emit(at+" history frame replaced");
                    Inspect(expected);
                }
                int target=start==0?1:start-1;
                Turn(target);
                if(v.HistoryUnit==0 && start==0 && fixture==test)
                {
                    var p=periods[periods.Page(target).Start];
                    for(int i=-1;i<5;i++)
                    {
                        var row=Records()[0];
                        var tap=i<0?row:Targets(row)[i];
                        var depth=Back.Count;
                        tap.onClick.Invoke();
                        if(Back.Count!=depth+1) {Emit(at+" report link inactive");return;}
                        string page=i<0?"overview":i==4?"statements":"journal";
                        if(v.Page!=page || v.From!=p.From || v.To!=p.To || v.Span!=p.Span ||
                            page=="journal" && (!v.SealedOnly || (i<3?
                            v.Metric!=new[]{"net","aSales","gross"}[i] || v.Activity!=ActivityFilter.Activity:v.CashFlow!=Flow.Operating)))
                            Emit(at+" wrong archive link "+i);
                        v=Back.Pop(); Render(); Canvas.ForceUpdateCanvases();
                        Inspect(target);
                    }
                }
                Turn(start);
            }

            void CheckReportRows(RectTransform page,string at)
            {
                bool trial=v.Page=="trial";
                int sheet=r.Days==0?1:v.Sheet;
                var definitions=StatementLayout.Sheets[sheet].Where(line=>line.Show(r,prior,legacy,v.AllLines)).ToArray();
                var keys=v.Focus??Accounts;
                var root=(RectTransform)ui.Handle.root.transform;
                float Right(TextMeshProUGUI text)
                {
                    var box=text.rectTransform;
                    return root.InverseTransformPoint(box.TransformPoint(new Vector3(box.rect.xMax-text.margin.z,0,0))).x;
                }
                var header=trial?new[]{"begin","debit","credit","end","prior"}:
                    prior==null?new[]{"current"}:new[]{"current","prior","diff"};
                var text=page.GetComponentsInChildren<TextMeshProUGUI>(false);
                var edges=header.Select(key=>Right(text.First(t=>t.text==T(key) && t.name!="CSA.Cell"))).ToArray();
                var rows=page.GetComponentsInChildren<Button>(false).Where(b=>b.name=="CSA.Record").ToArray();
                if(rows.Length!=(trial?keys.Length:definitions.Length)) {Emit(at+" row count "+rows.Length);return;}
                for(int i=0;i<rows.Length;i++)
                {
                    var cells=rows[i].GetComponentsInChildren<TextMeshProUGUI>(false);
                    var hit=rows[i].GetComponentsInChildren<Button>(false).Where(b=>b.name=="CSA.Prior").ToArray();
                    if(cells.Length!=edges.Length+1 || hit.Length!=(!trial && prior!=null?1:0))
                    {Emit(at+" report columns "+i);continue;}
                    for(int j=0;j<edges.Length;j++)
                    {
                        float delta=Right(cells[j+1])-edges[j];
                        if(Math.Abs(delta)>1) Emit(at+" "+header[j]+" offset "+(int)delta);
                    }
                    if(trial)
                    {
                        if(cells[4].text!=N(r.End[keys[i]])) Emit(at+" wrong closing account");
                        continue;
                    }
                    var line=definitions[i];
                    if(cells[1].text!=N(line.Read(r)) || prior!=null && cells[2].text!=N(line.Read(prior)))
                        Emit(at+" wrong amount "+line.Key);
                    if(prior==null) continue;
                    if(!hit[0].targetGraphic.raycastTarget || !hit[0].interactable ||
                        Vector3.Distance(hit[0].transform.position,cells[2].transform.position)>1)
                        Emit(at+" prior hit area "+i);
                    var kind=Navigation.Compare(r,prior);
                    string expected=kind==Comparison.Ready || kind==Comparison.Unverified?
                        Signed(line.Read(r)-line.Read(prior)):"—";
                    if(cells[3].text!=expected) Emit(at+" incorrect change "+line.Key);
                }
                if(v.From!=29 || v.To!=56 || v.AllLines || trial && v.Focus!=null) return;
                int index=trial?0:Array.FindIndex(definitions,x=>x.Key==new[]{"aCost","aGoods","opOut","working"}[sheet]);
                if(index<0) { Emit(at+" missing test account "+sheet);return; }
                for(int side=0;side<(trial?1:2);side++)
                {
                    var row=scroll.content.GetComponentsInChildren<Button>(false).Where(b=>b.name=="CSA.Record").ElementAt(index);
                    var target=side==0?row:row.GetComponentsInChildren<Button>(false).Single(b=>b.name=="CSA.Prior");
                    var expected=side==0?r:prior;
                    int depth=Back.Count;
                    target.onClick.Invoke();
                    if(Back.Count!=depth+1) {Emit(at+" no detail "+side);return;}
                    string dest=trial?"account":new[]{"journal","account","journal","trial"}[sheet];
                    if(v.Page!=dest || v.From!=expected.From || v.To!=expected.To || v.Span!=28 ||
                        !trial && sheet==0 && (v.Activity!=ActivityFilter.Activity || v.Focus.Single()!=A.Cost) ||
                        !trial && sheet==2 && (v.Activity!=ActivityFilter.Paid || v.CashFlow!=Flow.Operating))
                        Emit(at+" wrong detail "+sheet+"/"+side);
                    v=Back.Pop();
                    Render();
                    Canvas.ForceUpdateCanvases();
                }
                if(trial || sheet!=1) return;
                var current=r; var former=prior;
                var owner=ui;
                var tabNames=new[]{"shortProfit","shortPosition","shortFlow","shortBridge"};
                var buttons=tabNames.Select(key=>scroll.content.GetComponentsInChildren<Button>(false)
                    .First(b=>b.GetComponentsInChildren<TextMeshProUGUI>(false).Any(t=>t.text==T(key)))).ToArray();
                void Switch(int next)
                {
                    int gc=GC.CollectionCount(0);
                    var timer=System.Diagnostics.Stopwatch.StartNew();
                    buttons[next].onClick.Invoke();
                    double click=timer.Elapsed.TotalMilliseconds;
                    Canvas.ForceUpdateCanvases();
                    timer.Stop();
                    reportTurns.Add(("reportTurn",click,timer.Elapsed.TotalMilliseconds,GC.CollectionCount(0)-gc));
                    if(v.Sheet!=next || !ReferenceEquals(owner,ui) || current!=r || former!=prior ||
                        buttons.Where((b,i)=>(b.name=="CSA.Active")!=(next==i)).Any() ||
                        !scroll.content.GetComponentsInChildren<TextMeshProUGUI>(false).Any(t=>t.text==StatementCaption(next)+"   ›"))
                        Emit(at+" wrong sheet after switch "+next);
                    var active=scroll.content.GetComponentsInChildren<Button>(false).Where(b=>b.name=="CSA.Record").ToArray();
                    var wanted=StatementLayout.Sheets[next].Where(line=>line.Show(r,prior,legacy,v.AllLines)).ToArray();
                    if(active.Length!=wanted.Length || active.Length!=usedRows) {Emit(at+" stale rows after switch");return;}
                    for(int i=0;i<active.Length;i++)
                    {
                        var cells=active[i].GetComponentsInChildren<TextMeshProUGUI>(false);
                        if(cells.Length!=4 || cells[0].text!=T(wanted[i].Key)+"   ›" ||
                            cells[1].text!=N(wanted[i].Read(current)) || cells[2].text!=N(wanted[i].Read(former)))
                            Emit(at+" incorrect switched balances "+next);
                    }
                }
                foreach(var next in new[]{3,0,2,3,1,2,0,1}) Switch(next);
                foreach(bool expanded in new[]{true,false})
                {
                    var toggle=scroll.content.GetComponentsInChildren<Button>(false).First(b=>
                        b.GetComponentsInChildren<TextMeshProUGUI>(false).Any(t=>t.text==T(expanded?"statementExpand":"statementCompact")));
                    toggle.onClick.Invoke();
                    Canvas.ForceUpdateCanvases();
                    if(v.AllLines!=expanded || !ReferenceEquals(current,r) || !ReferenceEquals(former,prior) ||
                        (usedRows>rows.Length)!=expanded || !ReferenceEquals(owner,ui))
                        Emit(at+" unnecessary rebuild or incorrect fold");
                    if(expanded) foreach(var next in new[]{2,0,3,1}) Switch(next);
                }
            }

            void CheckRatios(RectTransform page,string at)
            {
                if(r==null || r.Days==0) return;
                var rows=page.GetComponentsInChildren<Button>(false).Where(b=>b.name=="CSA.Record").ToArray();
                var ratios=r.Ratios().ToArray();
                if(rows.Length!=ratios.Length) { Emit(at+" ratio count");return; }
                void Check(int which)
                {
                    var labels=page.GetComponentsInChildren<TextMeshProUGUI>(false).ToArray();
                    for(int i=0;i<rows.Length;i++)
                    {
                        var cells=rows[i].GetComponentsInChildren<TextMeshProUGUI>(false);
                        var metric=ratios[i];
                        if(cells.Length<2 || cells[0].text!=(i==which?"−  ":"+  ")+T("apName"+metric.Key) ||
                            cells[1].text!=RatioValue(metric)) Emit(at+" incorrect row "+metric.Key);
                    }
                    if(v.Expanded!=which) Emit(at+" lost selection");
                    if(which<0) return;
                    var selected=ratios[which];
                    if(!labels.Any(t=>t.text==RatioMeaning(r,selected))) Emit(at+" missing meaning "+selected.Key);
                    foreach(bool top in new[]{true,false})
                    {
                        string title=RatioBasis(selected.Key,top).Label+"   ";
                        var input=labels.FirstOrDefault(t=>t.text.StartsWith(title,StringComparison.Ordinal) && t.text.EndsWith("›",StringComparison.Ordinal));
                        if(!input || !input.GetComponentInParent<Button>()) { Emit(at+" missing source "+title);continue; }
                        var box=input.rectTransform;
                        var edge=scroll.viewport.InverseTransformPoint(box.TransformPoint(new Vector3(0,box.rect.yMin,0)));
                        if(edge.y<scroll.viewport.rect.yMin-2) Emit(at+" clipped source "+selected.Key);
                    }
                }
                Check(v.Expanded);
                if(v.Expanded>=0) return;
                foreach(var i in new[]{0,9,11,4,4,11,11})
                {
                    int target=v.Expanded==i?-1:i;
                    rows[i].onClick.Invoke();
                    Canvas.ForceUpdateCanvases();
                    Check(target);
                }
            }

            void Advance()
            {
                try
                {
                    if(!ReferenceEquals(source,Main.Current) || !ui.Handle.root || count>=pages.Count) {Restore();return;}
                    var shell=ui.Handle;
                    var section=indexLeaf;
                    v=pages[count].Item2;
                    var next=special.TryGetValue(v,out var example)?example:test;
                    bool sameIndex=fixture==next && Language==pages[count].Item1;
                    fixture=next;
                    Language=pages[count].Item1;
                    int gc=GC.CollectionCount(0);
                    var timer=System.Diagnostics.Stopwatch.StartNew();
                    Render();
                    double callback=timer.Elapsed.TotalMilliseconds;
                    Canvas.ForceUpdateCanvases();
                    timer.Stop();
                    renderedPages.Add((v.Page,callback,timer.Elapsed.TotalMilliseconds,GC.CollectionCount(0)-gc));
                    var page=ui.Handle.ContentRoot;
                    var at=(Language=="English"?"en":"zh")+"/"+v.Page;
                    if(shell!=ui.Handle || sameIndex && indexLeaf!=section) Emit(at+" replaced window or index");
                    for(int i=0;i<sections.Length;i++)
                    {
                        var tab=sections[i];
                        bool selected=tab.name=="CSA.Chosen";
                        var ink=tab.GetComponentInChildren<TextMeshProUGUI>(true);
                        if(!ink || ink.color!=(Color)(selected?Paper.Cream:Paper.Ink) ||
                            selected && tab.colors.normalColor!=(Color)(i<4?Paper.Rust:Paper.Sea) ||
                            tab.gameObject.activeSelf!=(v.Advanced || i<AdvancedStart || i>=SettingsIndex))
                            Emit(at+" stale index "+Menu[i]);
                    }
                    var covers=indexLeaf.GetComponentsInChildren<Image>(false).Where(i=>i.name=="CSA.Cover").ToArray();
                    if(covers.Length!=2 || covers.Any(i=>!i.sprite || i.raycastTarget || i.rectTransform.rect.width<28) ||
                        covers[0].sprite==covers[1].sprite) Emit(at+" missing or interactive book emblem");
                    foreach(var inline in page.GetComponentsInChildren<Button>(false).Where(b=>b.name=="CSA.Inline"))
                        if(inline.image.sprite || inline.colors.normalColor.a>.25f) Emit(at+" unstyled inline link");
                    foreach(var button in page.GetComponentsInChildren<Button>(true))
                        if(button.name.StartsWith("CSA.",StringComparison.Ordinal) && button.colors.fadeDuration!=0)
                            Emit(at+" fading "+button.name);
                    var active=page.GetComponentsInChildren<Button>(false).Where(button=>button.name=="CSA.Record").ToArray();
                    if(active.Length!=usedRows || active.Length>MaxRecords || records.Count>MaxRecords) Emit(at+" record count");
                    foreach(var record in active)
                    {
                        if(!record.interactable && (v.Page=="tDaily" || v.Page=="journal" || v.Page=="lots" || v.Page=="memoGroup" || v.Page=="evidence") && !record.targetGraphic.raycastTarget &&
                            record.GetComponentsInChildren<TextMeshProUGUI>(false).Length==0) continue;
                        if(!record.targetGraphic.raycastTarget || record.GetComponentsInChildren<TextMeshProUGUI>(false).Any(cell=>cell.raycastTarget))
                            Emit(at+" fragmented hit area");
                        var tip=record.GetComponent<PageHint>();
                        if(!tip || string.IsNullOrEmpty(tip.tooltipText)) Emit(at+" missing row tooltip");
                    }
                    if(v.Adjustment && (v.Page=="premises" || v.Page=="tDaily"))
                    {
                        var text=page.GetComponentsInChildren<TextMeshProUGUI>(false).Select(t=>t.text).ToArray();
                        if(text.Count(t=>t==T("planZero"))!=1 || text.Any(t=>t.Contains("× 0")))
                            Emit(at+" repeated or missing zero quote");
                    }
                    if(v.Page=="premises" || v.Page=="tDaily")
                    {
                        var track=page.GetComponentsInChildren<Image>(false).SingleOrDefault(i=>i.name=="CSA.RentCash");
                        if(v.To==Book.Day)
                        {
                            var night=TodayBudget(out var plan);
                            var printed=page.GetComponentsInChildren<TextMeshProUGUI>(false).Select(label=>label.text).ToArray();
                            if(plan!=null && v.Page=="premises")
                            {
                                if(!track || track.raycastTarget || track.rectTransform.parent.GetComponent<Image>().raycastTarget ||
                                    Math.Abs(track.rectTransform.rect.width-890f*(float)plan.Covered)>1) Emit(at+" wrong rent coverage");
                                if(printed.Contains(T("planGrace"))!=GraceOption(plan)) Emit(at+" grace hint");
                                if(!printed.Contains(RentSummary(plan))) Emit(at+" missing cash-only summary");
                            }
                            else if(track) Emit(at+" misplaced rent coverage");
                            if(night!=null && night.Rate.HasValue && !printed.Contains(TonightText(night,plan)))
                                Emit(at+" missing service budget");
                            string scenario=night==null?"":FutureNights(night,plan);
                            if(scenario!="" && printed.Contains(scenario)!=(v.Page=="premises"))
                                Emit(at+" wrong projection location");
                            if(night!=null && night.Settled &&
                                (!printed.Contains(VoucherId(night.Settlement)+"  ›") || plan!=null))
                                Emit(at+" missing settlement");
                        }
                        else if(track) Emit(at+" live quote in historical period");
                    }
                    if(fixture==counts || fixture==firstSession && v.Page=="exportBook")
                    {
                        var copy=page.GetComponentsInChildren<TextMeshProUGUI>(false).Select(label=>label.text).ToArray();
                        string expected=v.Page=="exportBook"?T("exportNoPdf"):v.Page=="journal"?T("txnCountGroup"):
                            v.Page=="review"?T("reviewDetail",N(24),N(0)):v.Page=="statements"?T("statementCounts",N(24),N(0)):
                            v.Page=="voucher"?T("countLink",VoucherId(1)):T("countHint");
                        if(!copy.Any(t=>t.Contains(expected))) Emit(at+" missing "+expected);
                    }
                    else if(fixture==monday && v.To<fixture.Day)
                    {
                        var copy=page.GetComponentsInChildren<TextMeshProUGUI>(false).Select(label=>label.text).ToArray();
                        if(copy.Any(t=>t.Contains(T("coverageGap")) || t.Contains(T("partialWarning")) || t.Contains(T("chartMissing"))))
                            Emit(at+" first partial period reported as a gap");
                        if(v.Page=="history" && !copy.Contains(Range(2,28))) Emit(at+" archive missed observed dates");
                        if(v.Page=="review" && !copy.Contains(T("reviewClear"))) Emit(at+" failed observed balance");
                        if(v.Page=="ratios" && !copy.Any(t=>t.Contains(T("apNamenetMargin")))) Emit(at+" partial ratio missing");
                        if(v.Page=="charts" && v.Chart!=Charts.FreeHistory && !copy.Contains(v.From==1?T("chartShort",T("chartFirstShort",6)):
                            T("chartPriorShort",2))) Emit(at+" short first chart week not marked");
                        if(v.Page=="statements" && v.From==8 && !copy.Contains(T("compareOpening")))
                            Emit(at+" compared partial opening week");
                    }
                    else if(fixture!=test && fixture!=factory && fixture!=grace && fixture!=settled && fixture!=loss && fixture!=crate && v.Page!="premises" && v.Page!="valuation")
                    {
                        var copy=page.GetComponentsInChildren<TextMeshProUGUI>(false).Select(label=>label.text).ToArray();
                        if(v.Page=="ratios")
                        {
                            if(!copy.Contains(T("apWhynoDays")) || copy.Any(c=>c==T("apUnitpct","0")))
                                Emit(at+" missing period treated as zero");
                        }
                        else if(v.Span==1)
                        {
                            if(!copy.Contains(T("openingYesterday",fixture.Day-1))) Emit(at+" missing yesterday strip");
                            if(fixture==outing)
                            {
                                if(v.ShowBalances)
                                {
                                    if(!copy.Contains(T("quietHide")) || !copy.Contains(T("tMemoCount",11)) ||
                                        !copy.Contains(T("allOpening"))) Emit(at+" missing full balance");
                                }
                                else if(!copy.Contains(T("quietRecorded",11)) || !copy.Contains(T("quietRun",6)) ||
                                    !copy.Contains(T("quietRun",5)) || copy.Contains(T("allOpening")) ||
                                    copy.Contains(T("quietStart"))) Emit(at+" incomplete outing");
                            }
                            else if(v.Page=="tDaily" && (!copy.Contains(T("quietStart")) ||
                                copy.Contains(T("allOpening")))) Emit(at+" missing morning guide");
                        }
                        else if(v.Page!="preview" || v.To!=fixture.Day || !copy.Contains(T("openingToday",fixture.Day)) ||
                            !copy.Contains(T(fixture==firstSession?"openingGuide":v.Span==7?"openingWeek":"openingMonth")) ||
                            copy.Contains(T("emptyWeek")) || copy.Contains(T("emptyMonth"))) Emit(at+" incorrect opening summary");
                        if(fixture==monday && v.Span>1)
                        {
                            var period=Navigation.PreviousPeriod(fixture,v.Span);
                            if(!copy.Contains(Range(period.RecordedFrom,period.To)) || !copy.Contains(Signed(period.Profit)) ||
                                !copy.Contains(Signed(period.Activity[A.Cash]))) Emit(at+" incorrect prior period");
                        }
                    }
                    if(fixture!=counts && (v.Page=="memoGroup" || v.Page=="voucher" && (v.Selected==tap || v.Selected==pour)))
                    {
                        var copy=page.GetComponentsInChildren<TextMeshProUGUI>(false).Select(label=>label.text).ToArray();
                        bool grouped=v.Page=="memoGroup";
                        if(!copy.Contains(T(grouped?"memoGroupHint":"memoHint")) ||
                            copy.Contains(T(grouped?"memoHint":"memoGroupHint"))) Emit(at+" wrong memo explanation");
                    }
                    if(v.Page=="journal" && v.Selected>=0)
                    {
                        // Exercise every localised summary in the real cell,
                        // with the same available width, wrapping and typeface.
                        int i=v.Selected;
                        foreach(var txt in page.GetComponentsInChildren<TextMeshProUGUI>(false))
                        {
                            if(i>=summaryKeys.Length || i>=v.Selected+Rows) break;
                            if(txt.name!="CSA.Summary") continue;
                            txt.text=T(summaryKeys[i++]);
                            Paper.Typeface(txt);
                            summaries++;
                        }
                    }
                    var block=page.GetComponent<CanvasGroup>()??page.gameObject.AddComponent<CanvasGroup>();
                    block.interactable=false;
                    ModHelper.Delay(Id,.09f,()=>{
                        try
                        {
                            if(!page || !ReferenceEquals(source,Main.Current)) {Restore();return;}
                            if(scroll && scroll.content.rect.height>scroll.viewport.rect.height+3 && scroll.verticalNormalizedPosition<.99f)
                                Emit(at+" top="+scroll.verticalNormalizedPosition);
                            var root=(RectTransform)ui.Handle.root.transform;
                            if(v.Page=="tDaily" || v.Page=="account")
                            {
                                // Compare text edges in reader units after the layout pass.
                                float Right(TextMeshProUGUI t)
                                {
                                    var box=t.rectTransform;
                                    return root.InverseTransformPoint(box.TransformPoint(
                                        new Vector3(box.rect.xMax-t.margin.z,0,0))).x;
                                }
                                var captions=page.GetComponentsInChildren<TextMeshProUGUI>(false)
                                    .Where(t=>t.name=="CSA.Band" && t.text==T("amount")).Select(Right).ToArray();
                                var numbers=page.GetComponentsInChildren<TextMeshProUGUI>(false)
                                    .Where(t=>t.name=="CSA.TNumber").ToList();
                                numbers.AddRange(page.GetComponentsInChildren<TextMeshProUGUI>(false)
                                        .Where(t=>t.name=="CSA.Figure" && Math.Abs(t.rectTransform.rect.width-TNumber)<1));
                                foreach(var number in numbers)
                                    if(!captions.Any(x=>Math.Abs(Right(number)-x)<1))
                                        Emit(at+" amount misaligned x="+Right(number));
                            }
                            if(root.parent is RectTransform parent && (root.rect.width*root.localScale.x>parent.rect.width+1 ||
                                root.rect.height*root.localScale.y>parent.rect.height+1)) Emit(at+" window outside parent");
                            foreach(var txt in page.GetComponentsInChildren<TextMeshProUGUI>(false))
                            {
                                if(!txt.isActiveAndEnabled || string.IsNullOrWhiteSpace(txt.text)) continue;
                                labels++;
                                var rect=txt.rectTransform;
                                var rendered=txt.GetRenderedValues(true);
                                string key=txt.text.Substring(0,Math.Min(34,txt.text.Length));
                                if(rendered.x>rect.rect.width+3 || rendered.y>rect.rect.height+4 || txt.isTextTruncated || txt.isTextOverflowing)
                                    Emit(at+" text="+key+" box="+rect.rect.size+" rendered="+rendered+" truncate="+txt.isTextTruncated);
                                Vector3[] corners=new Vector3[4];rect.GetWorldCorners(corners);
                                var left=root.InverseTransformPoint(corners[0]);
                                var right=root.InverseTransformPoint(corners[2]);
                                if(left.x<root.rect.xMin+12 || right.x>root.rect.xMax-15)
                                    Emit(at+" out="+key+" x="+(int)left.x+".."+(int)right.x);
                            }
                            CheckMenu(at);
                            if(v.Page=="statements" || v.Page=="trial") CheckReportRows(scroll.content,at);
                            if(v.Page=="history") CheckArchive(at);
                            if(v.Page=="valuation") CheckQuote(at);
                            if(v.Page=="voucher" && v.Selected>=0 && Book.Journal[v.Selected].Kind==Kind.Seal) CheckSlip(at);
                            if(v.Page=="notes") CheckSettings(at);
                            if(v.Page=="ratios") CheckRatios(scroll.content,at);
                            if(v.Page=="charts")
                            {
                                CheckChartPointer(scroll.content,at);
                                CheckChartOptions(scroll.content,at);
                                CheckChartLinks(at);
                            }
                            if(v.Page=="tDaily") CheckTurns(page,at);
                            if(fixture==loss || fixture==crate)
                            {
                                bool theft=fixture==loss;
                                int before=Back.Count;
                                var link=scroll.content.GetComponentsInChildren<Button>(false).Single(b=>
                                    b.GetComponentsInChildren<TextMeshProUGUI>(false).Any(t=>t.text.StartsWith(T(theft?"txn48":"noCharge"),StringComparison.Ordinal)));
                                link.onClick.Invoke();
                                if(Back.Count!=before+1 || v.Page!="voucher" || v.Selected!=(theft?3:1) ||
                                    !ui.Handle.ContentRoot.GetComponentsInChildren<TextMeshProUGUI>(false).Any(t=>t.text==T(theft?"zeroExitNote":"noChargeNote")))
                                    Emit(at+" quantity voucher");
                                if(Back.Count==before+1) {v=Back.Pop();Render();}
                            }
                            if(fixture==grace || fixture==settled)
                            {
                                int index=TodayBudget(out _).Settlement;
                                var link=scroll.content.GetComponentsInChildren<Button>(false).Single(b=>
                                    b.name=="CSA.Record" && b.GetComponentsInChildren<TextMeshProUGUI>(false)
                                        .Any(t=>t.text==VoucherId(index)+"  ›"));
                                int before=Back.Count;
                                link.onClick.Invoke();
                                if(Back.Count!=before+1 || v.Page!="voucher" || v.Selected!=index)
                                    Emit(at+" settlement link");
                                if(Back.Count==before+1) {v=Back.Pop();Render();}
                            }
                            if(v.Page=="lots" || v.Page=="journal" && v.Selected<0 || v.Page=="memoGroup" || v.Page=="evidence")
                                CheckListTurns(page,at);
                            CheckBatch(at);
                            CheckHome(at);
                            count++;
                            Advance();
                        }
                        catch(Exception ex) { Main.Warn("QA inspect "+ex);Restore(); }
                    });
                }
                catch(Exception ex) { Main.Warn("QA advance "+ex);Restore(); }
            }
            ModHelper.Delay(Id,.4f,Advance);
        }
    }
}
