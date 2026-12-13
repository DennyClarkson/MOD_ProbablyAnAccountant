using System;
using System.Linq;

namespace ProbablyAccountant
{
    static partial class AdapterTests
    {
        static void RecyclerOverflow()
        {
            {
                var b=Start();
                var machine=Stock.Add("recycler",uniqueId:11);
                var cell=machine.children.Add("battery",1,14,21);
                cell.charge=4;
                b.Buy("cell",14,Economy.Components(cell).ToArray());
                Store.playerCash-=14;
                var output=EmporiumEntry.Instance.afterhourInventory;
                object[] args={machine,machine.children,output,null};
                Machine("Recycle","Prefix",args);
                machine.count=1;
                cell.Destroy();
                Machine("RecyclerYield","Prefix",output,"metal");
                output.Add("metal",1,14);
                Machine("Completed","Prefix",machine);
                Machine("Recycle","Finalizer",args[3]);
                Check(b.Lots["pool/metal"].Net==14 && b.Lots.Count==1 && b.Balance(A.Suspense)==0,
                    "recycler counts a charged input once and includes both shell and energy basis");
            }
            foreach(string route in new[]{"store","merge","unrelated","lost","miscount"})
            {
                var b=Start();
                var machine=Stock.Add("recycler",uniqueId:11);
                var input=machine.children;
                var output=EmporiumEntry.Instance.afterhourInventory;
                var junk=input.Add("compacted_junk",value:100);
                junk.tags["pack"]=1;
                junk.tags["packed"]=12;
                Buy(junk,48);
                var prior=Stock.Add("glass_cullet",2,2);
                Buy(prior,8);
                var metal=output.Add("scrap_metal",2,4);
                Buy(metal,6);
                object[] args={machine,input,output,null};
                Machine("Recycle","Prefix",args);
                Machine("ProgressChange","Prefix",machine,"glass");
                machine.progress=5000;
                machine.count=route=="miscount"?8:9;
                junk.tags["packed"]=3;
                junk.unitValue=25;
                for(int i=0;i<3;i++) Machine("RecyclerYield","Prefix",output,"scrap_metal");
                metal.unitCount+=3;
                for(int i=0;i<2;i++) Machine("RecyclerYield","Prefix",output,"printer_plastic");
                output.Add("printer_plastic",2,5);
                Machine("RecyclerYield","Prefix",output,"glass_cullet");
                var last=new GameInventory().Add("glass_cullet",1,2);
                last.MoveTo(null);
                Call(typeof(Economy),"StockDelivery","Prefix",output,last);
                if(route=="merge")
                {
                    CraftHook("StackReceipt","Prefix",last,prior,1,null);
                    prior.unitCount++;
                    last.unitCount=0;
                    last.Destroy();
                }
                else if(route=="unrelated") { last.Destroy(); prior.unitCount++; }
                else last.MoveTo(Stock);
                Call(typeof(Economy),"StockDelivery","Postfix",output,last);
                if(route=="lost") last.Destroy();
                Machine("Completed","Prefix",machine);
                Machine("Recycle","Finalizer",args[3]);
                if(route=="store" || route=="merge")
                {
                    var key=Book.RecyclingPrefix+Economy.Key(machine);
                    Check(b.Lots[Economy.Key(junk)].Net==12 && b.Lots[Economy.Key(metal)].Net==22.62m &&
                        b.Lots["pool/printer_plastic"].Net==13.84m && b.Lots[Economy.Key(prior)].Qty==3 &&
                        b.Lots[Economy.Key(prior)].Net==10.77m && b.Lots[key].Net==2.77m &&
                        b.Balance(A.Suspense)==0 && !b.Journal.Last().Missing,
                        "recycler full grid sends sixth product through "+route);
                }
                else Check(b.Journal.Last().Kind==Kind.Issue && b.Lots[Economy.Key(junk)].Net==48,
                    "recycler spill rejects "+route);
            }
        }

        static GameItem RunningRecycler(int cost = 12, int id = 35)
        {
            var machine = Stock.Add("recycler", 1, 40, id);
            machine.machine = true;
            machine.tags[RecyclerHelper.RECYCLER_TAG] = 1;
            Buy(machine, 40);
            Recycle(machine, 5000, cost, deliver: false);
            return machine;
        }

        static void SellRecycler(GameItem item, int price)
        {
            if (price > 0)
            {
                Store.playerCash += price;
                Store.runStats.itemsSold++;
                Store.runStats.totalSales += price;
            }
            Sale(item, price);
            item.MoveTo(null);
        }

        static Report CloseRecyclerDay(Book b)
        {
            Economy.Audit(b);
            b.Close(b.Day, Store.playerCash);
            return new Report(b, 1, b.Day - 1);
        }

        static void RecyclerSale()
        {
            var b = Start();
            var machine = RunningRecycler();
            string body = Economy.Key(machine), key = Book.RecyclingPrefix + body;
            int finish = b.Journal.Count - 1;
            machine.progress = 2000;
            machine.modifiedState.dict[RecyclerHelper.PROGRESS_INT_PREFIX + "second"] = new TagState(3000);
            machine.modifiedState.dict["unrelated"] = new TagState(4000);
            machine.MoveTo(EmporiumEntry.Instance.offsite);
            EmporiumEntry.Instance.aliases.Add(machine);
            Economy.Audit(b);
            Check(b.Lots[key].Net == 12 && b.Journal.Count == finish + 1 && machine.modifiedState.dict.Count == 3,
                "stored recycler and overlapping stock roots retain all progress without creating tags");
            b.Close(1, Store.playerCash);
            b = Reload(b);
            EmporiumEntry.Instance.aliases.Clear();
            machine.MoveTo(Stock);
            int sale = b.Journal.Count;
            SellRecycler(machine, 50);
            Sale(machine, 50);
            var voucher = b.Journal[sale];
            Check(b.Journal.Count == sale + 1 && voucher.Day == 2 && voucher.Kind == Kind.Sell &&
                voucher.Lines.Count == 3 && voucher.Lines.Any(l => l.Item == key && l.Credit == A.Wip &&
                    l.Debit == A.Other && l.Amount == 12 && l.Flow == Flow.None) &&
                Book.DetailKeys(voucher).SequenceEqual(new[] { body, key }) && voucher.SaleGross == null,
                "recycler cost and work leave in one sale voucher with no duplicate or merchandise margin");
            var r = CloseRecyclerDay(b);
            b = Reload(b);
            Economy.Audit(b);
            Check(b.RelatedBefore(sale, 3).Contains(finish) && !b.Lots.ContainsKey(key) && !b.Lots.ContainsKey(body)
                && r.Verified && r.Cash == 98 && r.Assets == 98 && r.Inventory == 0 && r.Profit == -2 &&
                r.Operating == -12 && r.Investing == 10 && r.BridgeCheck == 0 && r.Production == 12 &&
                new Report(b, 1, 1).Inventory == 12 && new Report(b, 2, 2).BridgeCheck == 0,
                "sale across reload keeps prior WIP, links production and leaves no residual asset");

            b = Start();
            machine = RunningRecycler();
            var box = Stock.Add("box", 1, 20, 8);
            Buy(box, 10);
            machine.MoveTo(box.children);
            SellRecycler(box, 60);
            voucher = b.Journal.Last();
            r = CloseRecyclerDay(b);
            Check(r.Verified && r.Profit == -2 && r.Revenue == 20 && r.Cost == 10 && voucher.SaleGross == 10 &&
                r.Investing == 0 && r.Operating == -2 && r.BridgeCheck == 0 && b.Lots.Count == 0,
                "a bundled recycler adds no extra sales weight for its unfinished work");

            b = Start();
            machine = RunningRecycler(0);
            SellRecycler(machine, 0);
            sale = b.Journal.Count - 1;
            Sale(machine, 0);
            Check(b.Journal.Count == sale + 1 && b.Lots.Count == 0 && !b.Journal[sale].Missing &&
                Book.Mentions(b.Journal[sale], key) && b.RelatedBefore(sale, 3).Contains(sale - 1),
                "zero proceeds and known free progress leave traceable evidence exactly once");
            machine.MoveTo(Stock);
            Buy(machine, 4);
            SellRecycler(machine, 0);
            r = CloseRecyclerDay(b);
            Check(r.Profit == -44 && r.Verified && r.BridgeCheck == 0 && b.Lots.Count == 0,
                "a reacquired recycler may be surrendered a second time without reviving old work");
        }

        static void RecyclerUse()
        {
            var b = Start();
            var machine = RunningRecycler();
            string key = Book.RecyclingPrefix + Economy.Key(machine);
            var trash = EmporiumEntry.Instance.trashcan = new GameInventory().Add("trashcan");
            machine.MoveTo(trash.children);
            object[] args = { null };
            Call(typeof(Economy), "Trash", "Prefix", args);
            Call(typeof(Economy), "Trash", "Postfix", args);
            Check(b.Lots[key].Net == 12, "a recycler kept in the bin has no disposal");
            Call(typeof(Economy), "Trash", "Prefix", args);
            machine.Destroy();
            Call(typeof(Economy), "Trash", "Postfix", args);
            var r = CloseRecyclerDay(b);
            Check(r.Verified && r.Profit == -52 && r.Activity[A.Loss] == 52 && r.NonCash == 40 &&
                r.BridgeCheck == 0 && b.Lots.Count == 0,
                "confirmed destruction writes off both machine and progress without another payment");

            b = Start();
            machine = RunningRecycler();
            Client.identifier = "businessPermitOfficial";
            SellRecycler(machine, 0);
            r = CloseRecyclerDay(b);
            Check(r.Verified && r.Activity[A.Expense] == 52 && r.Activity[A.Loss] == 0 && r.BridgeCheck == 0,
                "verified in-kind expense releases the recycler's unfinished cost");

            b = Start();
            machine = RunningRecycler();
            b.Use("confirmed.owner.gift", Economy.Describe(machine), A.Draw);
            machine.MoveTo(null);
            r = CloseRecyclerDay(b);
            Check(r.Verified && r.Profit == 0 && r.Activity[A.Draw] == 52 && r.BridgeCheck == 0,
                "an identified owner gift keeps its classification and releases progress");

            b = Start();
            machine = RunningRecycler();
            Barter(() =>
            {
                machine.MoveTo(null);
                Stock.Add("incoming");
                Client.isBusinessComplete = true;
            }, free: false);
            var exchange = b.Journal.Single(e => e.Id.StartsWith("barter.out#", StringComparison.Ordinal));
            r = CloseRecyclerDay(b);
            Check(r.Verified && r.Profit == 0 && b.Lots["pool/incoming"].Net == 52 && b.Lots.Count == 1 &&
                exchange.InternalCost == 12 && Book.Mentions(exchange, key) && r.Production == 12 &&
                r.Cash == 48 && r.BridgeCheck == 0, "barter carries the entire machine basis into received stock");
        }

        static void RecyclerReview()
        {
            var b = Start();
            var machine = RunningRecycler();
            string body = Economy.Key(machine), key = Book.RecyclingPrefix + body;
            // An older adapter had no physical progress reading on the sold part.
            Store.playerCash += 50;
            b.Sell("historical.sale", 50, new Part(body, "recycler", 1, 40, A.Equipment));
            machine.MoveTo(null);
            b.Close(1, Store.playerCash);
            b = Reload(b);
            int oldCount = b.Journal.Count;
            Economy.Audit(b);
            Economy.Audit(b);
            var correction = b.Journal.Last();
            Check(b.Journal.Count == oldCount + 1 && correction.Id.StartsWith("recycle.orphan#", StringComparison.Ordinal)
                && correction.Day == 2 && correction.Missing && Book.Mentions(correction, body) &&
                Book.Mentions(correction, key) && b.Balance(A.Suspense) == 12 && b.Lots.Count == 0,
                "old sale with stranded work posts one current review linked to the machine and batch");
            b.Close(2, Store.playerCash);
            b = Reload(b);
            Economy.Audit(b);
            var old = new Report(b, 1, 1);
            var now = new Report(b, 2, 2);
            Check(b.Journal.Count == oldCount + 2 && old.Verified && old.Profit == 10 && old.Inventory == 12 &&
                !now.Verified && now.Profit == 0 && now.Inventory == 0 && now.Cash == 98,
                "review leaves the old close unchanged and invents neither a second sale nor a current loss");

            b = Start();
            machine = RunningRecycler();
            machine.MoveTo(null);
            Economy.Audit(b);
            Check(b.Balance(A.Suspense) == 52 && b.Lots.Count == 0 && b.Balance(A.Other) == 0 &&
                b.Balance(A.Loss) == 0, "unobserved removal sends body and remaining work to suspense");

            b = Start();
            machine = RunningRecycler();
            machine.progress = 9000;
            SellRecycler(machine, 50);
            var sale = b.Journal.Last();
            Check(sale.Missing && b.Balance(A.Suspense) == 12 && b.Balance(A.Other) == -10 &&
                b.Cash == 98 && b.Lots.Count == 0, "sale with mismatched progress preserves proceeds and flags basis");

            b = Start();
            machine = RunningRecycler();
            machine.progress = 0;
            Economy.Audit(b);
            Check(b.Lots[body].Net == 40 && b.Balance(A.Suspense) == 12 && !b.Lots.ContainsKey(key),
                "reset progress cannot be reused by a future batch");

            b = Start();
            machine = RunningRecycler();
            var copy = Stock.Add("recycler", 1, 40, machine.uniqueId);
            copy.machine = true;
            copy.tags[RecyclerHelper.RECYCLER_TAG] = 1;
            copy.progress = 5000;
            Buy(copy, 5);
            SellRecycler(machine, 50);
            Economy.Audit(b);
            Check(b.Lots[body].Qty == 1 && b.Balance(A.Suspense) == 12 && !b.Lots.ContainsKey(key),
                "two machines sharing an identifier cannot claim the same work");

            b = Start();
            machine = RunningRecycler(0);
            machine.modifiedState.dict[RecyclerHelper.PROGRESS_INT_PREFIX + "invalid"] = new TagState(-1);
            var r = CloseRecyclerDay(b);
            Check(!r.Verified && r.Missing && r.End[A.Suspense] == 0 && !b.Lots.ContainsKey(key),
                "unreadable progress with a zero basis still needs review");

            b = Start();
            machine = RunningRecycler(id: -2);
            Check(!b.Lots.ContainsKey(Book.RecyclingPrefix + Economy.Key(machine)) &&
                b.Journal.Last().Kind == Kind.Issue, "a recycled fixture number cannot anchor a future batch");
        }

        static void RecyclerValuation()
        {
            var b = Start();
            var machine = RunningRecycler();
            for (int day = 1; day <= 14; day++)
            {
                if (day == 8) SellRecycler(machine, 50);
                var regular = Stock.Add("daily", 1, 5);
                Buy(regular, 5);
                Store.playerCash += 20;
                b.Sell("ordinary/" + day, 20, Economy.Describe(regular));
                regular.MoveTo(null);
                CloseRecyclerDay(b);
            }
            b = Reload(b);
            var estimate = Dcf.AtClose(b, b.Journal.Last());
            var full = new Report(b, 1, 14);
            Check(estimate?.Equity != null && estimate.Cases[1].Margin == .75m &&
                estimate.Cases[1].Reinvestment == 40m / 280 && full.Verified && full.BridgeCheck == 0 &&
                full.Profit == 208 && full.Operating == 198 && full.Investing == 10 &&
                new Report(b, 1, 7).BridgeCheck == 0 && new Report(b, 8, 14).BridgeCheck == 0,
                "weekly cash bridges and saved DCF stay consistent across a mid-sample recycler disposal");
        }

        static void RecyclerDisposals()
        {
            RecyclerOverflow();
            RecyclerSale();
            RecyclerUse();
            RecyclerReview();
            RecyclerValuation();
        }
    }
}
