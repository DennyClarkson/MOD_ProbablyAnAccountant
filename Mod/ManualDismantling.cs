using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;

namespace ProbablyAccountant
{
    internal static partial class Economy
    {
        // Share a receipt observer between manual stages and terminal dismantling.
        // No factory calls, repeated rolls or inference from the end-of-day stock.
        [ThreadStatic] static Salvage salvage;

        // An installed fixture is part of its host. Preserve any previously
        // recorded lot, separately priced item or loose/modified component.
        internal static bool FixedPanel(GameItem i) => i.IsTag("RUINED_COMPONENT_TAG")
            && Host(i)?.IsTag("RUINED_MACHINE_V2_TAG") == true && Quantity(i) == 1
            && !i.IsTag("BOUGHT_PRICE_TAG") && Charge(i) == 0 && Base(i) == 0
            && Main.Current?.Lots.ContainsKey(Key(i)) != true;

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
            internal GameItem Target;
            internal Part Body;
            internal string Material, Reveal;
            internal HashSet<GameItem> Children;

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
                    || Body == null && (Units.Count == 0 || !Inputs.Keys.All(Destroyed))
                    || !Merge.Valid(Merges) || !CheckGrid(null))
                    return null;
                var stock = new HashSet<GameItem>(Stock());
                if (Merges.Any(m => !stock.Contains(m.Target)) ||
                    (Body != null || Tool?.parentInventory != null) && Filled.Any(i => !stock.Contains(i))) return null;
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

        // Individual actions may leave the machine usable. Only reallocate
        // the identified machine's net basis, never adjacent goods or tools.
        static Salvage Stage(GameItem machine, GameItem target, GameItem tool, string material, string tag)
        {
            if (!Held(machine) || machine.uniqueId <= 0 || !machine.IsTag("RUINED_MACHINE_V2_TAG")
                || Quantity(machine) != 1 || Charge(machine) != 0 || machine == tool) return null;
            var body = Describe(machine);
            if (body.Account != A.Goods || !body.Key.StartsWith("item/", StringComparison.Ordinal)) return null;
            var grid = tool == null ? null : MaterialCompactorHelper.GetGrid(tool);
            var state = new Salvage {
                Body = body, Machine = machine, Tool = tool, Origin = machine.parentInventory,
                Target = target, Material = material, Reveal = tag,
                Grid = grid, Packs = Salvage.Counts(grid), Pending = new Dictionary<string, long>(),
                Children = new HashSet<GameItem>(machine.FindAllChildItems())
            };
            if (!state.Seen.Contains(machine) || target != null && !state.Children.Contains(target)) return null;
            return state;
        }

        static Salvage BeginPart(GameItem target, GameItem tool, string material)
        {
            if (OtherProduction.InBatch) return null;
            if (salvage != null) { salvage.Invalid = true; return null; }
            return salvage = Capture("dismantle.stage", () =>
            {
                if (!Held(target) || !FixedPanel(target) || target.IsTag("RUINED_REMOVED_TAG")) return null;
                if (material == "nuts_metal" && target.IsTag("RUINED_ANTI_TAMPER_TAG")) material = "common_electronic";
                return Stage(Host(target), target, tool, material, null);
            });
        }

        static Salvage BeginReveal(GameItem machine, string tag)
        {
            if (OtherProduction.InBatch) return null;
            return Capture("dismantle.reveal", () =>
            {
                if (machine == null || machine.IsTag(tag)) return null;
                if (salvage == null) return salvage = Stage(machine, null, null, null, tag);
                // Opening an access panel can reveal a section in the same
                // call. Keep one allocation and let the outer action settle.
                if (salvage.Machine != machine || salvage.Material != "scrap_metal" || salvage.Reveal != null)
                    salvage.Invalid = true;
                else salvage.Reveal = tag;
                return null;
            });
        }

        // Restrict reveals to the observed vanilla output families. An
        // unrelated new item in the same container cannot establish a cost.
        internal static bool StageReward(GameItem item)
        {
            switch (item.identifier)
            {
                case "common_electronic": case "turbo_booster": case "turbo_booster_adv":
                case "energy_credit": case "energy_credit_ext": case "energy_credit_breeder":
                // RollCacheLoot spawns random_node through PreBuiltItemHelper.RandomNode.
                case "node_medium": case "system_capped_neural_core":
                case "module_extractor": case "module_extractor_advanced":
                case "module_programmer": case "module_bay_expansion_kit":
                    return true;
                default: return item.identifier?.StartsWith("system_module_", StringComparison.Ordinal) == true;
            }
        }

        static Part[] StageProducts(Salvage s)
        {
            var b = s.Owner;
            var key = s.Body.Key;
            if (!Held(s.Machine) || s.Machine.parentInventory != s.Origin || Key(s.Machine) != key
                || Quantity(s.Machine) != 1 || Charge(s.Machine) != 0 || Describe(s.Machine).Account != A.Goods
                || !b.Lots.TryGetValue(key, out var lot) || lot.Account != A.Goods || lot.Type != s.Body.Type
                || lot.Qty != 1 || lot.Missing || lot.Shell.HasValue
                || s.Target != null && !Destroyed(s.Target) && !(Held(s.Target)
                    && Host(s.Target) == s.Machine && s.Target.IsTag("RUINED_REMOVED_TAG"))) return null;
            var received = s.Receipts();
            if (received == null) return null;
            var outputs = received.ToList();
            var stock = new HashSet<GameItem>(Stock());
            if (stock.Count(i => Key(i) == key) != 1) return null;
            foreach (var item in s.Machine.FindAllChildItems().Distinct())
            {
                if (s.Children.Contains(item) || FixedPanel(item) || Memorandum(item)) continue;
                // New detachable contents must be visible in this very
                // machine on its first reveal. Never reprice existing items.
                if (s.Reveal == null || !s.Machine.IsTag(s.Reveal) || s.Seen.Contains(item)
                    || !stock.Contains(item) || Host(item) != s.Machine || !Held(item) || !StageReward(item)
                    || item.IsTag("RUINED_COMPONENT_TAG") || item.IsTag("BOUGHT_PRICE_TAG")
                    || item.FindAllChildItems().Count != 0 || item.IsTag(MaterialCompactorHelper.COMPACTED_TAG))
                    return null;
                outputs.AddRange(Components(item));
            }
            if (outputs.Count == 0) return Array.Empty<Part>();
            var unique = new HashSet<string>();
            foreach (var p in outputs)
            {
                if (p.Key == key || p.Account != A.Goods && p.Account != A.Raw && p.Account != A.Energy
                    || !p.UnitBase.HasValue || p.Qty <= 0
                    || b.Lots.TryGetValue(p.Key, out var old) && (old.Account != p.Account || old.Type != p.Type))
                    return null;
                if (p.Key.StartsWith("item/", StringComparison.Ordinal) || p.Key.StartsWith("power/item/", StringComparison.Ordinal))
                {
                    if (!unique.Add(p.Key)) return null;
                    if (p.Account != A.Energy && stock.Count(i => Key(i) == p.Key) != 1) return null;
                    if (s.Filled.Any(i => Key(i) == p.Key)) continue;
                    if (b.Lots.ContainsKey(p.Key) || p.Qty != 1 && p.Account != A.Energy) return null;
                }
            }
            // Require known opening quantities for affected pools. A pack
            // that already contained unrecorded material must not absorb a
            // new share at a fabricated average cost.
            var totals = ComponentCounts(stock, new HashSet<string>(outputs.Select(p => p.Key)));
            foreach (var group in outputs.GroupBy(p => p.Key))
            {
                if (group.Select(p => p.Account).Distinct().Count() != 1
                    || !totals.TryGetValue(group.Key, out decimal quantity)) return null;
                b.Lots.TryGetValue(group.Key, out var old);
                if (quantity != (old?.Qty ?? 0) + group.Sum(p => p.Qty)) return null;
            }
            // Use the same relative BASE convention as a final dismantle.
            // The remaining body keeps a positive allocation weight even at
            // a zero quoted value and receives any final rounding residue.
            outputs.Add(s.Body);
            return outputs.ToArray();
        }

        static void EndStage(Salvage s, bool completed)
        {
            if (s == null || s != salvage) return;
            salvage = null;
            Observe("dismantle.stage", b =>
            {
                if (s.Owner != b || !s.Invalid && s.Units.Count == 0 && s.Reveal == null) return;
                var outputs = completed && s.Position == b.Journal.Count ? StageProducts(s) : null;
                if (outputs == null)
                {
                    b.Issue(b.Id("dismantle.review"), s.Body.Key);
                    return;
                }
                if (outputs.Length == 0) return;
                string job = b.Id("dismantle/stage");
                b.Start(b.Id("dismantle.stage.start"), job, s.Body);
                b.Finish(b.Id("dismantle.stage.finish"), job, outputs);
            });
        }

        [HarmonyPatch(typeof(RuinedMachineHelper), "OnScrewdriverUsed")]
        static class StageScrew
        {
            static void Prefix(GameItem __0, GameItem __1, out Salvage __state) =>
                __state = BeginPart(__0, __1, "nuts_metal");
            static void Postfix(Salvage __state) => EndStage(__state, true);
            static void Finalizer(Salvage __state) => EndStage(__state, false);
        }

        [HarmonyPatch(typeof(RuinedMachineHelper), "OnWelderUsed")]
        static class StagePanel
        {
            static void Prefix(GameItem __0, GameItem __1, out Salvage __state) =>
                __state = BeginPart(__0, __1, "scrap_metal");
            static void Postfix(Salvage __state) => EndStage(__state, true);
            static void Finalizer(Salvage __state) => EndStage(__state, false);
        }

        [HarmonyPatch(typeof(RuinedMachineHelper), "OnWireCutterUsed")]
        static class StageWire
        {
            static void Prefix(GameItem __0, GameItem __1, out Salvage __state) =>
                __state = BeginPart(__0, __1, "wire");
            static void Postfix(Salvage __state) => EndStage(__state, true);
            static void Finalizer(Salvage __state) => EndStage(__state, false);
        }

        [HarmonyPatch(typeof(RuinedMachineHelper), "OnWireSpoolerUsed")]
        static class StageSpool
        {
            static void Prefix(GameItem __0, GameItem __1, out Salvage __state) =>
                __state = BeginPart(__0, __1, "wire");
            static void Postfix(Salvage __state) => EndStage(__state, true);
            static void Finalizer(Salvage __state) => EndStage(__state, false);
        }

        [HarmonyPatch(typeof(RuinedMachineHelper), "PryAccessPanel")]
        static class StageAccess
        {
            static void Prefix(GameItem __0, GameItem __1, out Salvage __state) =>
                __state = BeginPart(__0, __1, "scrap_metal");
            static void Postfix(Salvage __state) => EndStage(__state, true);
            static void Finalizer(Salvage __state) => EndStage(__state, false);
        }

        [HarmonyPatch(typeof(RuinedMachineHelper), "RevealInternal")]
        static class StageInside
        {
            static void Prefix(GameItem __0, out Salvage __state) =>
                __state = BeginReveal(__0, "RUINED_MACHINE_REVEALED_TAG");
            static void Postfix(Salvage __state) => EndStage(__state, true);
            static void Finalizer(Salvage __state) => EndStage(__state, false);
        }

        [HarmonyPatch(typeof(RuinedMachineHelper), "RevealCache")]
        static class StageCache
        {
            static void Prefix(GameItem __0, out Salvage __state) =>
                __state = BeginReveal(__0, "RUINED_CACHE_REVEALED_TAG");
            static void Postfix(Salvage __state) => EndStage(__state, true);
            static void Finalizer(Salvage __state) => EndStage(__state, false);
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
                if (s == null || s.Body != null || s.Machine != __0) return;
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
                if (s.Tool != __0 || s.Origin != __1 || s.Current != null || s.Pending == null || __2 == null)
                { s.Invalid = true; return; }
                if (s.Body != null)
                {
                    // Partial actions roll their units individually. There is
                    // no whole-machine plan to replay or assume successful.
                    if (__2 != s.Material) { s.Invalid = true; return; }
                }
                else
                {
                    if (!s.Pending.TryGetValue(__2, out long left) || left <= 0) { s.Invalid = true; return; }
                    s.Pending[__2] = left - 1;
                }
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
                if (!(s.Body == null ? Destroyed(s.Machine) : Held(s.Machine))
                    || item == null || item.identifier != u.Id || item.parentInventory != null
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
