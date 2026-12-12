using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using HarmonyLib;

namespace ProbablyAccountant
{
    internal static partial class Economy
    {
        // The after-hours window also contains three carry slots. Only loose
        // roots on this grid (and their contents) can be left behind.
        static IEnumerable<GameItem> Loose(GameInventory ground) =>
            ground.childItems.Where(i => i != null && i.parentInventory == ground && !HiddenStashHelper.IsStash(i))
                .SelectMany(Bundle).Distinct().Where(Held);

        [ThreadStatic] static Search search;

        [HarmonyPatch(typeof(RunStats), nameof(RunStats.OnScavengedItems))]
        static class ScavengedRoll
        {
            static void Prefix(List<GameItem> __0) => Observe("scavenge.roll", b =>
            {
                if (search?.Owner == b && __0 != null) search.Report(__0);
            });
        }

        sealed class Search
        {
            internal readonly Book Owner = Main.Current;
            internal readonly Dictionary<GameItem, decimal> Rolled = new Dictionary<GameItem, decimal>();
            internal readonly List<Merge> Merges = new List<Merge>();
            readonly Dictionary<GameItem, decimal> before = Stock().ToDictionary(i => i, Quantity);
            readonly int position = Main.Current.Journal.Count;
            readonly bool hadStash = PlayerStore.Instance.dumpingGroundStashFound;
            int settlement;

            // RunStats sees the roll before TryAcceptAll. A full grid can
            // reject some or all of it, even after a successful search.
            internal void Report(List<GameItem> items)
            {
                foreach (var item in items.Where(i => i != null).SelectMany(Bundle))
                    if (!before.ContainsKey(item)) Rolled[item] = Quantity(item);
            }

            internal void Receive(Book b)
            {
                bool discovered = !hadStash && PlayerStore.Instance.dumpingGroundStashFound;
                if (!discovered && Rolled.Count == 0) return;
                settlement = b.Journal.Count;
                var owned = new HashSet<GameItem>(Stock());
                var ground = EmporiumEntry.Instance.afterhourInventory;
                // RollDiscovery can succeed even on a search without loot.
                // OnOpened has its own receipt for the later stash contents.
                if (discovered)
                    foreach (var stash in ground.childItems.Where(i => i != null && HiddenStashHelper.IsStash(i)
                        && !before.ContainsKey(i) && owned.Contains(i) && Held(i)))
                        ReceiveItem(b, stash, 1);

                if (Rolled.Count == 0) return;
                var placed = new HashSet<GameItem>(Loose(ground).Where(owned.Contains));
                // Follow both ends of each merge. A detached remainder can be
                // unplaced, but a credited destination must still be present.
                var expected = new Dictionary<GameItem, decimal>(Rolled);
                foreach (var row in Merges)
                {
                    if (!row.Seen || !placed.Contains(row.Target) || Key(row.Target) != row.Part.Key
                        || Key(row.Source) != row.Part.Key
                        || !expected.TryGetValue(row.Source, out decimal from) || from != row.From
                        || (!expected.TryGetValue(row.Target, out decimal to) && !before.TryGetValue(row.Target, out to))
                        || to != row.To)
                    {
                        b.Issue(b.Id("afterhours.unmatched"), row.Part.Key);
                        return;
                    }
                    expected[row.Source] = from - row.Part.Qty;
                    expected[row.Target] = to + row.Part.Qty;
                }
                foreach (var pair in expected)
                {
                    var item = pair.Key;
                    if (!placed.Contains(item)) continue;
                    before.TryGetValue(item, out decimal prior);
                    if (item.unitCount <= 0 || Quantity(item) != pair.Value || pair.Value <= prior)
                        b.Issue(b.Id("afterhours.unmatched"), Key(item));
                    else ReceiveItem(b, item, pair.Value - prior);
                }
            }

            void ReceiveItem(Book b, GameItem item, decimal units)
            {
                var parts = Components(item).ToArray();
                parts[0].Qty = units;
                // Never relabel a paid or otherwise independently posted receipt.
                for (int j = position; j < settlement; j++)
                    if (parts.Any(p => Book.Mentions(b.Journal[j], p.Key))) return;
                if (parts[0].Key.StartsWith("item/", StringComparison.Ordinal))
                {
                    if (!b.NewGift(b.Id("scavenge"), parts))
                        b.Issue(b.Id("afterhours.unmatched"), parts[0].Key);
                }
                else foreach (var part in parts) b.Gift(b.Id("scavenge"), part);
            }
        }

        // The location's Leave callback parks the stash and awards food
        // credit, then OnReturning expels the loose roots in the same frame.
        sealed class FoodCredit
        {
            internal readonly Book Owner = Main.Current;
            internal readonly GameInventory Ground = EmporiumEntry.Instance.afterhourInventory;
            internal readonly int Frame = UnityEngine.Time.frameCount;
            internal readonly int Before = PlayerStore.GetStoreClientData().serpicoFoodKcal;
            internal readonly Dictionary<GameItem, long> Food = Loose(EmporiumEntry.Instance.afterhourInventory)
                .Where(i => i.IsGameItemType(TypeHelper.FOOD) && i.IsTag(FoodItemHelper.CALORIE_VALUE_TAG)
                    && Calories(i) > 0)
                .ToDictionary(i => i, Calories);
            internal long Credit;
            internal static long Calories(GameItem item) =>
                (long)item.ReadTagInt(FoodItemHelper.CALORIE_VALUE_TAG) * Math.Max(1, item.unitCount);
        }

        static readonly ConditionalWeakTable<Book, FoodCredit> meals = new ConditionalWeakTable<Book, FoodCredit>();

        [HarmonyPatch(typeof(SerpicoStoryline), nameof(SerpicoStoryline.OnLeaveDumpingGround))]
        static class SerpicoFood
        {
            static void Prefix(GameInventory __0, out FoodCredit __state) =>
                __state = Capture("afterhours.food", () =>
                {
                    meals.Remove(Main.Current);
                    return __0 != null && __0 == EmporiumEntry.Instance.afterhourInventory
                        && PlayerStore.GetStoreClientData() != null ? new FoodCredit() : null;
                });

            static void Postfix(FoodCredit __state) => Observe("afterhours.food", b =>
            {
                if (__state?.Owner != b) return;
                __state.Credit = (long)PlayerStore.GetStoreClientData().serpicoFoodKcal - __state.Before;
                if (__state.Credit > 0)
                {
                    meals.Remove(b);
                    meals.Add(b, __state);
                }
            });
        }

        [HarmonyPatch(typeof(EmporiumEntry), nameof(EmporiumEntry.TransferAfterhourToInv))]
        static class ReturnToShop
        {
            sealed class Departure
            {
                internal Book Owner;
                internal Dictionary<GameItem, Part[]> Ground;
                internal Dictionary<string, decimal> Before;
                internal FoodCredit Meal;
            }

            static void Prefix(out Departure __state) => __state = Capture("afterhours.start", () =>
            {
                var b = Main.Current;
                meals.TryGetValue(b, out var meal);
                meals.Remove(b);
                var ground = EmporiumEntry.Instance.afterhourInventory;
                if (ground == null) return null;
                var loose = Loose(ground).ToArray();
                if (loose.Length == 0) return null;
                var owned = new HashSet<GameItem>(Stock());
                var items = loose.Where(owned.Contains).ToDictionary(i => i, i => Components(i).ToArray());
                return new Departure {
                    Owner = b, Ground = items, Before = ComponentCounts(owned, new HashSet<string>(items.Keys.Select(Key))),
                    Meal = meal?.Ground == ground && meal.Frame == UnityEngine.Time.frameCount ? meal : null
                };
            });

            static void Postfix(Departure __state) => Observe("afterhours.abandon", b =>
            {
                if (__state?.Owner != b) return;
                __state.Owner = null;
                var owned = new HashSet<GameItem>(Stock());
                var remaining = ComponentCounts(owned, new HashSet<string>(__state.Before.Keys));
                var gone = new HashSet<GameItem>(__state.Ground.Keys.Where(i => !owned.Contains(i)));
                var meal = __state.Meal;
                bool confirmed = meal != null && meal.Food.Values.Sum() == meal.Credit
                    && meal.Food.All(p => gone.Contains(p.Key) && FoodCredit.Calories(p.Key) == p.Value);
                if (meal != null && !confirmed) b.Issue(b.Id("afterhours.unmatched"));
                // A carried stack may disappear into an existing shop stack.
                // Require a matching net reduction over every owned location.
                var removed = gone.SelectMany(i => __state.Ground[i].Select(part => new {
                    Part = part, Food = meal != null && meal.Food.ContainsKey(i)
                }));
                foreach (var group in removed.GroupBy(row => row.Part.Key))
                {
                    remaining.TryGetValue(group.Key, out decimal left);
                    decimal before = __state.Before[group.Key];
                    if (before == left) continue;
                    b.Lots.TryGetValue(group.Key, out var lot);
                    if (before - left != group.Sum(row => row.Part.Qty) || lot?.Qty != before)
                    {
                        if ((lot?.Qty ?? 0) != left) b.Issue(b.Id("afterhours.unmatched"), group.Key);
                        continue;
                    }
                    foreach (var row in group)
                    {
                        if (row.Food && !confirmed) continue;
                        b.Use(b.Id(row.Food ? "story.serpico.food" : "afterhours.abandon"),
                            row.Part, row.Food ? A.Draw : A.Loss);
                    }
                }
            });
        }
    }
}
