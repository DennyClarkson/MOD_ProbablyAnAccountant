using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Security.Cryptography;

namespace ProbablyAccountant
{
    public static class LedgerBench
    {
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
            Time("Re-save",()=>Token());
            Time("Reload",()=>Storage.Decode(saved,b.Run,k=>mem[k]));
            IEnumerable<KeyValuePair<string,byte[]>> Export()=>ReportExport.Files(b,1,days,days,false,k=>k,e=>e.Id);
            Time("Export all",()=>{foreach(var item in Export()) GC.KeepAlive(item.Value);});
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
