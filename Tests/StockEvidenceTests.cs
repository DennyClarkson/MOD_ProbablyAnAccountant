using System;
using System.Linq;

namespace ProbablyAccountant
{
    internal static class StockEvidenceTests
    {
        static void Check(bool ok,string name)
        {
            if(!ok) throw new Exception("Stock evidence: "+name);
        }
        static Part Item(int n,A account=A.Goods)=>new Part("item/"+n+"/unit","unit",1,6,account);
        static Book RoundTrip(Book b)=>Storage.Decode(Storage.Encode(b,null,null),b.Run,null);

        static void Counts()
        {
            var b=new Book("counts",1);
            var item=Item(90);
            b.BaseReceipt(b.Id("inventory.in"),item,6);
            Check(b.Journal[0].Missing && !b.Journal[0].ReviewMissing && !Reconciliation.Pending(b.Journal[0]) &&
                Reconciliation.Estimate(b.Journal[0]) && b.Journal[0].Counted==CountNote.Addition,
                "the original flag is retained separately");
            string saved=Storage.Encode(b,null,null);
            b.Use(b.Id("inventory.out"),item,A.Suspense);
            b.Issue(b.Id("inventory.reason"),item.Key);
            b.Issue(b.Id("inventory.reason"),item.Key);
            b=RoundTrip(b);
            Check(b.Journal[1].RelatedVoucher==1 && b.Journal[1].Counted==CountNote.SameItem &&
                b.Journal[2].RelatedVoucher==2 && b.Journal[2].Counted==CountNote.OldMemo &&
                !Reconciliation.Pending(b.Journal[2]) && !PairedLedger.Memo(b.Journal[2]) &&
                Reconciliation.Pending(b.Journal[3]) && PairedLedger.Memo(b.Journal[3]),
                "only the directly attached legacy note is a duplicate");
            Check(new Reconciliation(b,1,1).Issues.SequenceEqual(new[]{3}) &&
                new PairedLedger(b,1,1,null,0,9).Pending==1,"the T-account and review agree");
            var rows=new JournalRows(b.Journal,0,b.Journal.Count);
            Check(rows.Rows==2 && rows.Newest(1).Count==3 && rows.Newest(0).First==3 &&
                new JournalRows(b.Journal,0,4,group:false).Rows==4,"expandable physical count");
            var restored=Storage.Decode(saved,b.Run,null);
            Check(restored.Journal.Count==1 && restored.Journal[0].RelatedVoucher==0 &&
                restored.Lots[item.Key].Net==6,"no forward reference on rollback");
            restored.Sell(restored.Id("sale"),10,item);
            restored.Gift(restored.Id("gift"),item);
            restored.Use(restored.Id("inventory.out"),item,A.Suspense);
            Check(restored.Journal.Last().RelatedVoucher==0,"intervening sale invalidates the link");

            b=new Book("evidence",1);
            var raw=new Part("pool/unit","unit",1,6,A.Raw);
            b.BaseReceipt(b.Id("inventory.in"),raw,6);
            b.Use(b.Id("inventory.out"),raw,A.Suspense);
            Check(b.Journal.Last().Counted==CountNote.Removal && b.Journal.Last().RelatedVoucher==0,
                "a pool is not a serial number");
            b.Issue(b.Id("inventory.reason"),"pool/units");
            Check(Reconciliation.Pending(b.Journal.Last()),"lookalike key is not a duplicate");
            b.BaseReceipt(b.Id("inventory.in"),item,null);
            b.Use(b.Id("inventory.partial"),item,A.Suspense);
            Check(b.Journal.Last().RelatedVoucher!=0 && b.Journal.Last().Counted==CountNote.Partial &&
                Reconciliation.Pending(b.Journal.Last()) && Reconciliation.Pending(b.Journal[b.Journal.Count-2]),
                "matching quantities alone do not establish a price");
            b.BaseReceipt(b.Id("inventory.in"),item,6);
            b.Post("intervening",A.Expense,A.Payable,2,Flow.None,item.Key);
            b.Use(b.Id("inventory.out"),item,A.Suspense);
            Check(RoundTrip(b).Journal.Last().RelatedVoucher==0,"intervening mention on another voucher");
            b.BaseReceipt(b.Id("inventory.in"),item,6);
            b.Close(1,0);
            b.ResumeAfterGap(4);
            b.Import(item,6);
            b.Use(b.Id("inventory.out"),item,A.Suspense);
            b.Close(4,0);
            b=RoundTrip(b);
            Check(b.Journal[b.Journal.Count-2].RelatedVoucher==0 && new Report(b,4,4).CountedBalance==-6,
                "a replacement opening drops earlier count evidence and amounts");
            Check(!StockEvidence.LotKey("item/0/unit ×1",out _,out _) &&
                !StockEvidence.LotKey("item/1/unit ×0",out _,out _) &&
                !StockEvidence.LotKey("item/1/unit ×1 · item/2/unit ×1",out _,out _),"reject ambiguous item keys");
        }

        static void Cash()
        {
            var b=new Book("cash",1);
            b.Opening(A.Cash,25);
            b.BaseReceipt(b.Id("inventory.in"),Item(1),6);
            b.BaseReceipt(b.Id("inventory.in"),Item(2,A.Equipment),15);
            b.BaseReceipt(b.Id("energy.base"),new Part("power/item/1/unit","unit",12,1,A.Energy),4);
            b.Buy(b.Id("buy"),3,Item(3));
            var day=new ShopSummary(b,1,1);
            Check(day.Differences().Single(x=>x.Key=="whyUnknown").Effect==0 &&
                day.Differences().Single(x=>x.Key=="whyStock").Effect==-3 &&
                day.Differences().Single(x=>x.Key=="whyEquipment").Effect==0 &&
                day.CashChange==-3,"live physical counts do not imply cash movements");
            b.Close(1,b.Cash);
            var p=new Report(b,1,1);
            Check(p.StockDifference==10 && p.CountedEquipment==15 && p.CountedBalance==25 &&
                p.PositionCheck==25 && p.BridgeCheck==10 && p.RemainingPosition==0 && p.RemainingBridge==0 &&
                p.Profit==0 && !p.Verified,"preserve the original checks and profit, explain the difference separately");
            b.Reconcile(18);
            b.Close(2,b.Cash);
            b=RoundTrip(b);
            p=new Report(b,2,2);
            Check(p.CountedBalance==25 && p.StockDifference==0 && p.RemainingPosition==-4 &&
                p.OtherDifference==-4 && p.CashCheck==-4,"carry the balance but keep unclassified cash separate");
            day=new ShopSummary(b,1,2);
            Check(day.Moves.Unknown.Paid==4 && day.Differences().Single(x=>x.Key=="whyUnknown").Effect==-4 &&
                day.Profit+day.Differences().Sum(x=>x.Effect)==day.CashChange &&
                day.Differences().All(x=>b.Journal.Sum(e=>ShopSummary.Contribution(e,x.Accounts))==x.Effect),
                "overview lines trace to their exact contributions");
            b.Adjust(b.Id("energy.in"),new Part("power/item/5/unit","unit",3,1,A.Energy),null);
            b.BaseReceipt(b.Id("inventory.in"),Item(5),6);
            Check(b.Journal.Last().RelatedVoucher==b.Journal.Count-1 &&
                Reconciliation.Pending(b.Journal[b.Journal.Count-2]),"unknown historical charge is not repriced");
            b.BaseReceipt(b.Id("energy.base"),new Part("power/item/7/unit","unit",3,1,A.Energy),4);
            b.BaseReceipt(b.Id("inventory.in"),Item(7),6);
            Check(b.Journal.Last().RelatedVoucher==b.Journal.Count-1 &&
                b.Journal[b.Journal.Count-2].Counted==CountNote.Stored,"priced charge links to the matching body");
            b.BaseReceipt(b.Id("energy.base"),new Part("power/item/8/unit","unit",3,1,A.Energy),4);
            b.BaseReceipt(b.Id("inventory.in"),Item(9),6);
            Check(b.Journal.Last().RelatedVoucher==0,"unrelated battery never links");
            b.Sell(b.Id("sale"),10,Item(5),new Part("power/item/5/unit","unit",3,1,A.Energy));
            b.Sell(b.Id("sale"),5,Item(6));
            b.Close(3,b.Cash);
            p=new Report(b,3,3);
            Check(p.PartiallyCostedSales==1 && p.UncostedSales==1 && p.Revenue==15 && p.Cost==6 &&
                b.Journal.Where(e=>e.ProvisionalSale).All(e=>!e.SaleGross.HasValue && StockEvidence.Explanation(e)!=null),
                "distinguish booked portions from absent cost without inventing a margin");
        }
        static void Categories()
        {
            var b=new Book("review-categories",1);
            b.Opening(A.Cash,20);
            b.Sell(b.Id("sale"),5,Item(1));
            b.Issue(b.Id("dismantle.review"));
            b.Adjust(b.Id("energy.in"),new Part("power/item/4/unit","unit",12,1,A.Energy),null);
            b.BaseReceipt(b.Id("inventory.in"),Item(2),null);
            b.Reconcile(b.Cash-1);
            b.Issue(b.Id("other"));
            b.BaseReceipt(b.Id("inventory.in"),Item(3),3);
            b.Close(1,b.Cash);
            b=RoundTrip(b);
            var audit=new Reconciliation(b,1,1);
            var categories=Enumerable.Range(Reconciliation.SaleCost,6).ToArray();
            Check(audit.Issues.Select(i=>Reconciliation.Category(b.Journal[i])).SequenceEqual(categories) &&
                categories.All(g=>b.Journal.Count(e=>Reconciliation.Match(e,g))==1) &&
                b.Journal.All(e=>categories.Count(g=>Reconciliation.Match(e,g))==(Reconciliation.Pending(e)?1:0)),
                "one and only one review category per affected voucher");
            Check(audit.Issues.Select(i=>Reconciliation.Reason(b.Journal[i])).SequenceEqual(new[]{
                "explainSaleNoCost","explainDismantle","explainPriorEnergy","explainNoCountPrice","explainCash","explainOther"}) &&
                Reconciliation.Filters.Length==Reconciliation.Other+1 &&
                Reconciliation.Filters[Reconciliation.CashDifference]=="qCash","evidence and filter keys");
        }

        internal static void Run()
        {
            Counts(); Cash(); Categories();
            Console.WriteLine("PASS: noncash counts, original flags, related vouchers, resets and cash bridges.");
        }
    }
}
