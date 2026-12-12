using System;
using System.Linq;

namespace ProbablyAccountant
{
    static partial class WineHelper
    {
        internal const string WINE_YEAST_REUSABLE_TAG = "reusable";
        internal static bool IsWaterRation(GameItem item) => item.identifier == "water_ration";
        public static void StartFermentation() { }
        public static void FinishFermentation() { }
        public static void PourRationIntoBottle() { }
        public static void EmptyWineBottle() { }
    }

    static partial class AdapterTests
    {
        static GameItem WineBottle(int stage = 0)
        {
            var item = Stock.Add("wine_bottle", 1, 10, 89);
            item.tags[WineHelper.WINE_CONTAINER_TAG] = 1;
            item.tags[WineHelper.WINE_CONTAINER_STATE] = stage;
            return item;
        }

        static void BottleAction(GameItem item, string patch, Action action, GameItem water = null)
        {
            var args = water == null ? new object[] { item, null } : new object[] { item, water, null };
            Call(typeof(Fermentation), patch, "Prefix", args);
            action();
            Call(typeof(Fermentation), patch, "Postfix", args);
            Call(typeof(Fermentation), patch, "Postfix", args);
        }

        static void FermentationReplay()
        {
            const string state = WineHelper.WINE_CONTAINER_STATE;
            var b = Start();
            var bottle = WineBottle();
            string key = Economy.Key(bottle);
            var water = Stock.Add("water_ration", 1, 4, 90);
            Buy(bottle, 10);
            Buy(water, 4);
            BottleAction(bottle, "Fill", () => { }, water);
            Check(b.Journal.Count == 3 && b.Lots.Count == 2, "invalid water action does nothing");
            BottleAction(bottle, "Fill", () => { bottle.volume += 750000; water.Destroy(); }, water);
            Check(b.Lots.Count == 1 && b.Lots[key].Cost == 14 && b.Balance(A.Goods) == 14,
                "ration transferred to same bottle without moving cash");
            var berry = bottle.children.Add("wine_berry", 2, 3);
            var yeast = bottle.children.Add("wine_yeast");
            var culture = bottle.children.Add("culture", 1, 7, 91);
            culture.tags[WineHelper.WINE_YEAST_REUSABLE_TAG] = 1;
            Buy(berry, 6); Buy(yeast, 3); Buy(culture, 7);
            BottleAction(bottle, "Start", () => { });
            Check(b.Balance(A.Wip) == 0 && b.Lots.Count == 4, "wine rejected start");
            BottleAction(bottle, "Start", () => {
                bottle.tags[state] = 1;
                berry.Destroy(); yeast.Destroy(); culture.MoveTo(Stock);
            });
            Economy.Audit(b);
            Check(b.Lots.Count == 2 && b.Lots[key].Account == A.Wip && b.Lots[key].Net == 23
                && b.Balance(A.Goods) == 7 && b.Lots[Economy.Key(culture)].Net == 7 && b.Balance(A.Suspense) == 0,
                "one bottle in progress including consumed materials only");
            b.Close(1, Store.playerCash);
            b = Reload(b);
            var early = Storage.Encode(b, null, null);
            BottleAction(bottle, "Finish", () => { bottle.tags[state] = 2; bottle.unitValue = 100; });
            Economy.Audit(b);
            Check(b.Lots.Count == 2 && b.Lots[key].Net == 23 && b.Lots[key].Qty == 1
                && b.Balance(A.Wip) == 0 && b.Balance(A.Goods) == 30 && b.Cash == 70,
                "wine finish after save keeps cost and ignores market increase");
            b.Close(2, 70);
            var span = new Report(b, 1, 2);
            Check(span.Verified && span.Profit == 0 && span.Production == 23
                && span.BridgeCheck == 0 && span.WorkingChange == 30, "wine closing reconciles costs and cash");
            BottleAction(bottle, "Discard", () => { bottle.tags[state] = 0; bottle.unitValue = 10; });
            Check(b.Lots[key].Net == 2.3m && b.Balance(A.Loss) == 20.7m && b.Balance(A.Draw) == 0,
                "discarded contents are a loss, empty bottle remains");

            b = Main.Current = Storage.Decode(early, b.Run, null);
            bottle.tags[state] = 1;
            b.Sell("early", 30, Economy.Describe(bottle));
            bottle.Destroy();
            Economy.Audit(b);
            Check(b.Lots.Count == 1 && b.Balance(A.Cost) == 23 && b.Balance(A.Wip) == 0
                && b.Balance(A.Suspense) == 0, "selling work in progress consumes same lot");
            b = Main.Current = Storage.Decode(early, b.Run, null);
            Economy.Audit(b);
            Check(b.Balance(A.Wip) == 0 && b.Balance(A.Suspense) == 23 && b.Journal.Last().Missing,
                "lost fermenting bottle cannot silently remain as work in progress");

            b = Start();
            bottle = WineBottle();
            var gift = bottle.children.Add("wine_berry");
            b.Gift("bottle", Economy.Describe(bottle));
            b.Gift("fruit", Economy.Describe(gift));
            BottleAction(bottle, "Start", () => { bottle.tags[state] = 1; gift.Destroy(); });
            BottleAction(bottle, "Finish", () => { bottle.tags[state] = 2; bottle.unitValue = 125; });
            Check(b.Lots[key].Net == 0 && !b.Lots[key].Missing && b.Lots[key].Qty == 1
                && b.Balance(A.Suspense) == 0, "zero-cost wine stays free, no BASE gain");

            b = Start();
            bottle = WineBottle();
            Buy(bottle, 11);
            var missing = bottle.children.Add("unknown");
            BottleAction(bottle, "Start", () => { bottle.tags[state] = 1; missing.Destroy(); });
            BottleAction(bottle, "Finish", () => { bottle.tags[state] = 2; bottle.unitValue = 125; });
            Check(b.Lots[key].Net == 11 && b.Lots[key].Missing && b.Balance(A.Suspense) == 0,
                "uncertain recipe preserves all evidenced costs and marks shortfall");

            b = Start();
            bottle = WineBottle(1);
            Economy.Import(b);
            Check(b.Lots[key].Estimated && b.Lots[key].Account == A.Wip,
                "old physical wine in progress opens once at estimated BASE");
            BottleAction(bottle, "Finish", () => { bottle.tags[state] = 2; bottle.unitValue = 125; });
            Check(b.Lots[key].Estimated && b.Lots[key].Net == 10 && b.Lots[key].Qty == 1,
                "imported work in progress becomes one finished unit");

            b = Start();
            bottle = WineBottle(1);
            BottleAction(bottle, "Finish", () => { bottle.tags[state] = 2; bottle.unitValue = 125; });
            Check(b.Lots[key].Estimated && b.Lots[key].Net == 125 && b.Balance(A.Suspense) == -125
                && b.Journal.Last().Missing, "unmatched completion uses BASE once and remains unresolved");
        }
    }
}
