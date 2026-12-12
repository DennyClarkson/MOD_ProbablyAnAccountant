using HarmonyLib;

namespace ProbablyAccountant
{
    // Observe the ordinary water path in its actual direction (including
    // reverse dropper fills). Finished wine resets only in the caller.
    internal static class LiquidTransfer
    {
        static int Stage(GameItem item) => !item.IsTag(WineHelper.WINE_CONTAINER_TAG) ? -1 :
            item.IsTag(WineHelper.WINE_CONTAINER_STATE) ? item.ReadTagInt(WineHelper.WINE_CONTAINER_STATE) : -2;

        internal sealed class Vessel
        {
            internal GameItem Item;
            internal GameInventory Origin;
            internal Part Body;
            internal int Volume, InitialStage;
            internal decimal Liquid;
            internal bool Present(GameItem item) => item == Item && item.parentInventory == Origin &&
                Origin.childItems.Contains(item) && item.unitCount == 1 && GeneralHelper.IsItemEffectivelyOwned(item)
                && !(item is GameItemElement element && element.IsDestroyed()) && Economy.Key(item) == Body.Key;
        }

        static Vessel Read(GameItem item, bool wine = false)
        {
            if (item == null || item.parentInventory == null || item.uniqueId <= 0 || item.mayStackItemFunc != null)
                return null;
            int stage = Stage(item);
            if (wine ? stage != 2 : !item.IsTag(WaterHelper.LIQUID_CONTAINER_TAG) || (stage != 0 && stage != -1))
                return null;
            var v = new Vessel { Item = item, Origin = item.parentInventory, Body = Economy.Describe(item), InitialStage = stage,
                Volume = wine ? WineHelper.WINE_BOTTLE_CAPACITY_ML * 1000 : WaterHelper.GetCurrentCapacityUL(item),
                Liquid = stage == -1 ? item.unitValue : 0 };
            return v.Volume >= 0 && v.Present(item) ? v : null;
        }

        internal enum Action { Move, Drain, Tap, Wine }

        internal sealed class Change
        {
            internal readonly Book Owner = Main.Current;
            internal readonly int Before = Main.Current.Journal.Count;
            internal Vessel Source, Target;
            internal Action Mode;
            internal bool Done, Filter;
            internal GameItem Other;
        }

        static Change Begin(GameItem item, GameItem other, Action mode)
        {
            var source = Read(item, mode == Action.Wine);
            if (source == null || item == other || source.Volume <= 0 && mode != Action.Tap) return null;
            var result = new Change { Source = source, Mode = mode, Other = other };
            if (mode == Action.Move || mode == Action.Wine)
            {
                result.Target = Read(other);
                if (result.Target == null) return null;
                result.Filter = mode == Action.Move && WaterHelper.GetFilterItem(other) != null;
            }
            return result;
        }

        internal static void End(GameItem item, GameItem other, Change s)
        {
            if (s == null || s.Done) return;
            s.Done = true;
            Economy.Observe("liquid.check", b =>
            {
                if (s.Owner != b) return;
                var from = s.Source;
                var to = s.Target;
                int left = WaterHelper.GetCurrentCapacityUL(item);
                int added = to == null ? 0 : WaterHelper.GetCurrentCapacityUL(other) - to.Volume;
                bool wine = s.Mode == Action.Wine;
                if (added == 0 && (wine ? Stage(item) == 2 : from.Volume == left)) return;
                bool valid = b.Journal.Count == s.Before && other == s.Other && from.Present(item) &&
                    item.IsTag(WaterHelper.LIQUID_CONTAINER_TAG) && left >= 0 &&
                    Stage(item) == (wine ? 0 : from.InitialStage);
                if (valid && s.Mode == Action.Tap && other.identifier == "faucet" && left > from.Volume &&
                    b.Tap(from.Body, from.Volume == 0, from.Liquid)) return;
                if (valid && s.Mode == Action.Drain && other.identifier == "drain" && left == 0 &&
                    b.Pour(from.Body, null, false, from.Volume, from.Volume, from.Liquid, null)) return;
                if (valid && to != null && !s.Filter && to.Present(other) &&
                    other.IsTag(WaterHelper.LIQUID_CONTAINER_TAG) && Stage(other) == to.InitialStage &&
                    (!wine || left == 0) && added > 0 && from.Volume - left == added &&
                    b.Pour(from.Body, to.Body, to.Volume == 0, added, from.Volume, from.Liquid,
                        wine ? Economy.Describe(item) : null, to.Liquid)) return;
                b.Issue(b.Id("liquid.check"), from.Body.Key + (to == null ? "" : " → " + to.Body.Key));
            });
        }

        [HarmonyPatch(typeof(WaterHelper), nameof(WaterHelper.TransferLiquid), new[] { typeof(GameItem), typeof(GameItem) })]
        static class Move
        {
            static void Prefix(GameItem __0, GameItem __1, out Change __state) =>
                __state = Economy.Capture("liquid.move", () => Begin(__0, __1, Action.Move));
            static void Postfix(GameItem __0, GameItem __1, Change __state) => End(__0, __1, __state);
        }

        // GameItem.Target is also the entry for discarding wine. Share its
        // single Harmony patch with Fermentation to avoid competing callbacks.
        internal static Change BeforeTarget(GameItem source, GameItem target)
        {
            if (target == null || source == null) return null;
            if (target.identifier == "drain") return Begin(source, target, Action.Drain);
            if (target.identifier == "faucet") return Begin(source, target, Action.Tap);
            return Stage(source) == 2 && target.IsTag(WaterHelper.LIQUID_CONTAINER_TAG) ?
                Begin(source, target, Action.Wine) : null;
        }
    }
}
