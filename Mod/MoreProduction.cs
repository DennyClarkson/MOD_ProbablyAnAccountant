using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using HarmonyLib;

namespace ProbablyAccountant
{
    // Require a complete physical match before posting either leg. Unknown
    // transformations remain visible to the common BASE inventory comparison.
    internal static class MoreProduction
    {
        class Scope
        {
            internal readonly Book Book = Main.Current;
            readonly int position = Main.Current.Journal.Count;
            internal bool Current(Book b) => b == Book && position == b.Journal.Count;
        }

        static bool Owned(GameItem item) => item is GameItemElement e && !e.IsDestroyed()
            && item.parentInventory != null && GeneralHelper.IsItemEffectivelyOwned(item);
        static bool Gone(GameItem item) => item is GameItemElement e && e.IsDestroyed()
            && item.parentInventory == null;
        static bool Tracked(Book b, IEnumerable<Part> inputs) => inputs.GroupBy(p => p.Key)
            .All(g => b.Lots.TryGetValue(g.Key, out var l) && l.Qty >= g.Sum(p => p.Qty));

        static void Make(Book b, string source, Part[] inputs, Part[] outputs, Entry power = null,
            Economy.NightCharge night = null)
        {
            if (inputs.Length == 0 || outputs.Length == 0) return;
            // The physical operation is complete. Start retains any traceable
            // input costs and marks shortages, even if one lot was never booked.
            var job = b.Id(source + "/batch");
            b.Start(b.Id(source + ".start"), job, inputs);
            if (power != null) b.ReclassifyPower(job, power);
            else night?.Assign(b, job);
            b.Finish(b.Id(source + ".finish"), job, outputs);
        }

        // The yield helpers can also be used for previews. Hold references only
        // for the enclosing action, including its placement and failure paths.
        sealed class Yield : Scope
        {
            internal GameItem Input;
            internal Part Part;
            internal string Source;
            internal readonly List<GameItem> Items = new List<GameItem>();
        }
        [ThreadStatic] static Yield active;

        static Yield Begin(GameItem input, string source)
        {
            if (active != null) return null;
            return active = Economy.Capture(source, () =>
            {
                if (!Owned(input) || input.FindAllChildItems().Count != 0) return null;
                return new Yield { Input = input, Part = Economy.Describe(input), Source = source };
            });
        }

        static void End(Yield s)
        {
            if (active == s) active = null;
        }

        static void Commit(Yield s)
        {
            if (s == null || active != s) return;
            End(s);
            Economy.Observe(s.Source, b =>
            {
                if (s.Part == null || s.Items.Count == 0 || !s.Current(b) || !Gone(s.Input) ||
                    s.Items.Distinct().Count() != s.Items.Count || !s.Items.All(Owned)) return;
                Make(b, s.Source, new[] { s.Part }, Economy.Parts(s.Items));
            });
        }

        static void Collect(GameItem source, List<GameItem> items)
        {
            if (active != null && active.Input == source && items != null)
                active.Items.AddRange(items);
        }

        [HarmonyPatch(typeof(HusbandryHelper), nameof(HusbandryHelper.CreateButcherCuts))]
        static class Cuts
        {
            static void Postfix(GameItem __0, List<GameItem> __result) => Collect(__0, __result);
        }

        [HarmonyPatch(typeof(AquacultureHelper), nameof(AquacultureHelper.CreateFilletPieces))]
        static class Pieces
        {
            static void Postfix(GameItem __0, List<GameItem> __result) => Collect(__0, __result);
        }

        [HarmonyPatch(typeof(HusbandryHelper), nameof(HusbandryHelper.OnButcher))]
        static class Butcher
        {
            static void Prefix(GameItem __0, out Yield __state) => __state = Begin(__0, "butcher");
            static void Postfix(Yield __state) => Commit(__state);
            static void Finalizer(Yield __state) => End(__state);
        }

        [HarmonyPatch(typeof(AquacultureHelper), nameof(AquacultureHelper.OnFillet))]
        static class Fillet
        {
            static void Prefix(GameItem __0, out Yield __state) => __state = Begin(__0, "fillet");
            static void Postfix(Yield __state) => Commit(__state);
            static void Finalizer(Yield __state) => End(__state);
        }

        [HarmonyPatch(typeof(MachineAutoButcher), "TryButcherAnimal")]
        static class AutoAnimal
        {
            static void Prefix(GameItem __0, out Yield __state) => __state = Begin(__0, "butcher.auto");
            static void Postfix(Yield __state) => Commit(__state);
            static void Finalizer(Yield __state) => End(__state);
        }

        [HarmonyPatch(typeof(MachineAutoButcher), "TryButcherFish")]
        static class AutoFish
        {
            static void Prefix(GameItem __0, out Yield __state) => __state = Begin(__0, "fillet.auto");
            static void Postfix(Yield __state) => Commit(__state);
            static void Finalizer(Yield __state) => End(__state);
        }

        internal static Entry MeteredPower(Book b, GameItem battery, int position, int beforeMeter)
        {
            // The meter runs inside this specific draw. Free supply, an
            // unrelated posting, or several postings cannot identify a cost.
            Entry power = null;
            if (position >= 0 && b.Journal.Count == position + 1)
            {
                var entry = b.Journal[position];
                // Supply settles inside DrawPowerSource. A stored-energy
                // draw is booked only by the subsequent meter read.
                bool converter = CurrentConverterHelper.IsCurrentConverter(battery);
                if (converter && beforeMeter == position + 1 && entry.Kind == Kind.Power
                        && entry.Id.StartsWith("converter#", StringComparison.Ordinal)
                    || !converter && beforeMeter == position && entry.Kind == Kind.Use
                        && entry.Id.StartsWith("power.draw#", StringComparison.Ordinal)
                        && entry.Lines.All(line => line.Item == "power/" + Economy.Key(battery)))
                    power = entry;
            }
            return power;
        }

        // Successful power draw and OnMachineActioned bracket one furnace
        // operation. Avoid patching compiler-generated delegates by name.
        sealed class Melt : Scope
        {
            internal Dictionary<GameItem, Part> Before;
            internal readonly Dictionary<GameItem, string> Offered = new Dictionary<GameItem, string>();
            internal int Frame;
            internal Entry Power;
            internal Economy.NightCharge Night;
        }
        static readonly ConditionalWeakTable<GameItem, Melt> melts = new ConditionalWeakTable<GameItem, Melt>();

        internal static void FurnacePowered(GameItem battery) => FurnacePowered(battery, -1, -1);

        internal static void FurnacePowered(GameItem battery, int position, int beforeMeter,
            Economy.NightCharge night = null)
        {
            Economy.Observe("furnace.before", b =>
            {
                var machine = Economy.Host(battery);
                if (machine?.identifier != "furnace") return;
                melts.Remove(machine);
                if (!Owned(machine)) return;
                var power = MeteredPower(b, battery, position, beforeMeter);
                melts.Add(machine, new Melt { Frame = UnityEngine.Time.frameCount,
                    Power = power, Night = night,
                    Before = machine.FindAllChildItems().Distinct().ToDictionary(x => x, Economy.Describe) });
            });
        }

        // The furnace tests space for just one product. EmporiumTryAdd may
        // route later units to a hopper or another shop inventory. Keep the
        // actual detached objects offered to this furnace, never a storewide
        // net increase in ingots or scrap.
        internal static void FurnaceOffer(GraphNodeStorage __0, GameItem __1)
        {
            if (!(__0 is GameInventory slot) || __1 == null ||
                __1.identifier != "metal_ingot" && __1.identifier != "scrap_metal") return;
            Economy.Observe("furnace.delivery", b =>
            {
                var machine = slot.GetParentItem();
                if (machine != null && melts.TryGetValue(machine, out var s)
                    && s.Current(b) && s.Frame == UnityEngine.Time.frameCount
                    && __1.parentInventory == null && !Gone(__1) && !s.Before.ContainsKey(__1)
                    && Economy.Quantity(__1) == 1)
                    s.Offered[__1] = __1.identifier;
            });
        }

        internal static void FurnaceComplete(GameItem machine)
        {
            if (machine == null) return;
            Economy.Observe("furnace", b =>
            {
                if (!melts.TryGetValue(machine, out var s)) return;
                melts.Remove(machine);
                if (!s.Current(b) || s.Frame != UnityEngine.Time.frameCount || !Owned(machine)) return;
                var now = new HashSet<GameItem>(machine.FindAllChildItems());
                HashSet<GameItem> stock = null;
                foreach (var pair in s.Offered)
                {
                    var item = pair.Key;
                    if (item.identifier != pair.Value || !Owned(item) || Economy.Quantity(item) != 1 ||
                        item.FindAllChildItems().Count != 0) return;
                    if (now.Contains(item)) continue;
                    if (stock == null) stock = new HashSet<GameItem>(Economy.Stock());
                    if (!stock.Contains(item)) return;
                    now.Add(item);
                }
                var inputs = new List<Part>();
                var outputs = new List<Part>();
                decimal junk = 0, metal = 0, flux = 0;
                foreach (var item in s.Before.Keys.Union(now))
                {
                    s.Before.TryGetValue(item, out var part);
                    decimal delta = (now.Contains(item) ? Economy.Quantity(item) : 0) - (part?.Qty ?? 0);
                    if (delta == 0) continue;
                    if (delta > 0)
                    {
                        if (!Owned(item) || s.Offered.Count != 0 && !s.Offered.ContainsKey(item)) return;
                        var output = Economy.Describe(item);
                        output.Qty = delta;
                        outputs.Add(output);
                        continue;
                    }
                    if (now.Contains(item) ? !Owned(item) : !Gone(item)) return;
                    switch (MaterialCompactorHelper.KindOfCompacted(item)?.materialId ?? part.Type)
                    {
                        case "junk": junk -= delta; break;
                        case "scrap_metal": case "common_ore": metal -= delta; break;
                        // Advanced flux provides the bonus without being spent.
                        case "flux_agent": flux -= delta; break;
                        default: return;
                    }
                    part.Qty = -delta;
                    inputs.Add(part);
                }
                decimal made = outputs.Sum(x => x.Qty);
                if (junk == 6 && metal == 0 && flux == 0 && made == 4 && outputs.All(x => x.Type == "scrap_metal")
                    || junk == 0 && flux <= 1 && (metal == 2 && made == 1 || metal == 3 && made == 2)
                        && outputs.All(x => x.Type == "metal_ingot"))
                    Make(b, "furnace", inputs.ToArray(), outputs.ToArray(), s.Power, s.Night);
            });
        }

        // Packaging is a one-unit transfer, including a new or exhausted pack.
        sealed class Transfer : Scope
        {
            internal GameItem Input;
            internal GameInventory Origin;
            internal Part From;
            internal long Value, Share;
            internal decimal Missing;
            internal string Loose;
            internal bool Dismantling;
            internal Func<IEnumerable<GameItem>> Targets;
            internal Dictionary<GameItem, (string Key, decimal Qty, long Value)> Before;
        }

        static Transfer Prepare(GameItem input, Func<IEnumerable<GameItem>> targets)
        {
            if (!Owned(input) || input.unitCount != 1 || input.FindAllChildItems().Count != 0) return null;
            var from = Economy.Describe(input);
            var loose = MaterialCompactorHelper.KindOfCompacted(input)?.materialId;
            if (from.Account != A.Raw && from.Account != A.Goods || input.unitValue < 0 ||
                input.IsTag(MaterialCompactorHelper.COMPACTED_TAG) != (loose != null) ||
                loose != null && input.ReadTagInt(MaterialCompactorHelper.COMPACTED_COUNT_INT) != from.Qty)
                return null;
            // Only estimate a shortfall for actual stock. A detached GiveYield
            // unit or a mod's temporary inventory cannot establish a receipt.
            Main.Current.Lots.TryGetValue(from.Key, out var lot);
            if (lot != null && (lot.Type != from.Type || lot.Account != from.Account)) return null;
            var missing = Math.Max(0, from.Qty - (lot?.Qty ?? 0));
            if (missing > 0 && !Economy.Stock().Contains(input)) return null;
            return new Transfer { Input = input, Origin = input.parentInventory, From = from, Targets = targets,
                Missing = missing, Value = input.unitValue, Share = input.unitValue / (long)from.Qty, Loose = loose,
                Before = targets().Distinct().ToDictionary(x => x, x => (Economy.Key(x), Economy.Quantity(x), (long)x.unitValue)) };
        }

        static void Move(Transfer s)
        {
            if (s == null) return;
            Economy.Observe("material.transfer", b =>
            {
                if (!s.Current(b) || Economy.Key(s.Input) != s.From.Key) return;
                // The game's integer ShareOf is extra evidence for a BASE
                // estimate. A modded price cannot change an existing cost.
                if (Gone(s.Input) ? s.From.Qty != 1 || s.Origin.childItems.Contains(s.Input) :
                    s.Loose == null || !Owned(s.Input) || s.Input.parentInventory != s.Origin ||
                    MaterialCompactorHelper.KindOfCompacted(s.Input)?.materialId != s.Loose ||
                    s.Input.ReadTagInt(MaterialCompactorHelper.COMPACTED_COUNT_INT) != s.From.Qty - 1 ||
                    Economy.Quantity(s.Input) != s.From.Qty - 1 ||
                    s.Missing > 0 && s.Input.unitValue != s.Value - s.Share) return;
                var now = new HashSet<GameItem>(s.Targets());
                if (s.Before.Keys.Any(x => !now.Contains(x))) return;
                Part to = null;
                GameItem received = null;
                foreach (var item in now)
                {
                    if (s.Before.TryGetValue(item, out var old) && old.Key != Economy.Key(item)) return;
                    var increase = Economy.Quantity(item) - old.Qty;
                    if (increase == 0) continue;
                    if (increase != 1 || to != null || !Owned(item)) return;
                    if (s.Loose == null)
                    {
                        if (MaterialCompactorHelper.KindOfCompacted(item)?.materialId != s.From.Type ||
                            item.ReadTagInt(MaterialCompactorHelper.COMPACTED_COUNT_INT) != old.Qty + 1 ||
                            s.Missing > 0 && item.unitValue - (decimal)old.Value != s.Share) return;
                    }
                    else if (item.identifier != s.Loose || s.Missing > 0 && item.unitValue != s.Share ||
                        item.IsTag(MaterialCompactorHelper.COMPACTED_TAG)) return;
                    received = item;
                    to = Economy.Describe(item);
                }
                if (to == null || to.Key == s.From.Key || to.Account != A.Raw && to.Account != A.Goods ||
                    b.Lots.TryGetValue(to.Key, out var dest) && (dest.Type != to.Type || dest.Account != to.Account))
                    return;
                // A pack can have arrived before its acquisition was booked.
                // Only the observed source's shortfall is proven here. Keep
                // the original cost of recorded units and flag the balancing
                // leg of the estimate, even when a later transfer empties it.
                if (s.Missing > 0)
                {
                    if (!Economy.Stock().Contains(received)) return;
                    s.From.Qty = s.Missing;
                    decimal? amount = s.From.UnitBase.HasValue ?
                        decimal.Round(s.From.UnitBase.Value * s.Missing, 2, MidpointRounding.AwayFromZero) : (decimal?)null;
                    b.BaseReceipt(b.Id("material.basis"), s.From, amount);
                }
                s.From.Qty = to.Qty = 1;
                b.Move(b.Id("material.transfer"), s.From, to);
            });
        }

        [HarmonyPatch(typeof(MaterialCompactorHelper), nameof(MaterialCompactorHelper.AddLooseTo))]
        static class Pack
        {
            static void Prefix(GameItem __0, GameItem __1, out Transfer __state) =>
                __state = Economy.Capture("material.pack", () =>
                    Owned(__1) && MaterialCompactorHelper.KindOfCompacted(__1)?.materialId == __0?.identifier
                        ? Prepare(__0, () => new[] { __1 }) : null);
            static void Postfix(Transfer __state) => Move(__state);
        }

        [HarmonyPatch(typeof(MaterialCompactorHelper), nameof(MaterialCompactorHelper.UseUnitOn))]
        static class PackedStashRepair
        {
            sealed class Repair : Scope
            {
                internal GameItem Pack, Stash;
                internal Economy.Conversion Module;
                internal GameInventory Origin;
                internal Part Before;
                internal int Repairs;
            }

            static void Prefix(GameItem __0, GameItem __1, out Repair __state) =>
                __state = Economy.Capture("stash.packed", () =>
                {
                    if (__0?.identifier == "common_electronic_tray" && __1?.identifier == "system_module_corrupt")
                    {
                        var module = Economy.Conversion.Begin(Economy.Conversion.Restore, __1, __0);
                        return module == null ? null : new Repair { Module = module };
                    }
                    if (__1 == null || !HiddenStashHelper.IsStash(__1) || !Owned(__1) || !Owned(__0)
                        || MaterialCompactorHelper.KindOfCompacted(__0)?.materialId != "scrap_metal") return null;
                    return new Repair {
                        Pack = __0, Stash = __1, Origin = __0.parentInventory, Before = Economy.Describe(__0),
                        Repairs = HiddenStashHelper.GetRepairs(__1)
                    };
                });

            static void Postfix(Repair __state) => Economy.Observe("stash.packed", b =>
            {
                var s = __state;
                if (s?.Module != null) { Economy.Conversion.End(s.Module, true); return; }
                if (s == null || !s.Current(b)) return;
                // The final unit destroys the pack with its count tag intact.
                decimal left = Gone(s.Pack) ? 0 : Owned(s.Pack) && s.Pack.parentInventory == s.Origin
                    && Economy.Key(s.Pack) == s.Before.Key && s.Pack.IsTag(MaterialCompactorHelper.COMPACTED_TAG)
                    ? MaterialCompactorHelper.GetCount(s.Pack) : -1;
                if (left == s.Before.Qty) return; // No repair or Tinkerer retained the material.
                if (left < 0 || left != s.Before.Qty - 1 || !Owned(s.Stash)
                    || HiddenStashHelper.GetRepairs(s.Stash) != s.Repairs + 1 || !Tracked(b, new[] { s.Before }))
                {
                    b.Issue(b.Id("afterhours.unmatched"), s.Before.Key);
                    return;
                }
                s.Before.Qty = 1;
                b.Use(b.Id("repair"), s.Before, A.Expense);
            });
            static void Finalizer(Repair __state) => Economy.Conversion.End(__state?.Module, false);
        }

        static Transfer IntoTool(GameItem tool, GameItem input) =>
            Economy.Capture("material.absorb", () =>
            {
                if (tool == null || input == null) return null;
                var grid = MaterialCompactorHelper.GetGrid(tool);
                if (grid == null) return null;
                string id = input.identifier;
                return Prepare(input, () => grid.childItems.Where(x =>
                    MaterialCompactorHelper.KindOfCompacted(x)?.materialId == id));
            });

        // Targeting a loose unit destroys it and calls TryPackUnit directly.
        // Failed insertion restores loose stock and has no matching pack gain.
        [HarmonyPatch(typeof(MaterialCompactorHelper), "OnToolTarget")]
        static class ToolPack
        {
            static void Prefix(GameItem __0, GameItem __1, out Transfer __state) =>
                __state = IntoTool(__0, __1);
            static void Postfix(Transfer __state) => Move(__state);
        }

        [HarmonyPatch(typeof(MaterialCompactorHelper), nameof(MaterialCompactorHelper.TryAbsorb))]
        static class Absorb
        {
            static void Prefix(GameItem __0, GameItem __1, out Transfer __state) =>
                __state = Economy.DismantleUnit(__0, __1) ? new Transfer { Dismantling = true } : IntoTool(__0, __1);
            static void Postfix(bool __result, Transfer __state)
            {
                if (__state?.Dismantling == true) Economy.DismantlePacked(__result);
                else if (__result) Move(__state);
            }
        }

        [HarmonyPatch(typeof(MaterialCompactorHelper), nameof(MaterialCompactorHelper.TakeOneOut))]
        static class Unpack
        {
            static void Prefix(GameItem __0, out Transfer __state) =>
                __state = Economy.Capture("material.unpack", () =>
                {
                    string id = MaterialCompactorHelper.KindOfCompacted(__0)?.materialId;
                    return id == null ? null : Prepare(__0, () => Economy.Stock().Where(x => x.identifier == id));
                });
            static void Postfix(Transfer __state) => Move(__state);
        }
    }
}
