using System;

namespace ProbablyAccountant
{
    // All three repairs destroy their material directly. In a pack, the
    // inner callback sees a disposable proxy, so only Target can settle it.
    internal sealed class Repair
    {
        readonly string source, currentTag, maxTag;
        readonly int expected, maximum, loss, points;
        internal readonly bool Reactor, Eligible;

        internal static Repair Begin(string source, GameItem target)
        {
            if (source == "common_electronic" && target.identifier == "module_extractor")
                return new Repair(source, target, false);
            if ((source == "scrap_metal" || source == "junk") && target.identifier == ReactorHelper.REACTOR_ID)
                return new Repair(source, target, true);
            return null;
        }

        bool HasTags(GameItem item) => item.IsTag(currentTag) && item.IsTag(maxTag)
            && item.IsTag(Reactor ? ReactorHelper.REACTOR_TAG : UseCountHelper.USE_COUNT_ITEM_TAG);

        Repair(string material, GameItem target, bool reactor)
        {
            source = material;
            Reactor = reactor;
            currentTag = reactor ? ReactorHelper.INTEGRITY_INT : UseCountHelper.CURRENT_USE_COUNT_INT;
            maxTag = reactor ? ReactorHelper.MAX_INTEGRITY_INT : UseCountHelper.MAX_USE_COUNT_INT;
            int current = target.ReadTagInt(currentTag);
            int max = target.ReadTagInt(maxTag);
            if (!HasTags(target) || current < 0 || current >= max
                || max > (reactor ? ReactorHelper.START_INTEGRITY : 6)) return;

            // A depleted tool remains in stock. 5/6 -> 5/5 is also a repair.
            // A reactor may still be offline below its power threshold.
            int gain = 4;
            loss = 1;
            if (reactor)
            {
                bool junk = source == "junk";
                gain = junk ? ReactorHelper.JUNK_REPAIR : ReactorHelper.SCRAP_REPAIR;
                loss = junk ? ReactorHelper.GetJunkMaxLoss(target) : 0;
                points = target.ReadTagInt(ReactorUpgradeGraph.POINTS_INT);
            }
            maximum = Math.Max(0, max - loss);
            expected = (int)Math.Min(maximum, (long)current + gain);
            Eligible = true;
        }

        internal bool Confirm(string material, GameItem target) =>
            Eligible && source == material && HasTags(target) && target.ReadTagInt(maxTag) == maximum
            && target.ReadTagInt(currentTag) == expected
            && (!Reactor || target.ReadTagInt(ReactorUpgradeGraph.POINTS_INT) == points
                && (source != "junk" || ReactorHelper.GetJunkMaxLoss(target) == loss));
    }
}
