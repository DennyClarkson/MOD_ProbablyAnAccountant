using System;
using System.Collections.Generic;
using System.Linq;

namespace ProbablyAccountant
{
    partial class PlayerStore
    {
        internal int currentUniqueId;
        internal readonly HealthData healthData = new HealthData();
    }
    partial class GameItem
    {
        internal class Window { internal GameInventory child; }
        internal Window contentWindow => new Window { child = children };
    }
    static partial class WineHelper
    {
        internal const string WINE_CONTAINER_TAG = "wine", WINE_CONTAINER_STATE = "state";
    }
    static class FoodItemDirectory { internal const string RED_IMP_BEER_TAG = "beer"; }
    static class ConsumableHelper { internal const string ALCOHOL_VALUE = "strength"; }
    static partial class HiddenStashHelper
    {
        internal const string LOOTED_TAG = "looted", LOOT_CELL_ID = "battery",
            LOOT_FOOD_ID = "snack", LOOT_WATER_ID = "water";
        internal static bool IsStash(GameItem item) => item.identifier == "stash";
    }

    // Unrelated dialogue hooks only need these signatures.
    class Dialogue
    {
        internal Dialogue nextDialogue => null;
        internal List<Tuple<string, Dialogue>> choices => null;
        internal Action endAction => null;
        internal bool isEndActionExecuted => false;
        public void ExecuteEndAction() { }
        public void AddChoice() { }
    }
    partial class StoreClient { internal Dialogue mainDialogue => null; }
    class StoreClientListSpec
    {
        public void CreateChemicalFeedbackClient() { }
        internal static float GetRelatedItemMultipler(int level) => 0;
    }
    class SoldItem
    {
        internal int soldPrice => 0;
        internal int itemUniqueId => 0;
        internal string itemId => "";
        internal int feedbackLevel => 0;
    }
    partial class StoreStation
    {
        internal static StoreStation Instance => null;
        internal int dayCounter => 1;
    }

    static partial class AdapterTests
    {
        static void Activate(GameItem item, Action effect)
        {
            object[] args = { item, null };
            Call(typeof(ExtraEconomy), "Activation", "Prefix", args);
            try
            {
                effect();
                Call(typeof(ExtraEconomy), "Activation", "Postfix", args[1]);
            }
            finally { Call(typeof(ExtraEconomy), "Activation", "Finalizer", args[1]); }
        }

        static void OpenStash(GameItem stash, Action fill)
        {
            object[] args = { stash, null };
            Call(typeof(Consumption), "StashLoot", "Prefix", args);
            fill();
            Call(typeof(Consumption), "StashLoot", "Postfix", args);
        }

        static void ConsumptionReplay()
        {
            GameItem New(GameInventory inventory, string type, int value = 1) =>
                inventory.Add(type, value: value, uniqueId: ++Store.currentUniqueId);
            GameItem Full(bool beer)
            {
                var item = New(Stock, beer ? "red_beer" : "wine", 12);
                item.tags[beer ? FoodItemDirectory.RED_IMP_BEER_TAG : WineHelper.WINE_CONTAINER_TAG] = 1;
                item.tags[ConsumableHelper.ALCOHOL_VALUE] = 3;
                if (!beer) item.tags[WineHelper.WINE_CONTAINER_STATE] = 2;
                Buy(item, 9);
                return item;
            }
            void Alcohol() => Call(typeof(ExtraEconomy), "Alcohol", "Postfix", Store.healthData, 3);
            void Reset(GameItem bottle)
            {
                bottle.tags[WineHelper.WINE_CONTAINER_STATE] = 0;
                bottle.tags[ConsumableHelper.ALCOHOL_VALUE] = 0;
                bottle.unitValue = 4;
            }
            const string shell = "empty_beer_bottle";
            var b = Start();
            var beer = Full(true);
            var old = New(Stock, shell, 4);
            Buy(old, 2);
            var spill = EmporiumEntry.Instance.afterHours;
            Activate(beer, () => { Alcohol(); beer.MoveTo(null); New(spill, shell, 4); });
            Economy.Audit(b);
            Check(b.Balance(A.Draw) == 6 && b.Lots[Economy.Key(spill.childItems.Single())].Net == 3
                && b.Lots[Economy.Key(old)].Net == 2 && b.Journal.Last().Kind == Kind.Use
                && b.Balance(A.Suspense) == 0, "expelled beer, one new bottle across inventory roots");

            foreach (var scenario in new[] { "unplaced", "two new", "move old", "move beer", "no effect", "nested" })
            {
                b = Start();
                beer = Full(true);
                old = New(Stock, shell, 4);
                Activate(beer, () =>
                {
                    if (scenario == "nested") Activate(old, Alcohol);
                    else if (scenario != "no effect") Alcohol();
                    beer.MoveTo(scenario == "move beer" ? EmporiumEntry.Instance.hidden : null);
                    if (scenario == "move old") old.MoveTo(EmporiumEntry.Instance.hidden);
                    else if (scenario == "unplaced") New(Stock, shell, 4).Destroy();
                    else New(Stock, shell, 4);
                    if (scenario == "two new") New(Stock, shell, 4);
                });
                Check(b.Balance(A.Draw) == 0 && b.Lots.Single().Value.Net == 9,
                    "reject ambiguous beer consumption: " + scenario);
            }
            b = Start();
            var wine = Full(false);
            Activate(wine, Alcohol);
            Check(b.Balance(A.Draw) == 0 && b.Journal.Last().Kind == Kind.Issue,
                "alcohol effect without bottle reset");
            Activate(wine, () => { Alcohol(); Reset(wine); });
            Activate(wine, () => { });
            Check(b.Balance(A.Draw) == 6 && b.Lots[Economy.Key(wine)].Net == 3
                && b.Journal.Count(e => e.Kind == Kind.Use) == 1, "same wine bottle remains once");
            wine = Full(false);
            Activate(wine, () => Reset(wine));
            Check(b.Lots[Economy.Key(wine)].Net == 9, "pouring wine creates no drawing");
            var ordinary = New(Stock, "ordinary");
            Buy(ordinary, 5);
            Activate(ordinary, () => { Alcohol(); ordinary.Destroy(); });
            Check(b.Balance(A.Draw) == 11, "single-use personal consumption still posts");

            b = Start();
            var stash = New(EmporiumEntry.Instance.offsite, "stash");
            b.Gift("discovered", Economy.Describe(stash));
            var inside = stash.children;
            Buy(New(inside, "snack"), 7);
            int count = b.Journal.Count;
            OpenStash(stash, () => { });
            Check(b.Journal.Count == count, "unrepaired stash");
            GameItem cell = null;
            OpenStash(stash, () =>
            {
                stash.tags[HiddenStashHelper.LOOTED_TAG] = 1;
                cell = New(inside, "battery");
                cell.charge = 11;
                New(inside, "snack");
                New(inside, "water").Destroy();
            });
            OpenStash(stash, () => { });
            Economy.Audit(b);
            Check(b.Journal.Count == count + 2 && b.Lots.Count == 5 && b.Balance(A.Goods) == 7
                && b.Lots["power/" + Economy.Key(cell)].Qty == 11 && b.Balance(A.Energy) == 0
                && b.Lots.Values.All(l => !l.Missing && !l.Estimated),
                "first open includes only new placed items and stored energy");
            b = Start();
            stash = New(Stock, "stash");
            OpenStash(stash, () =>
            {
                stash.tags[HiddenStashHelper.LOOTED_TAG] = 1;
                New(stash.children, "snack").Destroy();
            });
            Check(b.Lots.Count == 0, "full stash creates no receipt");
            b = Start();
            stash = New(Stock, "stash");
            OpenStash(stash, () =>
            {
                stash.tags[HiddenStashHelper.LOOTED_TAG] = 1;
                Buy(New(stash.children, "snack"), 4);
                New(stash.children, "unknown");
            });
            Check(b.Lots.Single().Value.Net == 4 && !b.Journal.Any(e => e.Kind == Kind.Gift),
                "unknown and already posted items are not gifted again");
        }
    }
}
