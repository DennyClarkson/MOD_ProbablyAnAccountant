using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;

namespace ProbablyAccountant
{
    internal static partial class Economy
    {
        sealed class Growth
        {
            internal readonly Book Owner = Main.Current;
            internal int Position = Main.Current.Journal.Count;
            internal readonly int Frame = UnityEngine.Time.frameCount;
            internal GameItem Machine, Seed, Source, Bottle;
            internal Part Input;
            internal string Job, BottleKey, Water;
            internal int Before, Volume;
            internal decimal LiquidShare, Fraction;
            internal Entry Power;
            internal NightCharge Night;
            internal bool Invalid, Restart, WaterSeen, WaterMissing;
            internal readonly Dictionary<GameItem, int> Output = new Dictionary<GameItem, int>();
            internal bool Current(Book b) => Owner == b && Position == b.Journal.Count &&
                Frame == UnityEngine.Time.frameCount && Held(Machine);
        }

        [ThreadStatic] static Growth drawing, powered, growing;
        static void ResetGrowing() => drawing = powered = growing = null;

        static string GrowJob(GameItem machine, GameItem seed) =>
            machine.uniqueId > 0 && seed.uniqueId > 0 ? "grow/" + machine.uniqueId + "/" + seed.uniqueId : null;

        static bool InSlot(GameItem machine, GameItem seed) => Held(machine) && Held(seed) &&
            MachineHydroponic.GetInputSlot(machine)?.childItem == seed && Host(seed) == machine;

        static int Progress(GameItem seed) => seed.ReadTagInt(HydroponicHelper.GROWING_PROGRESS_INT);

        // One original cycle draws before ContinueGrowing. Keep the measured
        // expense only through the immediate hand-off to that same seed.
        [HarmonyPatch(typeof(MachineHelper), nameof(MachineHelper.TryDrawCyclePower))]
        static class GrowDraw
        {
            static void Prefix(GameItem __0, GameSlotInventory __1, out Growth __state)
            {
                powered = __state = null;
                if (drawing != null) { drawing.Invalid = true; return; }
                drawing = __state = Capture("harvest.power", () =>
                {
                    if (__0?.identifier != "hydroponic" || __1 == null ||
                        MachineHelper.GetBatterySlot(__0) != __1 || !Held(__1.childItem)) return null;
                    var seed = MachineHydroponic.GetInputSlot(__0)?.childItem;
                    return InSlot(__0, seed) ? new Growth { Machine = __0, Seed = seed, Source = __1.childItem } : null;
                });
            }
            static void Postfix(bool __result, Growth __state)
            {
                if (__result && __state != null && drawing == __state && !__state.Invalid &&
                    (__state.Power != null || __state.Night != null)) powered = __state;
            }
            static void Finalizer(Growth __state) { if (drawing == __state) drawing = null; }
        }

        static void GrowingPower(GameItem source, int position, int beforeMeter, NightCharge night)
        {
            var s = drawing;
            if (s == null) return;
            Observe("harvest.power", b =>
            {
                if (s.Owner != b || s.Source != source || s.Position != position ||
                    s.Power != null || s.Night != null) { s.Invalid = true; return; }
                s.Power = MoreProduction.MeteredPower(b, source, position, beforeMeter);
                s.Night = night;
                s.Position = b.Journal.Count;
            });
        }

        [HarmonyPatch(typeof(HydroponicHelper), nameof(HydroponicHelper.ContinueGrowing))]
        static class Grow
        {
            static void Prefix(GameItem __0, GameItem __2, out Growth __state)
            {
                var draw = powered;
                powered = __state = null;
                if (growing != null) { growing.Invalid = true; return; }
                growing = __state = Capture("harvest.input", () =>
                {
                    if (__2?.identifier != "hydroponic" || !InSlot(__2, __0) ||
                        __0.FindAllChildItems().Count != 0 || !HydroponicHelper.IsGrowingSeed(__0) ||
                        __0.ReadTagInt(HydroponicHelper.ASSOCIATED_HYDROPONIC_ID) != __2.uniqueId) return null;
                    var s = new Growth { Machine = __2, Seed = __0, Job = GrowJob(__2, __0),
                        Before = Progress(__0), Input = Describe(__0) };
                    if (draw != null && draw.Machine == __2 && draw.Seed == __0 && draw.Current(s.Owner) &&
                        Held(draw.Source) && MachineHelper.GetBatterySlot(__2)?.childItem == draw.Source)
                    { s.Power = draw.Power; s.Night = draw.Night; }
                    return s;
                });
            }

            static void Postfix(Growth __state)
            {
                if (__state == null || growing != __state) return;
                growing = null;
                Observe("harvest", b => SettleGrowth(b, __state));
            }

            static void Finalizer(Growth __state)
            {
                if (__state == null || growing != __state) return;
                growing = null;
                Observe("harvest.aborted", b =>
                {
                    if (__state.Owner == b) PendingGrowth(b, __state.Job);
                });
            }
        }

        [HarmonyPatch(typeof(MachineHydroponic), nameof(MachineHydroponic.HandleWaterConsumption))]
        static class GrowWater
        {
            static void Prefix(GameItem __0)
            {
                var s = growing;
                if (s == null) return;
                if (s.Machine != __0 || s.WaterSeen) { s.Invalid = true; return; }
                s.WaterSeen = s.WaterMissing = true;
                Observe("harvest.water", b =>
                {
                    var bottle = MachineHydroponic.GetWaterSlotItem(__0);
                    if (!s.Current(b) || !Held(bottle) || Host(bottle) != __0 || Quantity(bottle) != 1 ||
                        bottle.uniqueId <= 0 || !Key(bottle).StartsWith("item/", StringComparison.Ordinal) ||
                        bottle.FindAllChildItems().Count != 0) return;
                    var share = b.LiquidShare(Key(bottle), bottle.IsTag(WineHelper.WINE_CONTAINER_TAG) ? 0 : bottle.unitValue,
                        Describe(bottle).Weight, out _);
                    if (!share.HasValue) return;
                    s.Bottle = bottle;
                    s.BottleKey = Key(bottle);
                    s.Volume = WaterHelper.GetCurrentCapacityUL(bottle);
                    s.LiquidShare = share.Value;
                });
            }

            static void Postfix(GameItem __0)
            {
                var s = growing;
                if (s == null || s.Invalid || s.Bottle == null || s.Machine != __0) return;
                Observe("harvest.water", b =>
                {
                    if (!s.Current(b) || !Held(s.Bottle) || MachineHydroponic.GetWaterSlotItem(__0) != s.Bottle ||
                        s.BottleKey != Key(s.Bottle) || Quantity(s.Bottle) != 1) return;
                    int used = s.Volume - WaterHelper.GetCurrentCapacityUL(s.Bottle);
                    if (used <= 0 || used > s.Volume) return;
                    s.Water = s.BottleKey;
                    s.Fraction = s.LiquidShare * used / s.Volume;
                    s.WaterMissing = false;
                });
            }
        }

        [HarmonyPatch(typeof(PlantHarvest), "Deliver")]
        static class Deliver
        {
            static void Prefix(PlantHarvestContext __0, GameItem __1)
            {
                var s = growing;
                if (s == null) return;
                Observe("harvest.output", b =>
                {
                    if (__0?.seed != s.Seed || __0.hydroponic != s.Machine || __0.output == null ||
                        __0.output != MachineHydroponic.GetOutputSlot(s.Machine) ||
                        __1 == null || __1.unitCount <= 0 || __1.parentInventory != null || __1 == s.Seed ||
                        s.Output.ContainsKey(__1)) s.Invalid = true;
                    else s.Output.Add(__1, __1.unitCount);
                });
            }
        }

        [HarmonyPatch(typeof(HydroponicHelper), nameof(HydroponicHelper.StartNextFruitingCycle))]
        static class Restart
        {
            static void Postfix(GameItem __0, GameItem __1)
            {
                var s = growing;
                if (s == null) return;
                if (s.Seed != __0 || s.Machine != __1 || s.Restart) s.Invalid = true;
                else s.Restart = true;
            }
        }

        static void PendingGrowth(Book b, string job)
        {
            if (job != null && b.Lots.TryGetValue(job, out var work) && work.Account == A.Wip)
                b.Use(b.Id("harvest.pending"), new Part(job, job, work.Qty, 1, A.Wip), A.Suspense);
            b.Issue(b.Id("harvest.review"), job);
        }

        static bool NewOutput(Book b, GameItem item)
        {
            if (!Held(item)) return false;
            var key = Key(item);
            return !key.StartsWith("item/", StringComparison.Ordinal) || !b.Lots.ContainsKey(key);
        }

        static void SettleGrowth(Book b, Growth s)
        {
            if (s.Owner != b) return;
            bool spent = Destroyed(s.Seed);
            bool complete = spent || s.Restart;
            if (!s.Current(b) || s.Job != GrowJob(s.Machine, s.Seed) ||
                (spent ? s.Restart : !InSlot(s.Machine, s.Seed)) ||
                s.Restart && Progress(s.Seed) != 0)
            { PendingGrowth(b, s.Job); return; }

            int after = complete ? 1 : Progress(s.Seed);
            if (s.Invalid || complete != (s.Output.Count > 0) ||
                s.Output.Any(p => p.Key.unitCount != p.Value || !Bundle(p.Key).All(x => NewOutput(b, x))) ||
                !complete && (s.Job == null || after <= s.Before && s.Water != null))
            {
                // The measured bottle fraction is no longer in stock, even
                // when a missing delivery prevents attribution to the outputs.
                string pending = s.Job ?? b.Id("harvest/batch");
                if (s.Water != null) b.GrowInput(pending, 1, null, s.Water, s.Fraction, true);
                PendingGrowth(b, pending);
                return;
            }
            if (!complete && after <= s.Before) return;
            // Without durable identities, a same-call harvest can still use
            // its seed. Never carry a pooled or unnumbered batch across nights.
            string job = s.Job ?? b.Id("harvest/batch");
            if (b.Lots.TryGetValue(job, out var previous) && previous.Qty != s.Before)
                PendingGrowth(b, job);
            bool partial = s.WaterMissing || s.Before > 0 && !b.Lots.ContainsKey(job);
            if (!spent && s.Water == null && s.Power == null && s.Night == null && !b.Lots.ContainsKey(job))
                partial = true;
            var outputs = complete ? Parts(s.Output.Keys) : null;
            b.GrowInput(job, after, spent ? s.Input : null, s.Water, s.Fraction, partial);
            if (s.Power != null) b.ReclassifyPower(job, s.Power);
            else s.Night?.Assign(b, job);
            if (complete) b.Finish(b.Id("harvest.finish"), job, outputs);
        }

        [HarmonyPatch(typeof(HydroponicHelper), nameof(HydroponicHelper.RemovePlantFromHydroponic))]
        static class ClearPlant
        {
            static void Prefix(GameItem __0, out Growth __state) => __state = Capture("harvest.clear", () =>
            {
                if (__0?.identifier != "hydroponic" || growing != null) return null;
                var seed = MachineHydroponic.GetInputSlot(__0)?.childItem;
                return !InSlot(__0, seed) || seed.FindAllChildItems().Count != 0 ? null :
                    new Growth { Machine = __0, Seed = seed, Input = Describe(seed),
                        Job = GrowJob(__0, seed), Before = Progress(seed) };
            });

            static void Postfix(Growth __state) => Observe("harvest.clear", b =>
            {
                var s = __state;
                if (s == null || !s.Current(b) || !Destroyed(s.Seed)) return;
                b.Use(b.Id("harvest.clear"), s.Input, A.Loss);
                if (s.Job == null || !b.Lots.TryGetValue(s.Job, out var work)) return;
                if (work.Qty != s.Before) PendingGrowth(b, s.Job);
                else b.Use(b.Id("harvest.clear"), new Part(s.Job, s.Job, work.Qty, 1, A.Wip), A.Loss);
            });
        }

        static void ReviewGrowing(Book b, IEnumerable<GameItem> stock)
        {
            var jobs = b.Lots.Where(x => x.Value.Account == A.Wip &&
                x.Key.StartsWith("grow/", StringComparison.Ordinal)).ToArray();
            if (jobs.Length == 0) return;
            var current = new Dictionary<string, int>();
            foreach (var machine in stock.Where(x => x.identifier == "hydroponic"))
            {
                var seed = Capture("harvest.audit", () => MachineHydroponic.GetInputSlot(machine)?.childItem);
                if (!InSlot(machine, seed) || !HydroponicHelper.IsGrowingSeed(seed) ||
                    seed.ReadTagInt(HydroponicHelper.ASSOCIATED_HYDROPONIC_ID) != machine.uniqueId) continue;
                string job = GrowJob(machine, seed);
                if (job != null) current[job] = current.ContainsKey(job) ? -1 : Progress(seed);
            }
            foreach (var job in jobs)
                if (!current.TryGetValue(job.Key, out int actual) || actual != job.Value.Qty)
                    PendingGrowth(b, job.Key);
        }
    }
}
