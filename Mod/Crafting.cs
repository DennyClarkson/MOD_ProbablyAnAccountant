using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;

namespace ProbablyAccountant
{
    internal static partial class Economy
    {
        static bool Held(GameItem item) => item?.parentInventory != null
            && GeneralHelper.IsItemEffectivelyOwned(item) && !(item is GameItemElement e && e.IsDestroyed());
        static bool Destroyed(GameItem item) => item.parentInventory == null
            && item is GameItemElement e && e.IsDestroyed();

        // Never share a printer's WIP or power draws with a second machine.
        static string PrinterJob(GameItem printer) =>
            Held(printer) && printer.uniqueId > 0 && printer.IsTag("PRINTER_TAG")
                && Key(printer).StartsWith("item/", StringComparison.Ordinal) ? PrintJob(Key(printer)) : null;

        static string PrinterPower(Book b, GameItem printer, GameItem source)
        {
            var job = PrinterJob(printer);
            if (job == null || !Held(source) || MachineHelper.GetBatterySlot(printer)?.childItem != source)
                return null;
            // Installation mid-print: the first observed draw belongs to this
            // job, but no amount is known for the feed or the earlier draws.
            if (!b.Lots.ContainsKey(job)
                && printer.ReadTagString(MachineProgressHelper.MACHINE_STATE_TAG) == MachineProgressHelper.STATE_WORKING)
                b.CraftStart(b.Id("print.resume"), job, Array.Empty<Part>(), Array.Empty<UseShare>(), true);
            return job;
        }

        static void ClearPrint(Book b, string job, A destination)
        {
            if (job != null && b.Lots.TryGetValue(job, out var lot) && lot.Account == A.Wip)
                b.Use(b.Id(destination == A.Loss ? "print.cancel" : "print.unmatched"),
                    new Part(job, lot.Type, lot.Qty, 1, A.Wip), destination);
        }

        // A compacted pack retains its last count tag after Destroy, and a
        // whole pack used as an ingredient can be destroyed with many units.
        sealed class Ingredient
        {
            internal readonly Part Stock;
            readonly GameInventory origin;
            readonly bool packed;
            readonly int stored;
            internal decimal Metered;
            internal Ingredient(GameItem item)
            {
                Stock = Describe(item);
                origin = item.parentInventory;
                packed = item.IsTag(MaterialCompactorHelper.COMPACTED_TAG);
                stored = Charge(item);
            }

            internal bool Collect(GameItem item, List<Part> inputs)
            {
                if (Destroyed(item))
                {
                    inputs.Add(Stock);
                    // A destroyed battery takes its remaining energy with it.
                    // Actual draws already have their own meter observations.
                    if (stored > Metered)
                        inputs.Add(new Part("power/" + Stock.Key, Stock.Type, stored - Metered, 1, A.Energy));
                    return true;
                }
                if (item.parentInventory != origin || !Held(item) || Key(item) != Stock.Key
                    || packed != item.IsTag(MaterialCompactorHelper.COMPACTED_TAG)) return false;
                decimal left = packed ? MaterialCompactorHelper.GetCount(item) : item.unitCount;
                if (left <= 0 || left >= Stock.Qty) return false;
                inputs.Add(new Part(Stock.Key, Stock.Type, Stock.Qty - left, Stock.Weight, Stock.Account));
                return true;
            }
        }

        // The use counter is a measure of consumable stock, never a method
        // of depreciating a machine or a reusable tool with a residual shell.
        sealed class Supply
        {
            readonly Part stock;
            readonly Dictionary<GameItem, (int Uses, GameInventory Origin)> before;
            readonly int available;

            internal Supply(GameItem[] pool, IEnumerable<GameItem> selected)
            {
                if (pool.Length == 0 || pool.Any(i => !Held(i) || Quantity(i) != 1
                    || !i.IsTag(UseCountHelper.USE_COUNT_ITEM_TAG) || !i.IsTag(UseCountHelper.CURRENT_USE_COUNT_INT)
                    || !i.ReadTagBool(UseCountHelper.USE_COUNT_DESTROY_ON_EMPTY_BOOL)
                    || Remaining(i) <= 0 || i.IsGameItemType(TypeHelper.MACHINE))) return;
                before = selected.ToDictionary(i => i, i => (Remaining(i), i.parentInventory));
                if (before.Keys.Any(i => !pool.Contains(i))) return;
                stock = Describe(pool[0]);
                stock.Qty = pool.Length;
                available = pool.Sum(Remaining);
            }

            static int Remaining(GameItem item) => item.ReadTagInt(UseCountHelper.CURRENT_USE_COUNT_INT);

            internal UseShare Read()
            {
                if (stock == null) return null;
                int used = 0, exhausted = 0;
                foreach (var pair in before)
                {
                    var item = pair.Key;
                    int left = Remaining(item);
                    if (left < 0 || left > pair.Value.Uses || !item.IsTag(UseCountHelper.CURRENT_USE_COUNT_INT))
                        return null;
                    if (left == 0 && Destroyed(item)) exhausted++;
                    else if (left == 0 || item.parentInventory != pair.Value.Origin || !Held(item)
                        || Key(item) != stock.Key) return null;
                    used += pair.Value.Uses - left;
                }
                return used == 0 ? null : new UseShare(stock, available, used, exhausted);
            }
        }

        sealed class Feed
        {
            internal readonly Book Owner = Main.Current;
            internal readonly int Position = Main.Current.Journal.Count;
            internal readonly Dictionary<GameItem, Ingredient> Before = new Dictionary<GameItem, Ingredient>();
            internal readonly List<Supply> Supplies = new List<Supply>();
            internal GameItem Printer;
            internal string Job;
            internal bool Partial, Settled;
        }

        [HarmonyPatch(typeof(MachineProgressHelper), nameof(MachineProgressHelper.ConsumeRequiredAdditionalItems))]
        static class PrintStart
        {
            static void Prefix(GameItem __0, List<GameItem> __1, out Feed __state) =>
                __state = Capture("print.feed", () =>
                {
                    var printer = Host(__0);
                    var job = PrinterJob(printer);
                    if (job == null) return null;
                    var feed = new Feed { Printer = printer, Job = job };
                    var counted = new List<GameItem>();
                    foreach (var item in MachineProgressHelper.GetItemsToConsume(__0, __1).Distinct())
                    {
                        if (!Held(item) || item.IsGameItemType(TypeHelper.MACHINE)) feed.Partial = true;
                        else if (MachineProgressHelper.IsRequiredItemCountedInUses(__0, item.identifier))
                            counted.Add(item);
                        else feed.Before.Add(item, new Ingredient(item));
                    }
                    // Query wider stock only for a pooled consumable. Selected
                    // references alone can omit other units of the same supply.
                    ILookup<string, GameItem> pools = null;
                    foreach (var group in counted.GroupBy(Key))
                    {
                        var pool = group.ToArray();
                        if (group.Key.StartsWith("pool/", StringComparison.Ordinal))
                        {
                            if (pools == null) pools = Stock().ToLookup(Key);
                            pool = pools[group.Key].ToArray();
                        }
                        feed.Supplies.Add(new Supply(pool, group));
                    }
                    return feed;
                });

            static void Postfix(Feed __state) => RecordFeed(__state, true);
            static void Finalizer(Feed __state)
            {
                if (__state != null && !__state.Settled) RecordFeed(__state, false);
            }

            static void RecordFeed(Feed feed, bool completed) => Observe("print.start", b =>
            {
                if (feed?.Owner != b || feed.Settled) return;
                feed.Settled = true;
                string job = feed.Job;
                if (PrinterJob(feed.Printer) != job || b.Journal.Count != feed.Position)
                {
                    b.Issue(b.Id("print.unmatched"), job);
                    return;
                }
                var collected = new List<Part>();
                foreach (var pair in feed.Before)
                    if (!pair.Value.Collect(pair.Key, collected)) feed.Partial = true;
                var inputs = collected.ToArray();
                var shares = feed.Supplies.Select(s => s.Read()).Where(s => s != null).ToArray();
                bool empty = inputs.Length + shares.Length == 0;
                if (!completed)
                {
                    if (empty) return;
                    string interrupted = b.Id("print.aborted");
                    b.CraftStart(b.Id("print.start"), interrupted, inputs, shares, true);
                    ClearPrint(b, interrupted, A.Suspense);
                    return;
                }
                if (empty && b.Lots.ContainsKey(job))
                {
                    b.Issue(b.Id("print.unmatched"), job);
                    return;
                }
                bool partial = feed.Partial || shares.Length != feed.Supplies.Count || empty;
                // A fresh feed cannot belong to a previous unfinished batch.
                ClearPrint(b, job, A.Suspense);
                b.CraftStart(b.Id("print.start"), job, inputs, shares, partial);
            });
        }

        // TryAcceptAll can empty the incoming object into one or more stacks.
        // Scope evidence to the actual source and destination. A coincidental
        // increase elsewhere in the store cannot prove this product arrived.
        sealed class Merge
        {
            internal GameItem Source, Target;
            internal int From, To;
            internal Part Part;
            internal bool Seen;

            internal static bool Valid(List<Merge> batch)
            {
                if (batch.Count == 0) return true;
                var counts = new Dictionary<GameItem, decimal>();
                foreach (var row in batch)
                {
                    if (!row.Seen || !Held(row.Target) || Key(row.Target) != row.Part.Key
                        || Key(row.Source) != row.Part.Key
                        || counts.TryGetValue(row.Source, out var from) && from != row.From
                        || counts.TryGetValue(row.Target, out var to) && to != row.To) return false;
                    counts[row.Source] = row.From - row.Part.Qty;
                    counts[row.Target] = row.To + row.Part.Qty;
                }
                return counts.All(p => p.Key.unitCount == p.Value
                    && (p.Value == 0 ? p.Key.parentInventory == null : Held(p.Key)));
            }
        }

        [HarmonyPatch(typeof(SlotMarker), nameof(SlotMarker.StackItemUnchecked))]
        static class StackReceipt
        {
            static void Prefix(GameItem __0, GameItem __1, int __2, out Merge __state)
            {
                __state = null;
                OtherProduction.StackSpill(__0, __1);
                var batch = delivery?.Recipe?.Products?.For(__0)
                    ?? printing?.Products?.For(__0) ?? DismantleMerges(__0)
                    ?? Barter.For(__0) ?? Scavenging.For(__0);
                if (batch == null) return;
                __state = Capture("stack.receipt", () =>
                {
                    int n = __2 == -1 ? __0.unitCount : __2;
                    if (__0 == __1 || n <= 0 || n > __0.unitCount || !Held(__1)
                        || !Stackable(__0) || !Stackable(__1) || Key(__0) != Key(__1)
                        || Charge(__0) != 0 || Charge(__1) != 0
                        || __0.IsTag(MaterialCompactorHelper.COMPACTED_TAG)
                        || __1.IsTag(MaterialCompactorHelper.COMPACTED_TAG)) return null;
                    var part = Describe(__0);
                    part.Qty = n;
                    var row = new Merge { Source = __0, Target = __1, From = __0.unitCount,
                        To = __1.unitCount, Part = part };
                    batch.Add(row);
                    return row;
                });
            }
            static void Postfix(Merge __state)
            {
                if (__state == null) return;
                Observe("stack.receipt", b => __state.Seen =
                    __state.Source.unitCount == __state.From - __state.Part.Qty
                    && __state.Target.unitCount == __state.To + __state.Part.Qty);
            }
        }

        // Both factories expose the products before placement. Check all
        // originals, including quantities absorbed by another product.
        sealed class Products
        {
            readonly Dictionary<GameItem, decimal> expected;
            readonly List<Merge> merges = new List<Merge>();
            readonly int position = Main.Current.Journal.Count;
            internal List<Merge> For(GameItem source) =>
                source != null && expected?.ContainsKey(source) == true ? merges : null;
            internal Products(List<GameItem> items, HashSet<GameItem> existing = null)
            {
                if (items == null || items.Any(i => i == null)) return;
                expected = items.Where(i => existing?.Contains(i) != true).SelectMany(Bundle)
                    .Distinct().Where(i => existing?.Contains(i) != true).ToDictionary(i => i, Quantity);
            }
            internal Part[] Delivered(Book b)
            {
                if (expected == null || expected.Count == 0 || !Merge.Valid(merges)
                    || merges.Count != 0 && b.Journal.Count != position)
                    return null;
                var result = new List<Part>();
                foreach (var pair in expected)
                {
                    var item = pair.Key;
                    var key = Key(item);
                    if (key.StartsWith("item/", StringComparison.Ordinal) && b.Lots.ContainsKey(key)) return null;
                    var sent = merges.Where(m => m.Source == item).Sum(m => m.Part.Qty);
                    var added = merges.Where(m => m.Target == item).Sum(m => m.Part.Qty);
                    if (sent == 0 && added == 0)
                    {
                        if (!Held(item) || item.unitCount <= 0 || Quantity(item) != pair.Value) return null;
                        result.AddRange(Components(item));
                        continue;
                    }
                    if (item.unitCount + sent - added != pair.Value) return null;
                    // An exhausted source can have a zeroed price after
                    // Validate. Use its BASE from immediately before merging.
                    var part = item.unitCount == 0 ? merges.First(m => m.Source == item).Part : Describe(item);
                    result.Add(new Part(part.Key, part.Type, pair.Value, part.Weight, part.Account, part.UnitBase));
                }
                return result.ToArray();
            }
        }

        sealed class PrintRun
        {
            internal readonly Book Owner = Main.Current;
            internal PrintRun Parent;
            internal string Job;
            internal GameItem Printer;
            internal Products Products;
            internal bool Settled;
        }
        [ThreadStatic] static PrintRun printing;

        [HarmonyPatch(typeof(MachinePrinter), nameof(MachinePrinter.FinishPrinting))]
        static class PrintDelivery
        {
            static void Prefix(GameItem __0, out PrintRun __state)
            {
                __state = Capture("print.delivery", () => new PrintRun {
                    Printer = __0, Job = PrinterJob(__0), Parent = printing
                });
                if (__state != null) printing = __state;
            }
            static void Postfix(PrintRun __state) => Observe("print.delivery", b =>
            {
                if (__state?.Owner != b || __state.Settled || __state.Job == null) return;
                __state.Settled = true;
                string job = __state.Job;
                var outputs = __state.Products?.Delivered(b);
                if (outputs == null || PrinterJob(__state.Printer) != job)
                {
                    ClearPrint(b, job, A.Suspense);
                    b.Issue(b.Id("print.unmatched"), job);
                    return;
                }
                b.Finish(b.Id("print.finish"), job, outputs);
            });
            static void Finalizer(PrintRun __state)
            {
                if (__state == null || printing != __state) return;
                printing = __state.Parent;
                if (!__state.Settled && __state.Owner == Main.Current && __state.Job != null)
                    Observe("print.unmatched", b => b.Issue(b.Id("print.unmatched"), __state.Job));
            }
        }

        [HarmonyPatch(typeof(MachinePrinter), nameof(MachinePrinter.StampPrintMaterials))]
        static class PrintOutput
        {
            static void Postfix(GameItem __0, List<GameItem> __1) => Observe("print.output", b =>
            {
                if (printing?.Owner == b && printing.Printer == Host(__0) && !printing.Settled)
                    printing.Products = new Products(__1);
            });
        }

        [HarmonyPatch(typeof(MachinePrinter), nameof(MachinePrinter.CancelPrinting))]
        static class PrintCancel
        {
            static void Postfix(GameItem __0) => Observe("print.cancel", b =>
                ClearPrint(b, PrinterJob(__0), A.Loss));
        }

        sealed class Craft
        {
            internal readonly Book Owner = Main.Current;
            internal readonly int Position = Main.Current.Journal.Count;
            internal readonly int Day = Main.Current.Day;
            internal Craft Parent;
            internal HashSet<GameItem> Existing;
            internal Dictionary<GameItem, Ingredient> Before;
            internal List<Part> Materials;
            internal List<Part> ReadMaterials()
            {
                var parts = new List<Part>();
                foreach (var pair in Before) pair.Value.Collect(pair.Key, parts);
                return parts;
            }
            internal readonly List<Part> Spent = new List<Part>();
            internal Products Products;
            internal bool Settled;
        }

        static void SettleRecipe(Craft s, bool completed) => Observe("recipe", b =>
        {
            if (s?.Owner != b || s.Settled || s.Day != b.Day) return;
            s.Settled = true;
            var materials = s.Materials ?? s.ReadMaterials();
            var outputs = completed && s.Position == b.Journal.Count ? s.Products?.Delivered(b) : null;
            // The item reads above may run other observers. Check again
            // before committing the two input sources to the same batch.
            if (Main.Current != b || s.Day != b.Day) return;
            bool unchanged = s.Position == b.Journal.Count;
            if (outputs == null || !unchanged)
            {
                // Failed placement or interrupted craft. Known draws have no
                // product to absorb them. Never charge a second observer's use.
                foreach (var power in s.Spent) b.Use(b.Id("recipe.unfinished"), power, A.Expense);
                if (unchanged)
                    foreach (var part in materials) b.Use(b.Id("recipe.unfinished"), part, A.Suspense);
                if (materials.Count != 0 || s.Spent.Count != 0) b.Issue(b.Id("recipe.unfinished"));
                return;
            }
            // Without an observed input only the outer delivery proves a real
            // receipt. A direct call returning a preview must not create stock.
            if (materials.Count == 0 && s.Spent.Count == 0 && delivery?.Recipe != s) return;
            string job = b.Id("recipe");
            if (!b.RecipeInputs(job, materials.ToArray(), s.Spent.ToArray())) return;
            b.Finish(b.Id("recipe.finish"), job, outputs);
        });

        sealed class Delivery
        {
            internal Delivery Parent;
            internal Craft Recipe;
        }
        [ThreadStatic] static Delivery delivery;

        [HarmonyPatch(typeof(CraftingRecipe), nameof(CraftingRecipe.TryCraftInside))]
        static class RecipeDelivery
        {
            static void Prefix(out Delivery __state)
            {
                __state = Main.Current == null ? null : new Delivery { Parent = delivery };
                if (__state != null) delivery = __state;
            }
            // The outer result contains *unplaced* items, not the products.
            static void Postfix(Delivery __state, List<GameItem> __result) =>
                SettleRecipe(__state?.Recipe, __result?.Count == 0);
            static void Finalizer(Delivery __state)
            {
                if (__state == null || delivery != __state) return;
                delivery = __state.Parent;
                SettleRecipe(__state.Recipe, false);
            }
        }

        [HarmonyPatch(typeof(CraftingRecipe), nameof(CraftingRecipe.Craft))]
        static class Recipe
        {
            [ThreadStatic] static Craft active;
            internal static bool TrackPower(Book b, GameItem battery, Part charge)
            {
                if (active?.Owner != b || active.Settled || active.Day != b.Day ||
                    !active.Before.TryGetValue(battery, out var source))
                    return false;
                source.Metered += charge.Qty;
                active.Spent.Add(charge);
                return true;
            }
            static void Prefix(List<GameItem> __0, out Craft __state)
            {
                __state = Capture("recipe.start", () => new Craft {
                    Parent = active, Existing = new HashSet<GameItem>(__0),
                    Before = __0.Where(Held).Distinct().ToDictionary(i => i, i => new Ingredient(i))
                });
                if (__state == null) return;
                active = __state;
                if (delivery != null && delivery.Recipe == null) delivery.Recipe = __state;
            }
            static void Postfix(Craft __state, List<GameItem> __result) => Observe("recipe.output", b =>
            {
                if (__state?.Owner != b || __state.Day != b.Day || __state.Settled || __state.Products != null) return;
                // Placement may replenish the very stack just consumed.
                __state.Materials = __state.ReadMaterials();
                __state.Products = new Products(__result, __state.Existing);
                if (delivery?.Recipe != __state) SettleRecipe(__state, true);
            });
            static void Finalizer(Craft __state)
            {
                if (__state == null || active != __state) return;
                active = __state.Parent;
                if (__state.Products == null || delivery?.Recipe != __state) SettleRecipe(__state, false);
            }
        }
    }
}
