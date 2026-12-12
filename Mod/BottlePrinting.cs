using System;
using HarmonyLib;

namespace ProbablyAccountant
{
    internal static partial class Economy
    {
        // The bottle printer has a power slot and an output grid, no material
        // tray. Its buttons check power, make one shabby empty bottle, place
        // it, then draw. Follow those public calls without patching a closure.
        sealed class BottleRun
        {
            internal readonly Book Owner = Main.Current;
            internal readonly int Day = Main.Current.Day, Position = Main.Current.Journal.Count;
            internal readonly int Frame = UnityEngine.Time.frameCount, CashBefore = Cash;
            internal GameItem Machine, Source, Bottle;
            internal GameGridInventory Grid;
            internal string Key;
            internal int Units, Before;
            internal bool Drawing, Supplied;

            internal bool Current(Book b) => b == Owner && b.Day == Day && Frame == UnityEngine.Time.frameCount;

            internal bool Delivered(Book b) => Current(b) && Held(Machine) && Held(Source)
                && Machine.identifier == "bottle_printer" && Host(Source) == Machine
                && MachineHelper.GetBatterySlot(Machine)?.childItem == Source
                && MachineHelper.GetSlot(Machine, 1) == Grid && Grid.childItems.Count == Before + 1
                && Held(Bottle) && Bottle.parentInventory == Grid && Grid.childItems.Contains(Bottle)
                && Bottle.unitCount == 1 && Economy.Key(Bottle) == Key && !b.Lots.ContainsKey(Key)
                && Bottle.IsTag(WaterHelper.LIQUID_CONTAINER_TAG) && WaterHelper.GetCurrentCapacityUL(Bottle) == 0
                && Bottle.FindAllChildItems().Count == 0;
        }

        [ThreadStatic] static BottleRun bottleRun;

        [HarmonyPatch(typeof(PowerHelper), nameof(PowerHelper.CanDrawPowerSource))]
        static class BottleCheck
        {
            static void Postfix(GameItem __0, int __1, bool __result)
            {
                bottleRun = null;
                if (!__result || __0 == null || __1 <= 0) return;
                bottleRun = Capture("print.bottle", () =>
                {
                    var machine = Host(__0);
                    if (machine?.identifier != "bottle_printer" || !Held(machine) || !Held(__0)
                        || MachineHelper.GetBatterySlot(machine)?.childItem != __0
                        || !(MachineHelper.GetSlot(machine, 1) is GameGridInventory grid)) return null;
                    return new BottleRun { Machine = machine, Source = __0, Units = __1,
                        Grid = grid, Before = grid.childItems.Count };
                });
            }
        }

        [HarmonyPatch(typeof(ItemFeatureHelper), nameof(ItemFeatureHelper.SetShabby))]
        static class BottleCreated
        {
            static void Postfix(GameItem __result)
            {
                var s = bottleRun;
                if (s == null) return;
                bottleRun = null;
                Observe("print.bottle", b =>
                {
                    var item = __result;
                    if (!s.Current(b) || s.Bottle != null || item == null || item.parentInventory != null
                        || item.uniqueId <= 0 || Stackable(item) || item.IsTag("BOUGHT_PRICE_TAG")
                        || item.identifier != "small_bottled_water" && item.identifier != "bottled_water"
                            && item.identifier != "large_bottled_water") return;
                    s.Bottle = item;
                    s.Key = Key(item);
                    bottleRun = s;
                });
            }
        }

        static void BeforeBottleDraw(PowerReading meter)
        {
            var s = bottleRun;
            bottleRun = null;
            if (s == null || s.Drawing || meter == null || s.Source != meter.Source || s.Position != meter.Position) return;
            Observe("print.bottle", b =>
            {
                if (!s.Delivered(b)) return;
                s.Drawing = true;
                meter.Bottle = bottleRun = s;
            });
        }

        // Converter entries have no item key. Require the enclosing draw's
        // own successful Supply, even when the reactor paid the whole bill.
        static void BottleSupply(GameItem source, int cash)
        {
            var s = bottleRun;
            if (s == null || !s.Drawing) return;
            if (s.Supplied || source != s.Source || cash != s.CashBefore) bottleRun = null;
            else s.Supplied = true;
        }

        static void FinishBottle(PowerReading meter, int units, int beforeMeter)
        {
            var s = meter.Bottle;
            if (s == null || s != bottleRun) return;
            bottleRun = null;
            Observe("print.bottle", b =>
            {
                if (units != s.Units || !s.Delivered(b)) return;
                var power = MoreProduction.MeteredPower(b, s.Source, s.Position, beforeMeter);
                // A converter covered by store energy and a hypertech battery
                // have no incremental cost. An unreadable cell is not free.
                bool converter = CurrentConverterHelper.IsCurrentConverter(s.Source);
                bool free = b.Journal.Count == s.Position && s.CashBefore == Cash
                    && (HypertechBatteryHelper.IsHypertechBattery(s.Source) || converter);
                if (converter != s.Supplied || power == null && !free)
                {
                    b.Issue(b.Id("print.bottle.check"), s.Key);
                    return;
                }
                var output = Describe(s.Bottle);
                string job = b.Id("print.bottle");
                b.Start(b.Id("print.bottle.start"), job);
                if (power != null && !b.ReclassifyPower(job, power))
                {
                    ClearPrint(b, job, A.Suspense);
                    b.Issue(b.Id("print.bottle.check"), s.Key);
                    return;
                }
                b.Finish(b.Id("print.bottle.finish"), job, output);
            });
        }
    }
}
