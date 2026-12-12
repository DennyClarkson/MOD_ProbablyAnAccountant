using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;

namespace ProbablyAccountant
{
    internal static partial class Economy
    {
        // The same yield helpers also serve previews, individual components
        // and the night shift. Only the synchronous whole-machine action owns
        // the new units. Never call a factory, repeat the roll or run the tool.
        [ThreadStatic] static Salvage salvage;

        sealed class Unit
        {
            internal string Id;
            internal GameItem Item;
            internal Part Basis, Output;
            internal bool? Packed;
        }

        sealed class Salvage
        {
            internal readonly Book Owner = Main.Current;
            internal readonly int Position = Main.Current.Journal.Count;
            internal GameItem Machine, Tool;
            internal GameInventory Origin, Grid;
            internal Dictionary<GameItem, Part[]> Inputs;
            internal Dictionary<GameItem, (string Key, decimal Qty)> Packs;
            internal Dictionary<string, long> Pending;
            internal readonly List<Merge> Merges = new List<Merge>();
            internal readonly HashSet<GameItem> Seen = new HashSet<GameItem>(Stock());
            internal readonly HashSet<GameItem> Filled = new HashSet<GameItem>();
            internal readonly List<Unit> Units = new List<Unit>();
            internal Unit Current;
            internal bool Invalid;

            internal static Dictionary<GameItem, (string Key, decimal Qty)> Counts(GameInventory grid) =>
                grid?.childItems.Where(i => MaterialCompactorHelper.KindOfCompacted(i) != null)
                    .Distinct().ToDictionary(i => i, i => (Key(i), Quantity(i)));

            // A successful TryAbsorb must grow exactly one matching bundle
            // in this tool. Also check the grid again at the outer return.
            internal bool CheckGrid(Unit packed)
            {
                if (Grid == null) return packed == null;
                if (MaterialCompactorHelper.GetGrid(Tool) != Grid) return false;
                var now = Counts(Grid);
                if (Packs.Keys.Any(i => !now.ContainsKey(i))) return false;
                foreach (var pair in now)
                {
                    var item = pair.Key;
                    bool existing = Packs.TryGetValue(item, out var old);
                    if (existing && old.Key != pair.Value.Key) return false;
                    decimal added = pair.Value.Qty - old.Qty;
                    if (added == 0) continue;
                    if (added != 1 || packed == null || packed.Output != null || !Held(item)
                        || item.parentInventory != Grid || MaterialCompactorHelper.KindOfCompacted(item).materialId != packed.Id
                        || !existing && (!Seen.Add(item) || pair.Value.Key.StartsWith("item/", StringComparison.Ordinal)
                            && Owner.Lots.ContainsKey(pair.Value.Key)))
                        return false;
                    Filled.Add(item);
                    var part = Describe(item);
                    // The pack may already contain much more expensive units.
                    // Use the new material's weight, never the blended price.
                    packed.Output = new Part(part.Key, part.Type, 1, packed.Basis.Weight, part.Account, packed.Basis.UnitBase);
                }
                Packs = now;
                return packed == null || packed.Output != null;
            }

            internal Part[] Receipts()
            {
                if (Invalid || Pending == null || Pending.Values.Any(n => n != 0) || Current != null
                    || Filled.Any(item => !Held(item) || item.parentInventory != Grid)
                    || Units.Count == 0 || !Inputs.Keys.All(Destroyed) || !Merge.Valid(Merges) || !CheckGrid(null))
                    return null;
                var stock = new HashSet<GameItem>(Stock());
                if (Merges.Any(m => !stock.Contains(m.Target)) ||
                    Tool.parentInventory != null && Filled.Any(i => !stock.Contains(i))) return null;
                var numbered = new HashSet<string>();
                foreach (var item in Filled.Concat(Units.Where(u => u.Packed == false).Select(u => u.Item)))
                {
                    var key = Key(item);
                    if (key.StartsWith("item/", StringComparison.Ordinal) && !numbered.Add(key)) return null;
                }
                foreach (var unit in Units)
                {
                    if (unit.Output == null) return null;
                    var item = unit.Item;
                    if (unit.Packed == true)
                    {
                        if (!Destroyed(item)) return null;
                        continue;
                    }
                    decimal sent = Merges.Where(m => m.Source == item).Sum(m => m.Part.Qty);
                    decimal added = Merges.Where(m => m.Target == item).Sum(m => m.Part.Qty);
                    if (Key(item) != unit.Basis.Key || item.unitCount + sent - added != 1
                        || sent == 0 && (!Held(item) || !stock.Contains(item) || Charge(item) != 0
                            || item.FindAllChildItems().Count != 0 || Describe(item).Account != unit.Basis.Account)
                        || unit.Basis.Key.StartsWith("item/", StringComparison.Ordinal) && Owner.Lots.ContainsKey(unit.Basis.Key))
                        return null;
                }
                var parts = Units.Select(u => u.Output).ToArray();
                if (parts.Any(p => Owner.Lots.TryGetValue(p.Key, out var lot)
                    && (lot.Type != p.Type || lot.Account != p.Account))
                    || parts.GroupBy(p => p.Key).Any(g => g.Select(p => p.Account).Distinct().Count() != 1)) return null;
                return parts.GroupBy(p => new { p.Key, p.Type, p.Account, p.Weight, p.UnitBase })
                    .Select(g => new Part(g.Key.Key, g.Key.Type, g.Count(), g.Key.Weight, g.Key.Account, g.Key.UnitBase))
                    .ToArray();
            }
        }

        [HarmonyPatch(typeof(RuinedMachineHelper), "Dismantle")]
        static class Dismantle
        {
            static void Prefix(GameItem __0, GameItem __1, out Salvage __state)
            {
                __state = null;
                if (salvage != null)
                {
                    if (salvage.Machine != __0 || salvage.Tool != __1) salvage.Invalid = true;
                    return;
                }
                if (OtherProduction.InBatch) return;
                __state = salvage = Capture("dismantle.before", () =>
                {
                    if (!Held(__0) || __1 == null || __0 == __1 || Quantity(__0) != 1 || Memorandum(__0)) return null;
                    var grid = MaterialCompactorHelper.GetGrid(__1);
                    // Revealing a panel can create fixed components without a
                    // separate receipt. Preserve any actually recorded costs.
                    Part[] Inputs(GameItem i) => Components(i).Where(p => i == __0 ||
                        !i.IsTag("RUINED_COMPONENT_TAG") || Main.Current.Lots.ContainsKey(p.Key)).ToArray();
                    return new Salvage {
                        Machine = __0, Tool = __1, Origin = __0.parentInventory, Grid = grid,
                        Inputs = Bundle(__0).Distinct().Where(i => Held(i) && !Memorandum(i))
                            .ToDictionary(i => i, Inputs),
                        Packs = Salvage.Counts(grid)
                    };
                });
            }

            static void End(Salvage s, bool completed)
            {
                if (s == null || salvage != s) return;
                salvage = null;
                Observe("dismantle", b =>
                {
                    if (s.Owner != b || s.Position != b.Journal.Count || !Destroyed(s.Machine)) return;
                    var outputs = completed ? s.Receipts() : null;
                    if (outputs == null)
                    {
                        // A full store can destroy some loose units. Never assign
                        // the entire cost to survivors. Audit the physical gap.
                        b.Issue(b.Id("dismantle.review"), s.Inputs[s.Machine][0].Key);
                        return;
                    }
                    string job = b.Id("dismantle/batch");
                    b.Start(b.Id("dismantle.start"), job, s.Inputs.Values.SelectMany(v => v).ToArray());
                    b.Finish(b.Id("dismantle.finish"), job, outputs);
                });
            }
            static void Postfix(Salvage __state) => End(__state, true);
            static void Finalizer(Salvage __state) => End(__state, false);
        }

        [HarmonyPatch(typeof(RuinedMachineHelper), "GetDismantleYield")]
        static class DismantlePlan
        {
            static void Postfix(GameItem __0, List<(string, int)> __result)
            {
                var s = salvage;
                if (s == null || s.Machine != __0) return;
                Observe("dismantle.plan", b =>
                {
                    if (s.Pending != null || __result == null) { s.Invalid = true; return; }
                    s.Pending = new Dictionary<string, long>();
                    foreach (var pair in __result)
                    {
                        if (string.IsNullOrWhiteSpace(pair.Item1) || pair.Item2 < 0) { s.Invalid = true; return; }
                        s.Pending.TryGetValue(pair.Item1, out long count);
                        s.Pending[pair.Item1] = count + pair.Item2;
                    }
                });
            }
        }

        [HarmonyPatch(typeof(RuinedMachineHelper), "GiveYield")]
        static class DismantleYield
        {
            static void Prefix(GameItem __0, GameInventory __1, string __2, out Unit __state)
            {
                __state = null;
                var s = salvage;
                if (s == null || s.Invalid) return;
                if (s.Tool != __0 || s.Origin != __1 || s.Current != null || s.Pending == null
                    || __2 == null || !s.Pending.TryGetValue(__2, out long left) || left <= 0)
                { s.Invalid = true; return; }
                s.Pending[__2] = left - 1;
                __state = s.Current = new Unit { Id = __2 };
                s.Units.Add(__state);
            }

            static void Postfix(Unit __state)
            {
                var s = salvage;
                if (__state == null || s?.Current != __state) return;
                s.Current = null;
                Observe("dismantle.receipt", b =>
                {
                    var u = __state;
                    if (s.Invalid || u.Basis == null || u.Packed == null) { s.Invalid = true; return; }
                    if (u.Packed.Value)
                        s.Invalid = !Destroyed(u.Item) || u.Output == null;
                    else
                    {
                        if (!Held(u.Item) && !s.Merges.Any(m => m.Source == u.Item)) s.Invalid = true;
                        u.Output = u.Basis;
                    }
                });
            }
        }

        // Reuse the existing TryAbsorb and StackItemUnchecked observers.
        // A newly created, detached unit cannot be an inventory transfer.
        internal static bool DismantleUnit(GameItem tool, GameItem item)
        {
            var s = salvage;
            var u = s?.Current;
            if (u == null || s.Tool != tool || s.Owner != Main.Current || u.Item != null) return false;
            Observe("dismantle.unit", b =>
            {
                if (!Destroyed(s.Machine) || item == null || item.identifier != u.Id || item.parentInventory != null
                    || Destroyed(item) || item.unitCount != 1 || item.IsTag(MaterialCompactorHelper.COMPACTED_TAG)
                    || Charge(item) != 0 || item.FindAllChildItems().Count != 0 || !s.Seen.Add(item))
                { s.Invalid = true; return; }
                u.Item = item;
                u.Basis = Describe(item);
            });
            return true;
        }

        internal static void DismantlePacked(bool packed)
        {
            var s = salvage;
            var u = s?.Current;
            if (u == null || s.Invalid) return;
            Observe("dismantle.pack", b =>
            {
                if (u.Packed != null || u.Basis == null || !s.CheckGrid(packed ? u : null)) s.Invalid = true;
                u.Packed = packed;
            });
        }

        static List<Merge> DismantleMerges(GameItem item) =>
            item != null && salvage?.Current?.Item == item ? salvage.Merges : null;
    }
}
