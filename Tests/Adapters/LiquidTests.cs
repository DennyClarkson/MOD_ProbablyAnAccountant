using System;
using System.Linq;

namespace ProbablyAccountant
{
    static partial class WineHelper
    {
        internal const int WINE_BOTTLE_CAPACITY_ML = 750;
    }
    static partial class WaterHelper
    {
        internal const string LIQUID_CONTAINER_TAG = "liquid";
        internal static GameItem GetFilterItem(GameItem target) =>
            target.FindAllChildItems().FirstOrDefault(i => i.identifier == "filter");
        public static void TransferLiquid(GameItem source, GameItem target) { }
    }

    static partial class AdapterTests
    {
        static void LiquidReplay()
        {
            var drain = new GameItem { identifier = "drain" };
            var tap = new GameItem { identifier = "faucet" };
            void Run(string hook, GameItem from, GameItem to, Action use)
            {
                object[] args = { from, to, null };
                var host = hook == "Target" ? typeof(Fermentation) : typeof(LiquidTransfer);
                if (hook == "Target") hook = "Drain";
                Call(host, hook, "Prefix", args);
                use();
                Call(host, hook, "Postfix", args);
                Call(host, hook, "Postfix", args);
            }
            GameItem Vessel(int id, int volume, int unit, int cost)
            {
                var item = Stock.Add("water_jug", 1, unit, id);
                item.containerPrice = 10;
                item.volume = volume;
                item.tags[WaterHelper.LIQUID_CONTAINER_TAG] = 1;
                Buy(item, cost);
                return item;
            }
            var b = Start();
            var wine = WineBottle();
            string key = Economy.Key(wine);
            wine.tags[WaterHelper.LIQUID_CONTAINER_TAG] = 1;
            Buy(wine, 10);
            void Fill()
            {
                var ration = Stock.Add("water_ration", 1, 4);
                Buy(ration, 4);
                BottleAction(wine, "Fill", () => { wine.volume += 750000; ration.Destroy(); }, ration);
            }
            Fill();
            b = Reload(b);
            int before = b.Journal.Count;
            Run("Target", wine, drain, () => { });
            Check(b.Journal.Count == before, "unchanged water level cannot prove a drain");
            Run("Target", wine, drain, () => wine.volume = 0);
            Check(b.Journal.Count == before + 1 && b.Balance(A.Loss) == 4 && b.Lots[key].Net == 10
                && b.BottleAt(key, before) == BottleStage.Empty && !b.Journal.Last().Estimated,
                "pre-fermentation drain consumes only paid ration after reload");
            Fill();
            var jug = Vessel(100, 0, 0, 8);
            var jk = Economy.Key(jug);
            Run("Move", wine, jug, () => { wine.volume = 375000; jug.volume = 375000; jug.unitValue = 15; });
            Check(b.Lots[key].Net == 12 && b.Lots[jk].Net == 10 && b.Journal.Last().InternalCost == 2
                && b.Journal.Last().Lines.Count == 0 && b.TraceCost(b.Journal.Count - 1, jk) == 2
                && b.BottleAt(key, b.Journal.Count - 1) == BottleStage.Filled,
                "partial water pour retains bottle and transfers only liquid cost");
            b = Reload(b);
            Run("Move", jug, wine, () => { wine.volume += jug.volume; jug.volume = 0; jug.unitValue = 0; });
            Check(b.Lots[key].Net == 14 && b.Lots[jk].Net == 8, "round trip preserves both shells after reload");
            Run("Target", jug, tap, () => { jug.volume = 500000; jug.unitValue = 20; });
            Run("Target", jug, drain, () => { jug.volume = 0; jug.unitValue = 0; });
            Check(b.Lots[jk].Net == 8 && b.Balance(A.Loss) == 4, "free tap water adds no loss or gain");
            var fruit = wine.children.Add("berry");
            Buy(fruit, 6);
            BottleAction(wine, "Start", () => { wine.tags[WineHelper.WINE_CONTAINER_STATE] = 1;
                wine.volume = 0; fruit.Destroy(); });
            var prior = Storage.Encode(b, null, null);
            void Reset()
            {
                wine.tags[WineHelper.WINE_CONTAINER_STATE] = 0;
                wine.unitValue = 10;
            }
            BottleAction(wine, "Drain", Reset, drain);
            Check(b.Lots[key].Net == 10 && b.Balance(A.Loss) == 14,
                "fermenting drain separates transferred water from original bottle");
            b = Main.Current = Storage.Decode(prior, b.Run, null);
            wine.tags[WineHelper.WINE_CONTAINER_STATE] = 1;
            BottleAction(wine, "Finish", () => { wine.tags[WineHelper.WINE_CONTAINER_STATE] = 2;
                wine.unitValue = 100; });
            Run("Target", wine, jug, () => { Reset(); jug.volume = 750000; jug.unitValue = 30; });
            Check(b.Lots[key].Net == 2 && b.Lots[jk].Net == 26 && b.Balance(A.Loss) == 4
                && b.Balance(A.Draw) == 0 && b.BottleAt(key, b.Journal.Count - 1) == BottleStage.Empty,
                "finished wine transfers 18 to recipient and retains 2 in shell");
            b = Reload(b);
            Run("Target", jug, drain, () => { jug.volume = 0; jug.unitValue = 0; });
            Check(b.Lots[jk].Net == 8 && b.Balance(A.Loss) == 22, "wine value survives in a water jug");
            b.Close(1, Store.playerCash);
            Check(new Report(b, 1, 1).Verified && new Report(b, 1, 1).BridgeCheck == 0,
                "liquid moves and losses reconcile cash and profit");
            b = Start();
            var src = Vessel(101, 1000000, 40, 25);
            var dst = Vessel(102, 0, 0, 12);
            var sk = Economy.Key(src);
            var dk = Economy.Key(dst);
            Run("Move", src, dst, () => { src.volume -= 500000; src.unitValue = 20; dst.volume = 500000; dst.unitValue = 20; });
            Check(b.Lots[sk].Net == 15 && b.Lots[dk].Net == 22 && b.Journal.Last().Estimated,
                "purchased mixed-cost bottle allocates actual basis by BASE then volume");
            Run("Target", dst, tap, () => { dst.volume += 500000; dst.unitValue = 40; });
            Run("Move", dst, src, () => { dst.volume -= 500000; src.volume += 500000; dst.unitValue = 20; src.unitValue = 40; });
            Check(b.Lots[sk].Net == 20 && b.Lots[dk].Net == 17, "tap top-up dilutes only evidenced contents");
            Run("Move", dst, src, () => { dst.volume -= 250000; src.volume += 200000; });
            Check(b.Journal.Last().Kind == Kind.Issue && b.Lots[sk].Net == 20 && b.Lots[dk].Net == 17,
                "unbalanced pour cannot reprice stock");
            before = b.Journal.Count;
            Run("Move", dst, src, () => { dst.volume = 0; b = Reload(b); });
            Check(b.Journal.Count == before, "replacement ledger ignores in-flight liquid transfer");

            b = Start();
            src = Vessel(101, 500000, 40, 25);
            dst = Vessel(102, 500000, 10, 12);
            Run("Target", src, tap, () => { src.volume = 1000000; src.unitValue = 80; });
            b = Reload(b);
            Run("Move", src, dst, () => { src.volume = 500000; src.unitValue = 40;
                dst.volume = 1000000; dst.unitValue = 50; });
            Check(b.Lots[sk].Cost == 15 && b.Lots[dk].Cost == 22,
                "first tap fixes the purchased split before dilution and a mixed pour");
            b = Reload(b);
            Run("Target", dst, drain, () => { dst.volume = 0; dst.unitValue = 0; });
            Check(b.Lots[dk].Cost == 6 && b.Balance(A.Loss) == 16,
                "existing contents of a mixed target keep their own pre-transfer basis");

            b = Start();
            src = Vessel(101, 1000000, 40, 25);
            dst = Vessel(102, 0, 0, 12);
            b.Nrv[sk] = 20;
            b.Nrv[dk] = 12;
            b.Close(1, Store.playerCash, true);
            Run("Move", src, dst, () => { src.volume = 0; src.unitValue = 0; dst.volume = 1000000; dst.unitValue = 40; });
            Check(b.Lots[sk].Cost == 5 && b.Lots[sk].Reserve == 1 && b.Lots[dk].Cost == 32
                && b.Lots[dk].Reserve == 4 && b.Journal.Last().InternalCost == 16,
                "impaired water carries allowance and preserves gross ceiling");
            b.Nrv[sk] = b.Nrv[dk] = 100;
            b.Close(2, Store.playerCash, true);
            Check(b.Balance(A.Loss) == 0 && b.Balance(A.Goods) == 37,
                "transferred allowance reverses at its original cost ceiling");
            b = Start();
            src = Vessel(101, 1000000, 40, 25);
            dst = Vessel(102, 0, 0, 12);
            dst.children.Add("filter");
            Run("Move", src, dst, () => { src.volume = 0; dst.volume = 1000000; });
            Check(b.Journal.Last().Kind == Kind.Issue && b.Lots[sk].Net == 25 && b.Lots[dk].Net == 12,
                "filtered transfer with unpriced filter use remains unresolved");
            b = Start();
            var vendor = Install(true);
            var slot = new GameSlotInventory { parent = vendor };
            src = Vessel(101, 0, 0, 9);
            src.MoveTo(slot);
            Run("Target", src, tap, () => { src.volume = 1000000; src.unitValue = 40; });
            object[] sale = { slot, vendor, null };
            Call(typeof(ExtraEconomy), "Fountain", "Prefix", sale);
            src.volume = 500000;
            vendor.till = 15;
            Call(typeof(Economy), "Fountain", "Postfix", 15);
            Call(typeof(ExtraEconomy), "Fountain", "Postfix", vendor, sale[2]);
            Check(b.Lots[sk].Net == 9 && b.Balance(A.Cost) == 0 && b.Balance(A.Receivable) == 15,
                "free tap water vending leaves the whole shell and actual till credit");
            b = Start();
            vendor = Install(true);
            slot = new GameSlotInventory { parent = vendor };
            src = Vessel(101, 1000000, 40, 25);
            src.MoveTo(slot);
            sale = new object[] { slot, vendor, null };
            Call(typeof(ExtraEconomy), "Fountain", "Prefix", sale);
            src.volume = 500000;
            src.unitValue = 20;
            vendor.till = 15;
            Call(typeof(Economy), "Fountain", "Postfix", 15);
            Call(typeof(ExtraEconomy), "Fountain", "Postfix", vendor, sale[2]);
            b = Reload(b);
            Run("Target", src, tap, () => { src.volume = 1000000; src.unitValue = 40; });
            Run("Target", src, drain, () => { src.volume = 0; src.unitValue = 0; });
            Check(b.Lots[sk].Cost == 5 && b.Balance(A.Cost) == 10 && b.Balance(A.Loss) == 10,
                "fountain first draw survives refill, drain and reload");
            b = Start();
            var farm = new Farm();
            farm.Bottle.tags[WaterHelper.LIQUID_CONTAINER_TAG] = 1;
            farm.Tick(20);
            b = Reload(b);
            Run("Target", farm.Bottle, tap, () => { farm.Bottle.volume = 100; farm.Bottle.unitValue = 15; });
            farm.Tick(100);
            Check(b.Lots[Economy.Key(farm.Bottle)].Net == 5 && b.Lots[farm.Job].Net == 15,
                "hydroponic first draw preserves the full shell after tap dilution");
            b = Start();
            farm = new Farm();
            farm.Bottle.tags[WaterHelper.LIQUID_CONTAINER_TAG] = 1;
            Run("Target", farm.Bottle, drain, () => { farm.Bottle.volume = 0; farm.Bottle.unitValue = 0; });
            Run("Target", farm.Bottle, tap, () => { farm.Bottle.volume = 100; farm.Bottle.unitValue = 15; });
            farm.Tick(20);
            Check(b.Lots[Economy.Key(farm.Bottle)].Net == 5 && b.Lots[farm.Job].Net == 0 &&
                !b.Lots[farm.Job].Missing, "hydroponics cannot consume shell cost on free refill");
        }
    }
}
