using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace ProbablyAccountant
{
    internal static class ReportExportTests
    {
        static void Check(bool ok,string name)
        {
            if(!ok) throw new Exception("Report export: "+name);
        }

        // Parse logical records, including embedded line breaks, for all file widths.
        static readonly Regex Cell=new Regex("\\G(?:\"((?:\"\"|[^\"])*)\"|([^\"\\r\\n,]*))(,|\\r\\n)");
        static List<Dictionary<string,string>> Read(byte[] bytes)
        {
            Check(bytes.Take(3).SequenceEqual(new byte[]{0xef,0xbb,0xbf}),"UTF-8 BOM");
            var text=new UTF8Encoding(false,true).GetString(bytes,3,bytes.Length-3);
            var rows=new List<Dictionary<string,string>>();
            var cells=new List<string>();
            string[] header=null;
            int offset=0;
            foreach(Match m in Cell.Matches(text))
            {
                offset+=m.Length;
                cells.Add(m.Groups[1].Success?m.Groups[1].Value.Replace("\"\"","\""):m.Groups[2].Value);
                if(m.Groups[3].Value==",") continue;
                if(header==null) header=cells.ToArray();
                else
                {
                    Check(header.Length==cells.Count,"consistent row width");
                    rows.Add(header.Select((key,i)=>(key,i)).ToDictionary(x=>x.key,x=>cells[x.i]));
                }
                cells.Clear();
            }
            Check(header!=null && cells.Count==0 && offset==text.Length,"CRLF and balanced quotes");
            return rows;
        }
        static void Readback()
        {
            var files=ReportExport.Files(new Book("writer",1),1,1,1,false,Key,Summary).ToList();
            var disk=new Dictionary<string,byte[]>();
            byte[] Get(string name)=>disk.TryGetValue(name,out var bytes)?bytes:null;
            void Write(string name,byte[] bytes)=>disk.Add(name,bytes);
            bool Rejected(Action action)
            {
                try { action(); }
                catch(System.IO.IOException) { return true; }
                catch(System.IO.InvalidDataException) { return true; }
                return false;
            }
            Check(Rejected(()=>ExportWriter.Save("broken",files,(path,bytes)=>{
                if(path.EndsWith("02-general-t.csv",StringComparison.Ordinal)) bytes=new byte[]{0};
                Write(path,bytes);
            },Get)) && !disk.ContainsKey("broken/00-index.csv"),"failed readback leaves no completed index");
            Check(Rejected(()=>ExportWriter.Save("missing",files.Take(files.Count-1),Write,Get)) &&
                !disk.ContainsKey("missing/00-index.csv"),"reject missing index");
            Check(Rejected(()=>ExportWriter.Save("early",files.Reverse<KeyValuePair<string,byte[]>>(),Write,Get)) &&
                !disk.ContainsKey("early/00-index.csv"),"reject early index");
            Check(ExportWriter.Save("ok",files,Write,Get)==23 && disk.ContainsKey("ok/00-index.csv") &&
                Rejected(()=>ExportWriter.Save("ok",files,Write,Get)),"complete, verified and not overwritten");
        }

        static string Key(string key)=>key=="closedPositionAt"?"as of":key;
        static string Summary(Entry e)=>e.Id;
        static string Number(decimal value)=>value.ToString("0.############################",CultureInfo.InvariantCulture);
        static Dictionary<string,byte[]> Files(Book book,int from,int to,int span=Period.Week,bool full=false)
        {
            var set=ReportExport.Files(book,from,to,span,full,Key,Summary,k=>"\u200b@name", "=live, \"term\"\r\nnext")
                .ToDictionary(f=>f.Key,f=>f.Value);
            Check(set.Count==23 && set.Keys.All(name=>Regex.IsMatch(name,@"^\d\d-[a-z-]+\.csv$")),"safe unique file names");
            foreach(var file in set.Values) Read(file);
            Check(Read(set["00-index.csv"]).Select(r=>r["xFile"]).OrderBy(x=>x)
                .SequenceEqual(set.Keys.Where(x=>x!="00-index.csv").OrderBy(x=>x)),"index covers package");
            Check(set["01-journal.csv"].SequenceEqual(LedgerCsv.Export(book,from,to,Key,Summary)),"original journal unchanged");
            return set;
        }

        static void Production()
        {
            var b=new Book("production-files",1);
            b.Opening(A.Cash,100);
            string batch="@Batch-1";
            var pack=new Part("pool/wood","wood",1,4,A.Raw);
            b.Buy("stock",12,pack);
            b.Start(b.Id("recipe.start"),batch,pack);
            b.Close(1,b.Cash);
            b.Power("meter",batch,4);
            b.Finish(b.Id("recipe.finish"),batch,new Part("item/9/kit","kit",1,3),
                new Part("item/12/tape","tape",1,1));
            b.Finish(b.Id("unknown"),"missing",new Part("none","?",1,0));
            var all=Read(ReportExport.Files(b,1,2,1,false,Key,Summary,itemAt:(key,i)=>"=item,"+i)
                .Single(pair=>pair.Key=="22-production.csv").Value);
            Check(all.Count==5 && all[0]["xBatch"]=="'@Batch-1" && all[0]["xComponent"]=="'=item,2" &&
                all[0]["batchCost"]=="12" && all[0]["batchPhase"]=="batchFeed" && all[0]["batchUnits"]=="×1" &&
                all[0]["csvStatus"]=="csvClosed","ingredient, period, safe batch and snapshot label");
            Check(all[1]["batchPhase"]=="batchPower" && all[1]["batchCost"]=="4" &&
                all[2]["batchCost"]=="12" && all[3]["batchCost"]=="4" && all[3]["batchPhase"]=="batchOutput" &&
                all[2]["csvEstimate"]=="csvYes" && all[2]["csvStatus"]=="today","stage without repricing");
            Check(all[4]["batchPhase"]=="batchBase" && all[4]["batchCost"]=="" && all[4]["csvMissing"]=="csvYes",
                "unpriced estimate has no invented zero");
            Check(Read(Files(b,1,1)["22-production.csv"]).Count==1 &&
                Read(Files(b,2,2)["22-production.csv"]).Count==4,"each step stays on its own date");
        }

        internal static void Run()
        {
            Production();
            var b=new Book("reports",1) {Rate=.4641m};
            b.Opening(A.Cash,1000);
            for(int day=1;day<=14;day++)
            {
                if(day%7==1)
                {
                    b.Post(b.Id("sale"),A.Cash,A.Sales,100,Flow.Operating);
                    b.Post(b.Id("expense"),A.Expense,A.Cash,day==1?60:65,Flow.Operating);
                }
                b.Close(day,b.Cash);
            }
            var seal=b.LastClose(14).Seal;
            var d=Dcf.AtClose(b,seal);
            Check(d!=null && d.Equity.HasValue,"DCF fixture");
            b.Rate=.1m;
            const string key="item/1/壳,\"壳\"\r\nA";
            b.Buy("+voucher",12.50m,new Part(key,"＠type"));
            b.Lots[key].Shell=new BottleCost(5m,0);
            b.RentPayment(7);
            b.Issue("check","?unknown");
            string Snapshot()=>Storage.Encode(b,(_,__)=>throw new Exception("unexpected sidecar"),_=>null);
            var before=Snapshot();
            var culture=CultureInfo.CurrentCulture;
            Dictionary<string,byte[]> files;
            try
            {
                CultureInfo.CurrentCulture=CultureInfo.GetCultureInfo("fr-FR");
                files=Files(b,8,15);
            }
            finally { CultureInfo.CurrentCulture=culture; }
            Check(Files(b,8,15).All(f=>files[f.Key].SequenceEqual(f.Value)) && before==Snapshot(),
                "read-only deterministic and culture independent");
            List<Dictionary<string,string>> Rows(string name)=>Read(files[name+".csv"]);
            var general=Rows("02-general-t");
            Check(general.Count==b.Entries(8,15).Sum(x=>x.Lines.Count) &&
                general.All(x=>x["csvDr"]==x["csvCr"]) && general.Select(x=>x["voucher"])
                    .SequenceEqual(general.Select(x=>x["voucher"]).OrderBy(x=>x)),"chronological posting pairs");
            var buy=general.Single(x=>x["csvItem"]==key);
            Check(buy["csvStatus"]=="today" && buy["csvSummary"]=="'+voucher" &&
                buy["csvDebit"]=="aGoods" && buy["csvCredit"]=="aCash","open entry and injection protection");
            var accounts=Rows("03-accounts");
            Check(accounts.Count(x=>x["xRow"]=="tPosted")==general.Count*2 &&
                accounts.Single(x=>x["xRow"]=="total" && x["subject"]=="aCash")["end / debit"]==Number(b.Cash),
                "both sides and working cash");
            Check(Rows("04-trial").Single(x=>x["historyPeriod"]=="current" && x["subject"]=="aCash")["end"]=="1075",
                "closed trial excludes today");
            var income=Rows("05-statements").Single(x=>x["metric"]=="net");
            var live=Rows("21-overview");
            string Brief(string key)=>live.Single(x=>x["metric"]==key)["amount"];
            Check(live.All(x=>x["csvStatus"]=="today" && x["xRecorded"]=="8") && Brief("shopReceived")=="100" &&
                Brief("shopPaid")=="84.5" && Brief("net")=="28" && Brief("knownChange")=="15.5" &&
                Brief("whyStockDown")=="-12.5","live results include today and signed balance differences");
            Check(Rows("05-statements").Single(x=>x["metric"]=="opIn")["current"]=="100" &&
                Rows("05-statements").Single(x=>x["metric"]=="opOut")["current"]=="-65",
                "formal cash receipts and payments stop at the last close");
            Check(income["current"]=="35" && income["prior"]=="40" && income["diff"]=="-5","matching periods");
            Check(Rows("06-periods").Count==2 && Rows("06-periods").All(x=>x["net"]=="35"),"selected week and month");
            var ratios=Rows("07-ratios").Where(x=>x["historyPeriod"]=="current").ToArray();
            Check(ratios.Length==12 && ratios.Single(x=>x["metric"]=="apNamenetMargin")["xResult"]=="35" &&
                ratios.Single(x=>x["metric"]=="apNamequick")["xReason"]=="apWhynoPayable" &&
                ratios.Single(x=>x["metric"]=="apNameinventoryDays")["xDenominator"]=="","ratio values and missing inputs");
            Check(Rows("08-daily-means").Count==42,"sealed daily bases for both periods");
            Check(Rows("09-valuation").Single(x=>x["metric"]=="rate")["xResult"]=="46.41" &&
                Rows("10-scenarios").Single(x=>x["xScenario"]=="apScenario1")["xEquity"]==Number(d.Equity.Value) &&
                Rows("11-forecast").Select(x=>x["chartForecast"]).SequenceEqual(
                    d.Cases.SelectMany(c=>c.Forecast).Select(Number)),"saved rate, three scenarios, eight weeks each");
            Check(Rows("09-valuation").Where(x=>x["metric"]=="xObservedFCF")
                .Select(x=>x["xResult"]).SequenceEqual(d.ActualWeeks(b).Select(w=>Number(w.Free))) &&
                Rows("09-valuation").Where(x=>x["metric"]=="xObservedSales")
                .Select(x=>x["date"]).SequenceEqual(new[]{"7","14"}),"priced sample and original weeks");
            Check(Rows("12-charts").Count==16 &&
                Rows("12-charts").Count(x=>x["chartValue"]==Number(d.Equity.Value))==2,"daily, weekly and earlier chart points");
            Check(Rows("13-property").Single()["rentPaid"]=="7" &&
                Rows("14-property-events").Single()["csvStatus"]=="today","open rent");
            var lot=Rows("15-stock").Single();
            Check(lot["lot"]=="'\u200b@name" && lot["xType"]=="'＠type" && lot["xInsideNet"]=="7.5" &&
                lot["date"]=="15" && Rows("16-cost-trace").Single(x=>x["csvItem"]==key)["traceUnit"]=="12.5",
                "lot snapshot, split, escaped identifiers and historical cost");
            Check(Rows("17-checks").First()["xIssues"]=="0" && Rows("18-review").Single()["missingShort"]=="csvYes" &&
                Rows("18-review").Single()["xReviewGroup"]=="qOther" &&
                Rows("18-review").Single()["xCountNature"]=="explainOther",
                "open issues do not contaminate sealed checks");
            Check(Rows("19-policy").Count==7 && Rows("20-notes").Last()["notes"]=="'=live, \"term\"\r\nnext",
                "original policy and guarded live terms");

            files=Files(b,15,15,1);
            var pos=Rows("05-statements").Where(x=>x["reports"]=="position").ToArray();
            Check(pos.Single(x=>x["metric"]=="aCash")["current"]=="1075" &&
                pos.All(x=>x["current / quality"]=="as of 14") &&
                Rows("05-statements").Where(x=>x["reports"]!="position").All(x=>x["current"]=="") &&
                Rows("21-overview").Single(x=>x["metric"]=="cashEnd")["amount"]=="1055.5",
                "live cash and last closed position have separate amounts and explicit cutoffs");
            Check(Rows("00-index").Single(x=>x["xFile"]=="05-statements.csv")["quality"]=="as of 14" &&
                Rows("00-index").Single(x=>x["xFile"]=="04-trial.csv")["xTo"]=="" &&
                Rows("17-checks").Single()["csvEstimate"]=="" && Rows("17-checks").Single()["csvMissing"]=="",
                "no invented closed interval or inherited flags in a live-only export");

            Check(Rows("05-statements").All(x=>x["xComparison"]=="noPeriodComparison") &&
                Rows("00-index").All(x=>x["xComparison"]=="" || x["xComparison"]=="noPeriodComparison"),
                "an open day does not imply missing prior history");
            files=Files(b,15,15,7,true);
            Check(Rows("05-statements").All(x=>x["prior"]=="" && x["diff"]=="") &&
                Rows("00-index").All(x=>x["xPriorStart"]=="" && x["xPriorEnd"]==""),
                "full prior toggle cannot invent an activity period on an unclosed Monday");

            files=Files(b,8,10,7,true);
            Check(Rows("05-statements").Single(x=>x["metric"]=="net")["diff"]=="","unequal periods");
            seal.Model=100;
            files=Files(b,14,14,1);
            Check(Rows("09-valuation").Single(x=>x["metric"]=="csvValue")["xReason"]=="apDifferentModel" &&
                Rows("11-forecast").Count==0 && Rows("16-cost-trace").Count==0 && Rows("15-stock").Single()["date"]=="15",
                "unsupported model, no backfilled forecast or historical inventory");
            files=Files(new Book("new",1),1,1);
            Check(Rows("05-statements").All(x=>x["current"]=="") && Rows("07-ratios").All(x=>x["xReason"]=="apWhynoDays")
                && Rows("12-charts").Count==0 && Rows("17-checks").Single()["bridge"]=="","empty first day");
            Check(Rows("09-valuation").Single(x=>x["metric"]=="xFirstCheck")["xResult"]=="14",
                "first possible close before first seal");
            var gap=new Book("gap",1);
            gap.Opening(A.Cash,100);
            gap.Close(1,100);
            gap.ResumeAfterGap(4);
            gap.Opening(A.Cash,95);
            while(gap.Day<=31) gap.Close(gap.Day,gap.Cash);
            files=Files(gap,1,31,31);
            var daily=Rows("12-charts").Where(x=>x["xInterval"]=="tPerDay").ToArray();
            Check(daily.Length==31 && daily[1]["chartSales"]=="" && daily[2]["quality"]=="chartMissing" &&
                daily[30]["chartSales"]=="0" && Rows("17-checks").Single()["xGapEnd"]=="3",
                "all pages, gaps distinct from recorded zero");
            Check(Rows("09-valuation").Single(x=>x["metric"]=="csvValue")["xReason"]=="dcfBreak" &&
                Rows("09-valuation").Single(x=>x["metric"]=="xCheckFrom")["xResult"]=="1" &&
                Rows("09-valuation").Single(x=>x["metric"]=="xCheckTo")["xResult"]=="7" &&
                Rows("09-valuation").First(x=>x["metric"]=="fcff")["xResult"]=="" &&
                Rows("11-forecast").Count==0,"unobserved week has no free cash figure");
            while(gap.Day<=35) gap.Close(gap.Day,gap.Cash);
            files=Files(gap,35,35,1);
            Check(Rows("09-valuation").Single(x=>x["metric"]=="csvValue")["xReason"]=="dcfSalesLow" &&
                Rows("09-valuation").Single(x=>x["metric"]=="xSampleFree")["xResult"]=="0" &&
                Rows("10-scenarios").Count==0,"observed zero without a price");
            var opened=new Book("started-late",2);
            opened.Opening(A.Cash,100);
            for(int day=2;day<=56;day++)
            {
                opened.Post(opened.Id("sale"),A.Cash,A.Sales,2,Flow.Operating);
                opened.Close(day,opened.Cash);
            }
            files=Files(opened,20,20,1);
            Check(Rows("09-valuation").Single(x=>x["metric"]=="xFirstCheck")["xResult"]=="21" &&
                Rows("09-valuation").Single(x=>x["metric"]=="aSales")["date"]=="14" &&
                Rows("11-forecast").Count==0,"short opening week is excluded from the estimate");
            files=Files(opened,1,28,28);
            const string first="bookFrom 2 · verified";
            var measured=Rows("17-checks").Single();
            Check(measured["quality"]==first && measured["xGapEnd"]=="" && measured["xGapStart"]=="" &&
                measured["xClosed"]=="27" && measured["xExpected"]=="28" &&
                Rows("13-property").Single()["quality"]=="bookFrom 2 · csvClosed" &&
                Rows("21-overview").All(x=>x["quality"]==first && x["xRecorded"]=="27"),
                "calendar coverage is separate from missing seals in checks, lease and overview");
            Check(Rows("06-periods").Count(x=>x["quality"]==first)==2 &&
                Rows("07-ratios").Single(x=>x["metric"]=="apNamenetMargin")["xResult"]=="100" &&
                Rows("08-daily-means").Count==81 && Rows("09-valuation").Single(x=>x["metric"]=="xSampleStart")["xResult"]=="8",
                "use recorded days for averages, only full weeks for valuation");
            var points=Rows("12-charts");
            var openingWeek=points.First(x=>x["xInterval"]=="tPerWeek");
            Check(points.Count==31 && points.All(x=>x["xFrom"]!="1" && x["quality"]!="chartMissing") &&
                openingWeek["xFrom"]=="2" && openingWeek["xTo"]=="7" && openingWeek["chartSales"]=="12" &&
                openingWeek["quality"]=="shortWeek · verified","clip first chart day and retain partial week");
            files=Files(opened,29,56,28);
            Check(Rows("05-statements").All(x=>x["diff"]=="" && x["xComparison"]=="compareOpening") &&
                Rows("05-statements").Single(x=>x["metric"]=="net")["prior"]=="54" &&
                Rows("12-charts").Single(x=>x["xInterval"]=="tPerWeek" && x["xTo"]=="7")["chartSales"]=="12",
                "display observed prior amounts but never subtract an incomplete month");
            var review=new Book("pending",1);
            review.Opening(A.Cash,100);
            review.Close(1,100);
            review.BaseReceipt("inventory.in#2",new Part("pending","item"),5);
            var sold=new Part("sold","goods");
            review.Buy("buy",3,sold);
            review.Sell("sell",12,sold);
            review.Close(2,109);
            files=Files(review,2,2,1);
            var check=Rows("17-checks").First();
            Check(check["aSuspense"]=="-5" && check["xUnassigned"]=="5" && check["xStockDifference"]=="5" &&
                check["xRemainingBridge"]=="0" && check["quality"]=="provisional","stock difference and remaining bridge");
            Check(Rows("05-statements").Single(x=>x["metric"]=="xUnassigned")["current"]=="5",
                "unassigned amount uses the same sign on the balance sheet and summary");
            var change=Rows("05-statements").Single(x=>x["metric"]=="net");
            Check(change["diff"]=="9" && change["xComparison"]=="compareCheck" &&
                Rows("12-charts").First()["chartGrossPct"]=="75","provisional but measurable");
            review.Sell("unknown",3,new Part("absent","goods"));
            review.Close(3,112);
            files=Files(review,3,3,1);
            Check(Rows("17-checks").First()["xMissingSales"]=="1" && Rows("12-charts").First()["chartGrossPct"]=="" &&
                Rows("07-ratios").First()["xReason"]=="apWhymissingCost","missing cost cannot imply a 100% margin");
            var uncosted=Rows("18-review").Single();
            Check(uncosted["xReviewGroup"]=="qSale" && uncosted["xCountNature"]=="explainSaleNoCost",
                "exported reason uses the same evidence as the voucher");
            var disk=new Book("review-flags",1);
            var scrap=new Part("item/17/unit","unit");
            disk.BaseReceipt(disk.Id("inventory.in"),scrap,4);
            disk.Use(disk.Id("inventory.out"),scrap,A.Suspense);
            disk.Issue(disk.Id("inventory.reason"),scrap.Key);
            disk.Close(1,0);
            files=Files(disk,1,1,1);
            var reviewed=Rows("18-review");
            Check(reviewed.Count==3 && reviewed.All(x=>x["xSourceFlag"]=="csvYes" &&
                x["missingShort"]=="csvNo" && x["xReviewGroup"]=="") &&
                reviewed[1]["xLinkedVoucher"]==reviewed[0]["voucher"] && reviewed[2]["xLinkedVoucher"]==reviewed[1]["voucher"] &&
                reviewed[1]["xCountNature"]=="explainMatchBasis" && reviewed[2]["xCountNature"]=="explainCountMemo" &&
                Rows("17-checks").First()["xIssues"]=="0","original flags and explanatory links remain visible");
            Readback();
            Console.WriteLine("Report export: 23 files, periods, live data, historical valuation, gaps, readback and CSV safety passed.");
        }
    }
}
