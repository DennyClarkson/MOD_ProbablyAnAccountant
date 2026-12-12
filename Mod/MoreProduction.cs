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

        // FinishGrowing can run for a perennial. Only its caller removes an
        // exhausted plant. Deliver observes the actual seed copies after traits.
        [HarmonyPatch(typeof(HydroponicHelper), nameof(HydroponicHelper.ContinueGrowing))]
        static class Grow
        {
            // Most growth ticks deliver nothing. Defer all inventory reads
            // and valuation until a harvest actually emits its first item.
            static void Prefix(GameItem __0, out Yield __state)
            {
                __state = null;
                if (active == null && Main.Current != null && __0 != null)
                    active = __state = new Yield { Input = __0, Source = "harvest" };
            }
            static void Postfix(Yield __state) => Commit(__state);
            static void Finalizer(Yield __state) => End(__state);
        }

        [HarmonyPatch(typeof(PlantHarvest), "Deliver")]
        static class Deliver
        {
            static void Prefix(PlantHarvestContext __0, GameItem __1)
            {
                var s = active;
                if (s == null || s.Input != __0?.seed) return;
                if (s.Items.Count == 0)
                    s.Part = Economy.Capture("harvest.input", () => Owned(s.Input) &&
                        s.Input.FindAllChildItems().Count == 0 ? Economy.Describe(s.Input) : null);
                s.Items.Add(__1);
            }
        }

        // Successful power draw and OnMachineActioned bracket one furnace
        // operation. Avoid patching compiler-generated delegates by name.
        sealed class Melt : Scope
        {
            internal Dictionary<GameItem, Part> Before;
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
                melts.Add(machine, new Melt { Frame = UnityEngine.Time.frameCount,
                    Power = power, Night = night,
                    Before = machine.FindAllChildItems().Distinct().ToDictionary(x => x, Economy.Describe) });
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
                        if (!Owned(item)) return;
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
                        case "flux_agent": case "advanced_flux_agent": flux -= delta; break;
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
            internal Part From;
            internal Func<IEnumerable<GameItem>> Targets;
            internal Dictionary<GameItem, decimal> Before;
        }

        static Transfer Prepare(GameItem input, Func<IEnumerable<GameItem>> targets)
        {
            if (!Owned(input)) return null;
            return new Transfer { Input = input, From = Economy.Describe(input), Targets = targets,
                Before = targets().Distinct().ToDictionary(x => x, Economy.Quantity) };
        }

        static void Move(Transfer s)
        {
            if (s == null) return;
            Economy.Observe("material.transfer", b =>
            {
                if (!s.Current(b)) return;
                if (Gone(s.Input) ? s.From.Qty != 1 : !Owned(s.Input) || Economy.Quantity(s.Input) != s.From.Qty - 1) return;
                var now = new HashSet<GameItem>(s.Targets());
                if (s.Before.Keys.Any(x => !now.Contains(x))) return;
                Part to = null;
                foreach (var item in now)
                {
                    s.Before.TryGetValue(item, out decimal qty);
                    var increase = Economy.Quantity(item) - qty;
                    if (increase == 0) continue;
                    if (increase != 1 || to != null || !Owned(item)) return;
                    to = Economy.Describe(item);
                }
                if (to == null) return;
                s.From.Qty = to.Qty = 1;
                if (Tracked(b, new[] { s.From })) b.Move(b.Id("material.transfer"), s.From, to);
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

        [HarmonyPatch(typeof(MaterialCompactorHelper), nameof(MaterialCompactorHelper.TryAbsorb))]
        static class Absorb
        {
            static void Prefix(GameItem __0, GameItem __1, out Transfer __state) =>
                __state = Economy.Capture("material.absorb", () =>
                {
                    var grid = MaterialCompactorHelper.GetGrid(__0);
                    if (grid == null || __1 == null) return null;
                    string id = __1.identifier;
                    return Prepare(__1, () => grid.childItems.Where(x =>
                        MaterialCompactorHelper.KindOfCompacted(x)?.materialId == id));
                });
            static void Postfix(bool __result, Transfer __state) { if (__result) Move(__state); }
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
