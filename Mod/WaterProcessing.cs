using System;
using HarmonyLib;

namespace ProbablyAccountant
{
    internal static partial class Economy
    {
        // Both machines run after service settlement inside EndNight. Their
        // operation orders differ. A collector draws before filling, whereas
        // a purifier draws after the contaminants have been replaced by water.
        sealed class WaterRun
        {
            internal readonly Book Owner = Main.Current;
            internal readonly int Day = Main.Current.Day, Frame = UnityEngine.Time.frameCount;
            internal int Position = Main.Current.Journal.Count;
            internal GameItem Machine, Source, Bottle;
            internal Part Body;
            internal decimal LiquidValue;
            internal int Before, Volume, Water, Organic;
            internal bool Purify, Changed, Ambiguous, Powered, ValidBody;
            internal Entry Stored;
            internal NightCharge Night;

            internal bool Current(Book b) => b == Owner && Day == b.Day && Frame == UnityEngine.Time.frameCount
                && b == nightOwner && CurrentConverterHelper.isNightCycle;

            internal bool Present(Book b) => Current(b) && Held(Machine) && Held(Source) && Held(Bottle)
                && Machine.identifier == (Purify ? "water_purifier" : "moisture_farm")
                && Host(Source) == Machine && MachineHelper.GetBatterySlot(Machine)?.childItem == Source
                && Host(Bottle) == Machine && Container(Machine) == Bottle && Key(Bottle) == Body.Key
                && Bottle.unitCount == 1 && Bottle.IsTag(WaterHelper.LIQUID_CONTAINER_TAG);

            internal bool Matches(Book b) => Present(b) && Position == b.Journal.Count
                && WaterHelper.GetCurrentCapacityUL(Bottle) == Volume && (!Purify || Component(Bottle, "water") == Water);
        }

        [ThreadStatic] static WaterRun waterRun;

        static GameItem Container(GameItem machine) =>
            (MachineHelper.GetSlot(machine, 2) as GameSlotInventory)?.childItem;

        static int Component(GameItem item, string id) => item.ReadTagInt(Liquid.GetCurrentPartFromId(id));

        static WaterRun ReadWater(GameItem machine, GameItem bottle, bool purify)
        {
            if (!Held(machine) || !Held(bottle) || !bottle.IsTag(WaterHelper.LIQUID_CONTAINER_TAG)) return null;
            var s = new WaterRun { Machine = machine, Bottle = bottle, Purify = purify,
                Source = MachineHelper.GetBatterySlot(machine)?.childItem, Body = Describe(bottle),
                LiquidValue = bottle.unitValue, Before = WaterHelper.GetCurrentCapacityUL(bottle) };
            s.Volume = s.Before;
            if (!s.Present(s.Owner) || s.Volume < 0) return null;
            s.ValidBody = bottle.uniqueId > 0 && !Stackable(bottle) && s.Body.Account == A.Goods
                && (!bottle.IsTag(WineHelper.WINE_CONTAINER_TAG) || bottle.IsTag(WineHelper.WINE_CONTAINER_STATE)
                    && bottle.ReadTagInt(WineHelper.WINE_CONTAINER_STATE) == 0);
            if (purify)
            {
                s.Water = Component(bottle, "water");
                if (GutterflowPressHelper.IsInstalled(machine)) s.Organic = Component(bottle, "organic_waste");
            }
            else s.Ambiguous |= WaterHelper.GetFilterItem(bottle) != null;
            return s;
        }

        [HarmonyPatch(typeof(MachinePurifier), nameof(MachinePurifier.PurifyContainer))]
        static class Purify
        {
            static void Prefix(GameItem __0, GameItem __1, bool __2, out WaterRun __state)
            {
                waterRun = __state = null;
                if (__2 || !CurrentConverterHelper.isNightCycle || nightOwner == null) return;
                __state = Capture("water.check", () => ReadWater(__0, __1, true));
            }

            static void Postfix(int __result, WaterRun __state)
            {
                var s = __state;
                if (s == null || __result <= 0 || s.Changed) return;
                Observe("water.check", b =>
                {
                    if (!s.Present(b)) return;
                    int water = Component(s.Bottle, "water");
                    s.Volume = WaterHelper.GetCurrentCapacityUL(s.Bottle);
                    s.Ambiguous |= s.Water <= 0 || water > s.Volume || water - s.Water != __result
                        || s.Volume != s.Before
                        || s.Organic > 0 && Component(s.Bottle, "organic_waste") != s.Organic;
                    s.Water = water;
                    s.Changed = true;
                    waterRun = s;
                });
            }
        }

        static void BeforeWaterDraw(PowerReading meter)
        {
            var prior = waterRun;
            waterRun = null;
            if (meter == null || nightOwner != meter.Owner || !CurrentConverterHelper.isNightCycle) return;
            meter.Water = Capture("water.check", () =>
            {
                var machine = Host(meter.Source);
                if (machine?.identifier == "moisture_farm")
                    return ReadWater(machine, Container(machine), false);
                return prior != null && prior.Purify && !prior.Powered && prior.Source == meter.Source &&
                    prior.Matches(meter.Owner) ? prior : null;
            });
        }

        static void WaterPowered(PowerReading meter, int beforeMeter, NightCharge night, bool success = true)
        {
            var s = meter.Water;
            if (s == null || s.Source != meter.Source) return;
            Observe("water.check", b =>
            {
                if (!s.Present(b)) return;
                s.Stored = MoreProduction.MeteredPower(b, s.Source, meter.Position, beforeMeter);
                s.Night = night;
                s.Ambiguous |= !success || s.Stored == null && b.Journal.Count != meter.Position;
                s.Position = b.Journal.Count;
                s.Powered = true;
                waterRun = s;
            });
        }

        // The temporary water_jug inside Fill is never an inventory input.
        // Track only the seated destination, including a capacity-limited fill.
        [HarmonyPatch(typeof(MachineMoistureFarm), nameof(MachineMoistureFarm.Fill))]
        static class Moisture
        {
            static void Prefix(GameItem __1, out WaterRun __state)
            {
                var s = waterRun;
                waterRun = __state = null;
                if (s == null || s.Purify || s.Changed || s.Bottle != __1) return;
                __state = Capture("water.check", () => s.Matches(Main.Current) ? s : null);
            }

            static void Postfix(int __2, WaterRun __state)
            {
                var s = __state;
                if (s == null || s.Changed) return;
                Observe("water.check", b =>
                {
                    if (!s.Present(b)) return;
                    s.Volume = WaterHelper.GetCurrentCapacityUL(s.Bottle);
                    s.Ambiguous |= s.Volume <= s.Before || s.Volume - s.Before > __2;
                    s.Changed = true;
                    waterRun = s;
                });
            }
        }

        internal static void WaterComplete(GameItem machine)
        {
            var s = waterRun;
            waterRun = null;
            if (s == null || s.Machine != machine || !s.Powered || !s.Changed) return;
            Observe("water.check", b =>
            {
                if (!s.Current(b)) return;
                var night = s.Night;
                decimal? amount = HypertechBatteryHelper.IsHypertechBattery(s.Source) ? 0m : night?.Amount;
                if (!s.ValidBody || !s.Matches(b) || (s.Purify ? s.Volume != s.Before : s.Volume <= s.Before))
                {
                    b.Issue(b.Id("water.check"), s.Body.Key);
                    return;
                }
                if (s.Ambiguous || !b.ProcessWater(s.Body, s.Before, s.LiquidValue, s.Purify, s.Stored,
                        night?.Invoice, night?.Row ?? -1, amount, night?.Split == true))
                    b.ReviewWater(s.Body, s.Before, s.LiquidValue);
            });
        }
    }
}
