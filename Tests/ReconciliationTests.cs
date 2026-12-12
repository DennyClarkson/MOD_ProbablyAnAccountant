using System;
using System.Linq;

namespace ProbablyAccountant
{
    internal static class ReconciliationTests
    {
        static void Check(bool value, string label)
        {
            if (!value) throw new Exception("Review: " + label);
        }

        internal static void Run()
        {
            var b = new Book("review", 2);
            b.Opening(A.Cash, 100);
            b.Issue("opening.problem");
            b.Import(new Part("x","thing"), 9);
            b.Buy("buy", 15, new Part("y","thing"));
            b.Close(2, 85);
            b.Close(3, 85);
            var r = new Report(b, 1, 3);
            var index = new Reconciliation(b, 1, 3);
            Check(index.Issues.SequenceEqual(new[]{1}) && index.Estimates.SequenceEqual(new[]{2}) &&
                index.FirstMissing == 0 && index.LastMissing == 0 && r.StartsLate && r.Observed &&
                !r.Gap && r.Provisional && !r.Balanced, "opening warning retained without a fictitious missing seal");
            Check(r.OpeningLimit(b) == 3 && b.Journal.Take(r.OpeningLimit(b)).SelectMany(e=>e.Lines)
                .Sum(l=>l.Delta(A.Goods)) == r.Opening[A.Goods], "include same-day opening but not purchase");
            var measured = new Report(b, 2, 3);
            var series = Reconciliation.Daily(b,measured,t=>t.Inventory);
            Check(series.Count==2 && series[0].Start==9 && series[0].End==24 && series[1].Start==24 &&
                series.Average(x=>x.Mean)==measured.MeanInventory &&
                Reconciliation.Daily(b,measured,t=>t.Assets).Average(x=>x.Mean)==measured.MeanAssets &&
                Reconciliation.Daily(b,measured,t=>t.Equity).Average(x=>x.Mean)==measured.MeanEquity,
                "ratio evidence ties to period daily means");
            Check(new Reconciliation(b, 3, 3).Estimates.Count == 0 && new Report(b, 3, 3).Estimated,
                "inventory carried but not counted twice");
            b.Post("unsealed", A.Cash, A.Sales, 20, Flow.Operating);
            var open = b.Journal.Last();
            Check(Report.InFlow(b,open,Flow.Operating,true) && !Report.InFlow(b,open,Flow.Operating),
                "include today's cash only in live journal");
            b.ResumeAfterGap(7);
            b.Opening(A.Cash, 10);
            b.Import(new Part("x","thing"), 7);
            b.Post("new", A.Cash, A.Sales, 2, Flow.Operating);
            b.Close(7, 12);
            var restart = new Report(b, 7, 7);
            Check(b.Journal.Take(restart.OpeningLimit(b)).SelectMany(e=>e.Lines)
                .Sum(l=>l.Delta(A.Cash)) == 10 && restart.Cash == 12, "restart opening trace");
            Check(!Report.InFlow(b,open,Flow.Operating,true) &&
                b.Journal.Count(e=>Report.InFlow(b,e,Flow.Operating,true)) == 2, "exclude abandoned open tail");
            index = new Reconciliation(b, 2, 7);
            Check(index.FirstMissing == 4 && index.LastMissing == 6 && index.Issues.Count == 2,
                "recognize first nonconsecutive close and gap voucher");
            int visits=0;
            var across=Reconciliation.Daily(b,new Report(b,1,7),t=>{ visits++;return t[A.Cash]; });
            Check(across.Count==3 && visits==0 && across[2].Start==10 && visits==2 &&
                across[2].End==12 && b.Journal[across[2].Index].Day==7 &&
                across[0].Start==100 && across[1].End==85,
                "random access reads only requested seals and uses rebuilt opening");
            Check(series.Count==2 && series[1].End==24 && series[0].Start==9 &&
                Reconciliation.Daily(b,new Report(b,4,6),t=>t.Assets).Count==0,
                "later closes do not extend an earlier evidence window or fill a gap");
            bool rejected=false;
            try {var unused=across[3];} catch(ArgumentOutOfRangeException) {rejected=true;}
            Check(rejected,"daily evidence bounds");
            var q = new Book("review.base", 1);
            q.BaseReceipt("inventory.in#1", new Part("item/12","tape"),9);
            q.BaseReceipt("inventory.in#2", new Part("item/123","tape"),9);
            q.BaseReceipt("inventory.in#3", new Part("item/12","tape"),8);
            q.Close(1,0);
            string snapshot = Storage.Encode(q,null,null);
            q.BaseReceipt("inventory.in#4", new Part("item/12","tape"),9);
            var line = new Line { Item = "item/12", Debit = A.Suspense, Credit = A.Capital, Amount = 9 };
            Check(Reconciliation.Sources(q,1,line).SequenceEqual(new[]{0}) &&
                Reconciliation.Sources(q,2,line).Length==2, "complete lot, amount and date");
            line.Credit=A.Other;
            Check(Reconciliation.Sources(q,2,line).Length==0, "unrelated correction excluded");
            var loaded = Storage.Decode(snapshot,q.Run,null);
            var audit = new Reconciliation(loaded,1,1);
            Check(audit.Issues.Count==3 && audit.Estimates.Count==3 && audit.FirstUnclearSeal==1 &&
                audit.FirstMissing==0, "overlap without duplicate seals or future postings");
            Check(Reconciliation.Match(new Entry{Kind=Kind.Reversal},3) &&
                Reconciliation.Match(new Entry{Id="stock.correction/6",Kind=Kind.Post},3) &&
                !Reconciliation.Match(new Entry{Id="stock.correctional/6",Kind=Kind.Post},3),
                "correction filter includes exact sources only");
            Check(new Reconciliation(loaded,2,1).FirstMissing==0 &&
                new Reconciliation(loaded,1,5).LastMissing==5, "empty versus trailing missing dates");
            var transfer = new Entry{Kind=Kind.Finish,Item="recipe#12 → pool/cable ×1 · pool/wire ×3"};
            Check(Book.Mentions(transfer,"recipe#12") && !Book.Mentions(transfer,"recipe#1") &&
                Book.Mentions(transfer,"pool/wire") && !Book.Mentions(transfer,"pool/wi") &&
                !Book.Mentions(transfer,"cable") && Book.Mentions(b.Journal[3],"y"), "exact batch drilldown");
            Check(Navigation.Adjacent(2,7,1,2,8,0)<0, "unaligned seven-day history is not a calendar week");
            int prior = Navigation.Adjacent(8,7,-1,1,10,3);
            Check(prior==1 && Navigation.End(prior,7,10,3)==3 && Navigation.Adjacent(prior,7,1,1,10,3)==8 &&
                Navigation.End(8,7,10,3)==10 && Navigation.End(8,7,11,0)==11, "three days one week apart");
            Check(Navigation.End(1,28,33,0)==28 && Navigation.Adjacent(29,28,-1,8,33,5)<0 &&
                Navigation.Adjacent(29,28,-1,8,33,0)==1, "month respecting available matched days");
            var periods=new Book("comparison",2);
            periods.Opening(A.Cash,100);
            for(int day=2;day<=16;day++)
            {
                if(day==9) periods.Post("only.sale",A.Cash,A.Sales,50,Flow.Operating);
                if(day==16) periods.Issue("bad.input","item/1");
                periods.Close(day,periods.Cash);
            }
            Report Range(int start,int end)=>new Report(periods,start,end);
            Check(Navigation.Compare(Range(8,9),Range(1,2))==Comparison.Incomplete &&
                Navigation.Compare(Range(1,2),Range(8,9))==Comparison.Incomplete,
                "no delta across partial installation week on either side");
            Check(Navigation.Compare(Range(15,15),Range(8,9))==Comparison.Unequal &&
                Navigation.Compare(Range(8,9),Range(2,3))==Comparison.Ready &&
                Navigation.Compare(Range(16,16),Range(15,15))==Comparison.Unverified &&
                Navigation.Compare(Range(8,9),null)==Comparison.Absent &&
                Navigation.Compare(Range(8,9),Range(1,0))==Comparison.Absent,
                "deltas require matched confirmed days, including zero sales days");
            Check(Navigation.Compare(new Report(b,7,7),new Report(b,2,2))==Comparison.Incomplete,
                "an opening after an observation gap never stands in for a full day");
        }
    }
}
