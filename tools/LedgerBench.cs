using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Security.Cryptography;

namespace ProbablyAccountant
{
    public static class LedgerBench
    {
#if DOCUMENT_EXPORT
        public static string DocumentRoot;
#endif
        static Book Build(int days,int pairs)
        {
            var b=new Book("counter",1);
            b.Opening(A.Cash,500);
            var part=new Part("pool/milk","milk",1,9);
            for(int d=1;d<=days;d++)
            {
                for(int i=0;i<pairs;i++)
                {
                    b.Buy(b.Id("purchase"),9,part);
                    b.Sell(b.Id("sale"),15,part);
                }
                for(int i=0;i<3;i++) b.Gift(b.Id("scavenge"),new Part("pool/glass","glass"));
                b.Post(b.Id("service"),A.Expense,A.Cash,5,Flow.Operating);
                b.Close(d,b.Cash);
            }
            return b;
        }

        public static void Run(int days,int pairs,int loops,bool hash)
        {
            var b=Build(days,pairs);
            Console.WriteLine("Days="+days+" pairs per day="+pairs+" vouchers="+b.Journal.Count);
            var mem=new Dictionary<string,byte[]>();
            string Token()=>Storage.Encode(b,(k,v)=>mem[k]=v,k=>mem.TryGetValue(k,out var value)?value:null);
            var saved=Token();
            void Time(string label,Action body,int repeats=1)
            {
                body();
                double[] times=new double[loops],sizes=new double[loops];
                var watch=new Stopwatch();
                for(int i=0;i<loops;i++)
                {
                    long start=GC.GetAllocatedBytesForCurrentThread();
                    watch.Restart();
                    for(int n=0;n<repeats;n++) body();
                    watch.Stop();
                    times[i]=watch.Elapsed.TotalMilliseconds/repeats;
                    sizes[i]=(GC.GetAllocatedBytesForCurrentThread()-start)/1024.0/repeats;
                }
                Array.Sort(times); Array.Sort(sizes);
                Console.WriteLine("{0,-20} {1,8:F3} ms {2,11:F2} KiB",label,times[loops/2],sizes[loops/2]);
            }
            int end=b.Journal.Count;
            Time("Ledger page",()=>new PairedLedger(b,1,days,null,1400,5),3);
            Time("Cash page",()=>new PairedLedger(b,1,days,A.Cash,0,5),3);
            Time("Journal",()=>new JournalRows(b.Journal,0,end,null,true),3);
            Time("One month",()=>new Report(b,days-27,days),12);
            Time("All reports",()=>new Report(b,1,days));
            Time("Overview",()=>new ShopSummary(b,1,b.Day));
#if CHART_WINDOW
            // Only summary lookup. Event captions, canvas and mouse handling
            // belong to the in-game QA timings. Compare the two algorithms
            // with the same input and independently check the expected profit.
            foreach(bool weekly in new[]{false,true})
            {
                var page=new ChartPage(1,days,weekly,days);
                int shift=ReportWindow.ComparisonShift(1,days,days);
                var repeated=new ChartWindow();
                string unit=weekly?"weeks":"days";
                void Read(bool reuse,bool totals)
                {
                    var view=reuse && totals?new ChartWindow():repeated;
                    if(!reuse && totals)
                    {
                        var full=new ReportWindow(b,1,days,days,false,false);
                        if(full.Current.Days!=days || full.Shift!=shift) throw new Exception("Bad chart interval");
                    }
                    if(reuse)
                    {
                        if(totals && (ChartWindow.Days(b,1,days)!=days || b.HasCloseGap(1,days)))
                            throw new Exception("Bad chart dates");
                        view.Prepare(b,page,shift);
                    }
                    decimal profit=0;
                    for(int i=0;i<page.Columns.Length;i++)
                    {
                        var p=page.Columns[i];
                        profit+=(reuse?view.Read(p,i,false):p.Read(b)).Profit;
                    }
                    if(profit!=(page.Last-page.First+1)*(pairs*6m-5)) throw new Exception("Incorrect chart");
                }
                Time("With total "+unit,()=>Read(false,true),3);
                Time("Just page "+unit,()=>Read(true,true),6);
                Time("New series "+unit,()=>Read(false,false),6);
                Time("Reuse page "+unit,()=>Read(true,false),1000);
            }
#endif
            Time("Re-save",()=>Token());
            Time("Reload",()=>Storage.Decode(saved,b.Run,k=>mem[k]));
            IEnumerable<KeyValuePair<string,byte[]>> Export()=>ReportExport.Files(b,1,days,days,false,k=>k,e=>e.Id);
            Time("Export all",()=>{foreach(var item in Export()) GC.KeepAlive(item.Value);});
#if DOCUMENT_EXPORT
            var words=new Dictionary<string,Dictionary<string,string>>();
            foreach(var code in new[]{"zh","en"})
                words[code]=System.IO.File.ReadLines(System.IO.Path.Combine(DocumentRoot,"Localization",code+".csv"))
                    .Where(l=>l.Contains(",")).Select(l=>l.Split(new[]{','},2))
                    .ToDictionary(a=>a[0],a=>a[1].Replace("\\n","\n"));
            var resources=new Dictionary<string,byte[]>();
            foreach(var file in new[]{"ShopLedger.ttf","Workbook.xml","Theme.xml"})
                resources[file]=System.IO.File.ReadAllBytes(System.IO.Path.Combine(DocumentRoot,"Reports",file));
            string Z(string k)=>words["zh"][k];
            string E(string k)=>words["en"][k];
            void Document(string name,Func<byte[]> build)
            {
                int size=0;
                Time(name,()=>size=build().Length);
                Console.WriteLine(name+" size="+size);
            }
            Document("Full Excel",()=>ReportExport.Workbook(b,1,days,days,false,Z,e=>e.Id,k=>resources[k]));
            Document("Monthly Excel",()=>ReportExport.Workbook(b,days-27,days,28,false,Z,e=>e.Id,k=>resources[k]));
            Document("Full PDF",()=>FinancialPdf.Create(b,1,days,days,false,Z,E,resources["ShopLedger.ttf"]));
#endif
            if(saved!=Token()) throw new Exception("Changed token");
            if(!hash) return;
            using var sha=SHA256.Create();
            var timer=Stopwatch.StartNew();
            long prior=GC.GetAllocatedBytesForCurrentThread();
            foreach(var pair in Export())
            {
                timer.Stop();
                long bytes=GC.GetAllocatedBytesForCurrentThread()-prior;
                Console.WriteLine("{0,-22} {1,6:F1} ms {2,10:F1} KiB {3}",pair.Key,timer.Elapsed.TotalMilliseconds,
                    bytes/1024d,BitConverter.ToString(sha.ComputeHash(pair.Value)).Replace("-",""));
                prior=GC.GetAllocatedBytesForCurrentThread();
                timer.Restart();
            }
        }
    }
}
