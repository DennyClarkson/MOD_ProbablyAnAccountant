using System;
using System.Linq;

namespace ProbablyAccountant
{
    static class ItemFeatureHelper { public static void SetShabby() { } }

    static partial class AdapterTests
    {
        sealed class BottlePrinter
        {
            internal readonly GameItem Device, Source;
            internal BottlePrinter(string source = "battery", int id = 300)
            {
                Device = Stock.Add("bottle_printer", uniqueId: id);
                Device.machine = true;
                Device.batterySlot = new GameSlotInventory { parent = Device };
                Device.outputSlot = new GameGridInventory { parent = Device };
                Source = Device.batterySlot.Add(source, uniqueId: id + 1);
                EmporiumEntry.Instance.aliases.Add(Source);
                var b = Main.Current;
                b.Gift(b.Id("machine"), Economy.Describe(Device));
                b.Gift(b.Id("source"), Economy.Describe(Source));
                if (source != "battery") return;
                Source.charge = 20;
                Store.playerCash -= 15;
                b.Buy(b.Id("charge"), 15, Economy.Components(Source).Single(p => p.Account == A.Energy));
            }

            internal GameItem Place(string type, int units, int id, bool allowed = true)
            {
                CraftHook("BottleCheck", "Postfix", Source, units, allowed);
                var bottle = new GameItemElement { identifier = type, uniqueId = id, unitCount = 1, containerPrice = 99 };
                bottle.tags[WaterHelper.LIQUID_CONTAINER_TAG] = 1;
                CraftHook("BottleCreated", "Postfix", bottle);
                bottle.MoveTo(Device.outputSlot);
                EmporiumEntry.Instance.aliases.Add(bottle);
                return bottle;
            }

            internal void Draw(int units, int spent, bool success = true, Action during = null)
            {
                object[] state = { Source, null };
                CraftHook("BatteryDraw", "Prefix", state);
                if (CurrentConverterHelper.IsCurrentConverter(Source))
                {
                    object[] supply = { null };
                    CraftHook("Converter", "Prefix", supply);
                    Store.playerCash -= spent;
                    CraftHook("Converter", "Postfix", Source, success, supply[0]);
                }
                else Source.charge -= spent;
                during?.Invoke();
                CraftHook("BatteryDraw", "Postfix", Source, units, success, state[1]);
                CraftHook("BatteryDraw", "Postfix", Source, units, success, state[1]);
                CraftHook("BatteryDraw", "Finalizer", state[1]);
            }
        }

        static void BottlePrintingReplay()
        {
            var b = Start();
            var p = new BottlePrinter();
            var small = p.Place("small_bottled_water", 4, 400);
            p.Draw(4, 4);
            var normal = p.Place("bottled_water", 5, 401);
            p.Draw(5, 5);
            var large = p.Place("large_bottled_water", 9, 402);
            p.Draw(9, 8);
            Economy.Audit(b);
            Check(b.Lots[Economy.Key(small)].Net == 3 && b.Lots[Economy.Key(normal)].Net == 3.75m
                && b.Lots[Economy.Key(large)].Net == 6 && b.Balance(A.Energy) == 2.25m && b.Balance(A.Wip) == 0
                && b.Balance(A.Expense) == 0 && b.Balance(A.Suspense) == 0 && b.Cash == Store.playerCash
                && b.Journal.Count(e => e.Kind == Kind.Finish) == 3 && b.Journal.All(e => e.Kind != Kind.Base),
                "three bottle sizes use the actual cell delta once and survive inventory audit without BASE");
            b.Close(1, Store.playerCash);
            b = Reload(b);
            var r = new Report(b, 1, 1);
            Check(r.Power == 12.75m && r.Production == 12.75m && r.Expenses == 0 && r.Operating == -15
                && r.BridgeCheck == 0 && r.CashCheck == 0 && r.PositionCheck == 0
                && b.Lots[Economy.Key(large)].Net == 6, "bottle printing restores production, power and cash once");

            var printed = Economy.Describe(small);
            var jug = new Part("item/500/water_jug", "water_jug", 1, 10);
            b.Buy("jug", 10, jug);
            Check(b.Pour(jug, printed, true, 1, 2, 8, null) && b.Lots[printed.Key].Estimated
                && b.Pour(printed, null, false, 1, 1, 0, null) && b.Journal.Last().Estimated
                && !b.Lots[printed.Key].Estimated && b.Lots[printed.Key].Net == 3,
                "printing proves an empty shell even after a subsequent estimated fill is drained");

            b = Start();
            p = new BottlePrinter("converter");
            Store.playerCash -= 7;
            CraftHook("Service", "Postfix", StoreService.POWER_SERVICE, 7);
            normal = p.Place("bottled_water", 5, 410);
            p.Draw(5, 2);
            small = p.Place("small_bottled_water", 4, 411);
            p.Draw(4, 0);
            var h = new BottlePrinter("energy_credit_hyp", 330);
            large = h.Place("large_bottled_water", 9, 412);
            h.Draw(9, 0);
            Economy.Audit(b);
            Check(b.Lots[Economy.Key(normal)].Net == 2 && b.Lots[Economy.Key(small)].Net == 0
                && b.Lots[Economy.Key(large)].Net == 0 && !b.Lots[Economy.Key(small)].Missing
                && b.Cash == 91 && b.Balance(A.Expense) == 7 && b.Balance(A.Suspense) == 0
                && b.Journal.Count(e => e.Kind == Kind.Power) == 2,
                "bottles take daytime converter cash only, leaving fixed fees expensed and free energy at zero");
            var otherConverter = new BottlePrinter("converter", 350);
            p.Place("bottled_water", 5, 413);
            object[] meter = { p.Source, null }, otherSupply = { null };
            CraftHook("BatteryDraw", "Prefix", meter);
            CraftHook("Converter", "Prefix", otherSupply);
            Store.playerCash -= 3;
            CraftHook("Converter", "Postfix", otherConverter.Source, true, otherSupply[0]);
            CraftHook("BatteryDraw", "Postfix", p.Source, 5, true, meter[1]);
            CraftHook("BatteryDraw", "Finalizer", meter[1]);
            Check(b.Journal.Count(e => e.Kind == Kind.Finish) == 3 && b.Balance(A.Expense) == 10,
                "another converter's nested cash charge cannot price the new bottle");

            b = Start();
            p = new BottlePrinter();
            var other = new BottlePrinter(id: 320);
            p.Place("bottled_water", 5, 420).Destroy();
            p.Draw(5, 0, false);
            p.Place("bottled_water", 5, 421);
            p.Draw(5, 0, false);
            p.Draw(5, 2);
            p.Place("bottled_water", 5, 422);
            other.Draw(5, 2);
            p.Place("bottled_water", 5, 423, false);
            p.Draw(5, 2);
            p.Place("bottled_water", 5, 424);
            UnityEngine.Time.frameCount++;
            p.Draw(5, 2);
            large = p.Place("large_bottled_water", 9, 425);
            p.Draw(9, 2, during: () => large.MoveTo(Stock));
            Check(b.Journal.All(e => e.Kind != Kind.Finish) && b.Balance(A.Wip) == 0
                && b.Balance(A.Expense) == 7.5m, "failed, stale, unrelated and removed bottle outputs cannot absorb a draw");

            b = Start();
            p = new BottlePrinter("custom_cell");
            normal = p.Place("bottled_water", 5, 430);
            p.Draw(5, 0);
            Check(b.Journal.Last().Id.StartsWith("print.bottle.check#") && b.Journal.Last().Missing
                && !b.Lots.ContainsKey(Economy.Key(normal)), "unreadable bottle power stays unresolved");
            p.Place("modded_bottle", 4, 431);
            p.Draw(4, 0);
            p.Place("bottled_water", 5, 432).volume = 50;
            p.Draw(5, 0);
            p.Place("bottled_water", 5, 433);
            Economy.Reset();
            p.Draw(5, 0);
            Check(b.Journal.Count(e => e.Kind == Kind.Issue) == 1 && b.Balance(A.Goods) == 0,
                "unrecognized bottles, filled containers and reset state cannot reuse the print receipt");
        }
    }
}
