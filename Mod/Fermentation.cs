using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;

namespace ProbablyAccountant
{
    // Capture actual stock transitions. A preview, invalid recipe, reusable
    // culture, failed pour or foreign bottle cannot consume owner inventory.
    internal static class Fermentation
    {
        // ReadTagInt also returns zero for an absent tag. Only an explicitly
        // initialized state proves a bottle is idle.
        static int Stage(GameItem item) => item != null && item.IsTag(WineHelper.WINE_CONTAINER_TAG)
            && item.IsTag(WineHelper.WINE_CONTAINER_STATE)
            ? item.ReadTagInt(WineHelper.WINE_CONTAINER_STATE) : -1;
        static bool Single(GameItem bottle) => bottle.uniqueId > 0 && bottle.mayStackItemFunc == null
            && Economy.Quantity(bottle) == 1;
        internal static bool InProgress(GameItem item) => Stage(item) == 1 && Single(item);

        // The physical quantity is unchanged when a bottle is emptied. A
        // previous build could therefore leave the old batch on this key.
        internal static void Review(Book b, GameItem item, Part body)
        {
            int stage = Stage(item);
            if ((stage != 0 && stage != 2) || !Single(item) || !GeneralHelper.IsItemEffectivelyOwned(item)
                || Economy.Key(item) != body.Key) return;
            ReviewPrior(b, body, stage == 2);
        }

        static void ReviewPrior(Book b, Part body, bool finished = false)
        {
            if (b.Lots.TryGetValue(body.Key, out var prior) && prior.Account == A.Wip
                && !b.ReleaseBottle(b.Id("wine.check"), body, false, finished))
                b.Issue(b.Id("wine.check"), body.Key);
        }

        sealed class Change
        {
            internal Book Owner;
            internal Part Body;
            internal GameInventory Origin;
            internal int Water;
            internal LiquidTransfer.Change Liquid;
            internal Improvement Upgrade;
            internal bool Done;
            internal readonly Dictionary<GameItem, Part> Before = new Dictionary<GameItem, Part>();

            internal bool Confirm(Book b, GameItem bottle)
            {
                if (Owner != b || Done) return false;
                Done = true;
                if (Single(bottle) && GeneralHelper.IsItemEffectivelyOwned(bottle)
                    && Economy.Key(bottle) == Body.Key) return true;
                b.Issue(b.Id("wine.check"), Body.Key);
                return false;
            }
        }

        static Change Capture(GameItem bottle, int expected)
        {
            if (Stage(bottle) != expected || !Single(bottle)
                || !GeneralHelper.IsItemEffectivelyOwned(bottle)) return null;
            return new Change { Owner = Main.Current, Body = Economy.Describe(bottle) };
        }

        static bool Gone(GameItem item) => item.parentInventory == null &&
            (!(item is GameItemElement element) || element.IsDestroyed());

        [HarmonyPatch(typeof(WineHelper), nameof(WineHelper.PourRationIntoBottle))]
        static class Fill
        {
            static void Prefix(GameItem __0, GameItem __1, out Change __state) =>
                __state = Economy.Capture("wine.water", () =>
                {
                    var s = Capture(__0, 0);
                    if (s == null || __1 == null || !WineHelper.IsWaterRation(__1)
                        || !GeneralHelper.IsItemEffectivelyOwned(__1)) return null;
                    s.Water = WaterHelper.GetCurrentCapacityUL(__0);
                    s.Before[__1] = Economy.Describe(__1);
                    return s;
                });

            static void Postfix(GameItem __0, GameItem __1, Change __state) => Economy.Observe("wine.water", b =>
            {
                if (__state == null || !__state.Confirm(b, __0)) return;
                bool used = Gone(__1);
                bool added = WaterHelper.GetCurrentCapacityUL(__0) > __state.Water;
                if (!used && !added) return;
                if (used && added && Stage(__0) == 0) ReviewPrior(b, __state.Body);
                if (!used || !added || Stage(__0) != 0 || !__state.Before.TryGetValue(__1, out var ration)
                    || !b.BottleInputs(b.Id("wine.water"), __state.Body, new[] { ration }, false,
                        emptyBottle: __state.Water == 0))
                    b.Issue(b.Id("wine.check"), __state.Body.Key);
            });
        }

        [HarmonyPatch(typeof(WineHelper), nameof(WineHelper.StartFermentation))]
        static class Start
        {
            static void Prefix(GameItem __0, out Change __state) =>
                __state = Economy.Capture("wine.start", () =>
                {
                    var s = Capture(__0, 0);
                    if (s == null) return null;
                    foreach (var item in __0.FindAllChildItems().Where(i => i != null && i != __0))
                        if (GeneralHelper.IsItemEffectivelyOwned(item) && !item.IsTag(WineHelper.WINE_YEAST_REUSABLE_TAG))
                            s.Before[item] = Economy.Describe(item);
                    return s;
                });

            static void Postfix(GameItem __0, Change __state) => Economy.Observe("wine.start", b =>
            {
                if (__state == null || Stage(__0) != 1 || !__state.Confirm(b, __0)) return;
                var used = __state.Before.Where(kv => Gone(kv.Key)).Select(kv => kv.Value).ToArray();
                bool partial = used.Length == 0 || used.Length != __state.Before.Count;
                ReviewPrior(b, __state.Body);
                if (!b.BottleInputs(b.Id("wine.start"), __state.Body, used, true, partial))
                    b.Issue(b.Id("wine.check"), __state.Body.Key);
            });
        }

        // WineHelper's drain callback bypasses EmptyWineBottle. The same
        // reset also serves drinking and pouring into another container.
        [HarmonyPatch(typeof(GameItem), nameof(GameItem.Target), new[] { typeof(GameItem) })]
        static class Drain
        {
            static bool Present(GameItem item) => item.parentInventory?.childItems.Contains(item) == true
                && item.unitCount == 1 && !(item is GameItemElement e && e.IsDestroyed());

            static void Prefix(GameItem __instance, GameItem __0, out Change __state)
            {
                var upgrade = Economy.Capture("upgrade.check", () => Improvement.Begin(__instance, __0));
                if (upgrade != null) { __state = new Change { Upgrade = upgrade }; return; }
                __state = Economy.Capture("liquid.check", () =>
                {
                    var liquid = LiquidTransfer.BeforeTarget(__instance, __0);
                    if (liquid != null) return new Change { Liquid = liquid };
                    if (__0?.identifier != "drain") return null;
                    int stage = Stage(__instance);
                    if ((stage != 1 && stage != 2) || !Present(__instance)) return null;
                    var s = Capture(__instance, stage);
                    if (s != null) s.Origin = __instance.parentInventory;
                    return s;
                });
            }

            static void Postfix(GameItem __instance, GameItem __0, Change __state)
            {
                if (__state == null) return;
                if (__state.Upgrade != null)
                {
                    __state.Upgrade.End(__instance, __0);
                    return;
                }
                if (__state.Liquid != null)
                {
                    LiquidTransfer.End(__instance, __0, __state.Liquid);
                    return;
                }
                Economy.Observe("wine.discard", b =>
                {
                    if (Stage(__instance) != 0 || !__state.Confirm(b, __instance)) return;
                    if (__0?.identifier != "drain" || __instance.parentInventory != __state.Origin
                        || !Present(__instance) || WaterHelper.GetCurrentCapacityUL(__instance) != 0)
                    {
                        b.Issue(b.Id("wine.check"), __state.Body.Key);
                        return;
                    }
                    var empty = Economy.Describe(__instance);
                    string id = b.Id("wine.discard");
                    bool recorded = __state.Body.Account == A.Wip
                        ? b.ReleaseBottle(id, empty, true)
                        : b.Drink(id, __state.Body, empty, true);
                    if (!recorded) b.Issue(b.Id("wine.check"), empty.Key);
                });
            }
        }

        // The vanilla game changes the name without changing the bottle
        // ID. The optional product key is independent of the cost posting.
        static string Product(GameItem item)
        {
            try
            {
                if(item.identifier!="wine_bottle" || string.IsNullOrEmpty(item.name)) return "";
                string kind=item.IsTag(WineHelper.WINE_COUNTERFEIT_TAG)?"gloomberry":"bloomberry";
                string name=LocHelper.GetLocalizedItem("item_wine_"+kind+"_name",Array.Empty<object>());
                if(item.name==name) return "/"+kind;
            }
            catch(Exception) { }
            return "";
        }

        [HarmonyPatch(typeof(WineHelper), nameof(WineHelper.FinishFermentation))]
        static class Finish
        {
            static void Prefix(GameItem __0, out Change __state) =>
                __state = Economy.Capture("wine.finish", () => Capture(__0, 1));

            static void Postfix(GameItem __0, Change __state) => Economy.Observe("wine.finish", b =>
            {
                if (__state == null || Stage(__0) != 2 || !__state.Confirm(b, __0)) return;
                var output = Economy.Describe(__0);
                if (b.Lots.TryGetValue(output.Key, out var lot) &&
                    (lot.Account != A.Wip || lot.Qty != 1 || lot.Type != output.Type))
                {
                    // A pre-upgrade fermenting bottle may still carry a goods
                    // balance. Do not add a second unit or overwrite that cost.
                    b.Issue(b.Id("wine.check"), output.Key);
                    return;
                }
                b.Finish(b.Id("wine.finish")+Product(__0), output.Key, output);
            });
        }

        // Deliberately emptying spoiled wine differs from consuming a drink.
        // Observe the action itself, never the reset shared by both paths.
        [HarmonyPatch(typeof(WineHelper), nameof(WineHelper.EmptyWineBottle))]
        static class Discard
        {
            static void Prefix(GameItem __0, out Change __state) =>
                __state = Economy.Capture("wine.discard", () => Capture(__0, 2));

            static void Postfix(GameItem __0, Change __state) => Economy.Observe("wine.discard", b =>
            {
                if (__state == null || Stage(__0) != 0 || !__state.Confirm(b, __0)) return;
                if (!b.Drink(b.Id("wine.discard"), __state.Body, Economy.Describe(__0), true))
                    b.Issue(b.Id("wine.check"), __state.Body.Key);
            });
        }
    }
}
