using System.Linq;

namespace ProbablyAccountant
{
    static partial class AdapterTests
    {
        static GameItem DisposableCell(int units)
        {
            // The double reads quantity from the tag and nominal stored
            // value from charge. Its unitValue includes the whole BASE.
            int value = units * 33 / 100;
            var cell = Stock.Add("energy_credit_dis", 1, 1 + value, 810);
            cell.tags[PowerHelper.POWER_SOURCE_ITEM_TAG] = 1;
            cell.tags[PowerHelper.POWER_SOURCE_ITEM_ENERGY] = units;
            cell.charge = value;
            return cell;
        }

        static void StoredEnergyChart()
        {
            var run = new ManualRun(20);
            var b = run.Book;
            var battery = DisposableCell(4);
            battery.MoveTo(run.Body.children);
            b.Buy("cell", 8, Economy.Components(battery).ToArray());
            Store.playerCash -= 8;
            run.Consume(("wire", 1));
            run.Unit("wire", 4);
            run.End();
            Economy.Audit(b);
            b.Close(1, Store.playerCash);
            var salvaged = new Report(Reload(b), 1, 1);

            b = Start();
            battery = DisposableCell(4);
            b.Buy("cell", 8, Economy.Components(battery).ToArray());
            Store.playerCash -= 8;
            Call(typeof(Economy), "Sale", "Postfix", battery, 0,
                new StoreClient { identifier = "businessPermitOfficial" });
            battery.Destroy();
            Economy.Audit(b);
            b.Close(1, Store.playerCash);
            var delivered = new Report(Reload(b), 1, 1);
            Check(salvaged.Verified && salvaged.Production == 28 && salvaged.Inventory == 28 &&
                delivered.Verified && delivered.Expenses == 8 && delivered.Inventory == 0 &&
                salvaged.Power == 0 && delivered.Power == 0,
                $"battery contents transferred without a draw, dismantled power {salvaged.Power}, permit power {delivered.Power}");
        }

        static void EnergyCounts()
        {
            foreach(int units in new[]{2,12})
            {
                var b=Start();
                var cell=DisposableCell(units);
                string shell=Economy.Key(cell), power="power/"+shell;
                Economy.Audit(b);
                int count=b.Journal.Count;
                b=Reload(b);
                Economy.Audit(b);
                var entry=b.Journal.Single(e=>e.Counted==CountNote.Stored);
                Check(count==b.Journal.Count && !entry.ReviewMissing && entry.Estimated &&
                    b.Lots[power].Qty==units && !b.Lots[power].Missing && b.Lots[power].Net==cell.charge &&
                    b.Lots[shell].Net==1 && b.Balance(A.Suspense)==-cell.unitValue && b.Cash==100,
                    "physical charge measured once with a separate shell, units "+units);
                cell.Destroy();
                Economy.Audit(b);
                Check(b.Lots.Count==0 && b.Balance(A.Suspense)==0 &&
                    b.Journal.Count(e=>e.Counted==CountNote.Removal || e.Counted==CountNote.SameItem)==2 &&
                    !b.Journal.Any(e=>e.Id.StartsWith("inventory.reason#") || Reconciliation.Pending(e)),
                    "one removal per component with no redundant warning, units "+units);

                b=Start();
                cell=DisposableCell(units);
                var parts=Economy.Components(cell).ToArray();
                var original=new Part(power,cell.identifier,units+5,1,A.Energy);
                b.Adjust(b.Id("energy.in"),original,null);
                b.BaseReceipt(b.Id("inventory.in"),parts[0],1);
                b.Use(b.Id("power.draw"),new Part(power,cell.identifier,5,1,A.Energy),A.Expense);
                b.Close(1,b.Cash);
                b=Reload(b);
                var oldSeal=b.LastClose(1).Seal;
                Economy.Audit(b);
                count=b.Journal.Count;
                b=Reload(b);
                Economy.Audit(b);
                var valued=b.Journal.Single(e=>e.Counted==CountNote.Repriced);
                Check(count==b.Journal.Count && valued.RelatedVoucher==2 && !valued.ReviewMissing &&
                    b.Lots[power].Qty==units && !b.Lots[power].Missing && b.Lots[power].Estimated &&
                    b.TraceCost(count-1,power)==cell.charge && b.Balance(A.Energy)==cell.charge &&
                    b.LastClose(1).End[A.Energy]==0 && oldSeal.Missing && b.LastClose(1).Seal.Missing &&
                    Reconciliation.Pending(b.Journal[1]) && b.Cash==100,
                    "only the measured remainder gains a basis, prior sealed usage unchanged, units "+units);
            }

            var book=Start();
            var battery=DisposableCell(11);
            var key=Economy.Key(battery);
            var energy=Economy.Components(battery).Last();
            book.Adjust(book.Id("energy.in"),energy,null);
            book.Close(1,book.Cash);
            book.Issue(book.Id("other"),energy.Key);
            Economy.Audit(book);
            Check(book.Lots[energy.Key].Missing && !book.Journal.Any(e=>e.Counted==CountNote.Repriced),
                "unresolved intervening activity prevents carry-forward repricing");
            book=Start();
            battery=DisposableCell(8);
            battery.charge=-1;
            Economy.Audit(book);
            Check(book.Lots["power/"+key].Missing && book.Journal.Any(e=>e.Counted==CountNote.OldEnergy),
                "an unavailable charge value stays unknown");
        }

        static void EnergyValueReplay()
        {
            EnergyCounts();
            StoredEnergyChart();
            for (int units = 1; units <= 4; units++)
            {
                var b = Start();
                var cell = DisposableCell(units);
                var parts = Economy.Components(cell).ToArray();
                int stored = units * 33 / 100;
                b.Finish("unpriced", "absent", parts);
                b = Reload(b);
                var energy = b.Lots[parts[1].Key];
                Check(energy.Qty == units && energy.Net == stored && !energy.Missing && energy.Estimated
                    && b.Balance(A.Goods) == 1 && b.Balance(A.Suspense) == -cell.unitValue
                    && b.Journal.Last().Missing && b.Cash == 100,
                    "unpriced disposable cell retains measured BASE, units " + units);

                b = Start();
                cell = DisposableCell(units);
                Economy.Import(b);
                Check(b.Balance(A.Goods) == 1 && b.Balance(A.Energy) == stored &&
                    b.Lots[parts[1].Key].Qty == units && !b.Lots[parts[1].Key].Missing &&
                    b.Balance(A.Capital) == -100 - cell.unitValue,
                    "opening cell without a purchase uses the same components, units " + units);
            }

            var book = Start();
            var battery = DisposableCell(3);
            string key = Economy.Key(battery), power = "power/" + key;
            var components = Economy.Components(battery).ToArray();
            var unknown = new Part("unknown", "unknown", 2);
            var progress = new Part("progress", "progress", .5m, 15, A.Wip);
            book.Finish("missing", "no-job", unknown, components[1], progress, components[0]);
            Check(book.Lots[unknown.Key].Missing && book.Lots[unknown.Key].Net == 0
                && book.Lots[progress.Key].Missing && book.Lots[progress.Key].Net == 0
                && !book.Lots[power].Missing && book.Lots[power].Net == 0 && !book.Lots[key].Missing
                && book.Balance(A.Suspense) == -1, "missing prices stay distinct from a measured zero");

            book = Start();
            var raw = new Part("raw", "raw");
            book.Buy("paid", 11, raw);
            book.Start("feed", "job", raw);
            book.Finish("made", "job", components[0], components[1], unknown);
            Check(book.Lots[key].Net == 2.75m && book.Lots[power].Net == 2.75m
                && book.Lots[unknown.Key].Net == 5.5m && book.Balance(A.Wip) == 0
                && book.Balance(A.Suspense) == 0 && book.Cash == 89,
                "known cost is conserved with a zero-price charge and unknown co-product");

            book = Start();
            battery = DisposableCell(3);
            battery.tags["BOUGHT_PRICE_TAG"] = 7;
            Economy.Import(book);
            Check(book.Lots[key].Net == 3.5m && book.Lots[power].Net == 3.5m &&
                book.Balance(A.Capital) == -107, "known historical purchase apportioned once");
            book = Start();
            book.Buy("bought", 7, components);
            book.Sell("sold", 9, components);
            Check(book.Lots.Count == 0 && book.Balance(A.Cost) == 7 && book.Balance(A.Sales) == -9
                && book.Cash == 102, "battery purchase and sale conserve actual checkout totals");
        }
    }
}
