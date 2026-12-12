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
        static int Stage(GameItem item) => item != null && item.IsTag(WineHelper.WINE_CONTAINER_TAG)
            ? item.ReadTagInt(WineHelper.WINE_CONTAINER_STATE) : -1;
        static bool Single(GameItem bottle) => bottle.uniqueId > 0 && bottle.mayStackItemFunc == null
            && Economy.Quantity(bottle) == 1;
        internal static bool InProgress(GameItem item) => Stage(item) == 1 && Single(item);

        sealed class Change
        {
            internal Book Owner;
            internal Part Body;
            internal int Water;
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
                if (!used || !added || Stage(__0) != 0 || !__state.Before.TryGetValue(__1, out var ration)
                    || !b.BottleInputs(b.Id("wine.water"), __state.Body, new[] { ration }, false))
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
                if (!b.BottleInputs(b.Id("wine.start"), __state.Body, used, true, partial))
                    b.Issue(b.Id("wine.check"), __state.Body.Key);
            });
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
                b.Finish(b.Id("wine.finish"), output.Key, output);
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
