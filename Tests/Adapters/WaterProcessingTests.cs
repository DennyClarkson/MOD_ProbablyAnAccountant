using System;
using System.Linq;

namespace ProbablyAccountant
{
    static class MachinePurifier { public static void PurifyContainer() { } }
    static class MachineMoistureFarm { public static void Fill() { } }
    static class Liquid { internal static string GetCurrentPartFromId(string id) => id; }
    static class GutterflowPressHelper
    {
        internal static bool IsInstalled(GameItem machine) => machine.IsTag("press");
    }

    static partial class AdapterTests
    {
        sealed class WaterMachine
        {
            internal readonly GameItem Device, Bottle, Source;
            internal string Key => Economy.Key(Bottle);
            internal Lot Lot => Main.Current.Lots[Key];

            internal WaterMachine(bool purifier, string source = "battery", int id = 600)
            {
                var b = Main.Current;
                Device = Stock.Add(purifier ? "water_purifier" : "moisture_farm", uniqueId: id);
                Device.machine = true;
                Device.batterySlot = new GameSlotInventory { parent = Device };
                Device.waterSlot = new GameSlotInventory { parent = Device };
                Source = Device.batterySlot.Add(source, uniqueId: id + 1);
                Bottle = Device.waterSlot.Add("water_tank", 1, purifier ? 10 : 0, id + 2);
                Bottle.containerPrice = 20;
                Bottle.tags[WaterHelper.LIQUID_CONTAINER_TAG] = 1;
                Bottle.tags[WaterHelper.LIQUID_CONTAINER_CAPACITY] = 20000000;
                Bottle.tags["tank"] = 1;
                Bottle.tags["water"] = purifier ? 650000 : 0;
                Bottle.volume = purifier ? 850000 : 0;
                EmporiumEntry.Instance.aliases.AddRange(new[] { Bottle, Source });
                b.Gift(b.Id("device"), Economy.Describe(Device));
                b.Gift(b.Id("shell"), Economy.Describe(Source));
                Buy(Bottle, purifier ? 30 : 20);
                if (source != "battery") return;
                Source.charge = 12;
                Store.playerCash -= 18;
                b.Buy(b.Id("cell"), 18, Economy.Components(Source).Single(p => p.Account == A.Energy));
            }

            internal void Draw(int units = 3, bool success = true)
            {
                if (CurrentConverterHelper.IsCurrentConverter(Source))
                {
                    UseConverter(Source, units, success);
                    return;
                }
                object[] meter = { Source, null };
                CraftHook("BatteryDraw", "Prefix", meter);
                if (success && Source.identifier == "battery") Source.charge -= units;
                CraftHook("BatteryDraw", "Postfix", Source, units, success, meter[1]);
                CraftHook("BatteryDraw", "Postfix", Source, units, success, meter[1]);
                CraftHook("BatteryDraw", "Finalizer", meter[1]);
            }

            internal void Fill(int increase = 850000)
            {
                object[] fill = { Bottle, null };
                CraftHook("Moisture", "Prefix", fill);
                var jug = new GameItemElement { identifier = "water_jug", uniqueId = 999, unitCount = 1,
                    ownedWhenDetached = true, volume = 850000 };
                jug.tags[WaterHelper.LIQUID_CONTAINER_TAG] = 1;
                object[] transfer = { jug, Bottle, null };
                Call(typeof(LiquidTransfer), "Move", "Prefix", transfer);
                jug.volume -= increase;
                Bottle.volume += increase;
                Bottle.tags["water"] += increase;
                Bottle.unitValue += 50;
                Call(typeof(LiquidTransfer), "Move", "Postfix", transfer);
                jug.Destroy();
                CraftHook("Moisture", "Postfix", 850000, fill[1]);
                CraftHook("Moisture", "Postfix", 850000, fill[1]);
            }

            internal void Purify(int result = 1200, int added = 1200, Action extra = null)
            {
                object[] run = { Device, Bottle, false, null };
                CraftHook("Purify", "Prefix", run);
                Bottle.tags["water"] += added;
                Bottle.unitValue += 40;
                extra?.Invoke();
                CraftHook("Purify", "Postfix", result, run[3]);
                CraftHook("Purify", "Postfix", result, run[3]);
            }

            internal void Complete()
            {
                Machine("Completed", "Prefix", Device);
                Machine("Completed", "Prefix", Device);
            }
        }

        static void WaterProcessingReplay()
        {
            void Begin()
            {
                CraftHook("ConverterNight", "Prefix");
                CurrentConverterHelper.isNightCycle = true;
            }

            var b = Start();
            var f = new WaterMachine(false);
            var scrap = UpgradePart("scrap_metal");
            ImproveTarget(scrap, f.Bottle, () => {
                f.Bottle.tags[WaterHelper.LIQUID_CONTAINER_CAPACITY] += 2000000;
                scrap.Destroy();
            });
            Begin();
            f.Draw();
            f.Fill(400000);
            Check(f.Lot.Net == 27 && b.Balance(A.Expense) == 4.5m, "collector awaits the matching machine completion");
            f.Complete();
            EndPowerNight();
            Economy.Audit(b);
            Check(f.Lot.Net == 31.5m && f.Lot.Shell?.Net == 27 && f.Lot.Qty == 1 && !f.Lot.Estimated
                && b.Balance(A.Energy) == 13.5m && b.Balance(A.Expense) == 0 && b.Balance(A.Wip) == 0
                && b.Journal.Count(e => e.Kind == Kind.Finish) == 1 && b.Journal.All(e => !e.Missing &&
                    e.Kind != Kind.Base && !e.Item.Contains("water_jug")) && b.Cash == Store.playerCash,
                "partial collector fill adds measured power once to liquid and preserves upgraded tank without temporary jug");
            b.Close(1, Store.playerCash);
            b = Reload(b);
            var report = new Report(b, 1, 1);
            Check(report.Power == 4.5m && report.Production == 4.5m && report.PositionCheck == 0 &&
                report.BridgeCheck == 0 && report.CashCheck == 0 && f.Lot.Shell?.Net == 27 &&
                b.TraceCost(b.Journal.FindIndex(e => e.Kind == Kind.Finish), f.Key) == 4.5m,
                "collector cost trace, production and shell persist without extra cash");
            ImproveTarget(f.Bottle, new GameItem { identifier = "drain" }, () => f.Bottle.volume = 0);
            Check(f.Lot.Net == 27 && b.Balance(A.Loss) == 4.5m, "draining collected water retains the improved tank");

            b = Start();
            var p = new WaterMachine(true);
            Begin();
            p.Purify();
            p.Draw(2);
            p.Complete();
            EndPowerNight();
            Check(p.Lot.Net == 33 && p.Lot.Shell?.Net == 20 && p.Lot.Estimated && p.Lot.Qty == 1
                && b.Balance(A.Loss) == 0 && b.Balance(A.Expense) == 0 && b.Balance(A.Wip) == 0,
                "purifier retains the pre-run split and original water cost despite unchanged total volume");
            Check(b.SellWater(p.Key, 50, 70, p.Bottle.volume, p.Bottle.volume) && p.Lot.Net == 20
                && b.Balance(A.Cost) == 13, "purified water sale releases old contents and new power together");

            b = Start();
            p = new WaterMachine(true);
            b.Nrv[p.Key] = 24;
            b.Close(1, Store.playerCash, true);
            Begin();
            p.Purify(); p.Draw(2); p.Complete();
            EndPowerNight();
            b = Reload(b);
            Check(p.Lot.Cost == 33 && p.Lot.Reserve == 6 && p.Lot.Shell?.Cost == 20 && p.Lot.Shell?.Reserve == 4
                && b.Balance(A.Loss) == 6, "purification never releases an earlier allowance or charges it against new power");

            b = Start();
            f = new WaterMachine(false);
            b.BottleInputs(b.Id("wine.start"), Economy.Describe(f.Bottle), Array.Empty<Part>(), true);
            Begin();
            f.Draw(); f.Fill(); f.Complete();
            EndPowerNight();
            Check(f.Lot.Account == A.Wip && f.Lot.Net == 20 && b.Balance(A.Wip) == 20 &&
                b.Balance(A.Expense) == 4.5m && b.Journal.Last().Kind == Kind.Issue,
                "water processing cannot replace a pre-existing WIP lot or silently append to it");

            b = Start();
            f = new WaterMachine(false, "converter");
            p = new WaterMachine(true, "converter", 620);
            QuotePower(7, 1, (f.Source, 3, 2f), (p.Source, 3, 1f));
            Begin();
            PayPower(5, StoreService.POWER_SERVICE);
            PayPower(7);
            p.Purify();
            p.Draw();
            p.Complete();
            f.Draw();
            f.Fill();
            f.Complete();
            EndPowerNight();
            Check(f.Lot.Net == 24 && p.Lot.Net == 33 && f.Lot.Estimated && p.Lot.Estimated &&
                b.Balance(A.Expense) == 5 && b.Balance(A.Wip) == 0 && b.Cash == 38 && Store.playerCash == 38 &&
                b.Journal.Count(e => e.Kind == Kind.Power) == 2, "night water processing reuses only settled converter shares");

            b = Reload(b);
            ImproveTarget(f.Bottle, new GameItem { identifier = "drain" }, () => f.Bottle.volume = 0);
            Check(f.Lot.Net == 20 && !f.Lot.Estimated && b.Journal.Last().Estimated && b.Balance(A.Loss) == 4,
                "shared electricity estimates leave with the water, keeping the independently priced shell exact");
            ImproveTarget(p.Bottle, new GameItem { identifier = "drain" }, () => p.Bottle.volume = 0);
            Check(p.Lot.Net == 20 && p.Lot.Estimated, "estimated pre-purification split remains estimated");

            b = Start();
            var wine = WineBottle();
            Buy(wine, 12);
            var vessel = Economy.Describe(wine);
            foreach (bool purify in new[] { false, true })
            {
                bool processed = b.ProcessWater(vessel, purify ? 500000 : 0, 0, purify, null, null, -1, 0m, false);
                b = Reload(b);
                Check(processed && b.BottleAt(vessel.Key, b.Journal.Count - 1) == BottleStage.Filled,
                    "idle wine bottle contains water after processing, purify=" + purify);
            }

            foreach (string mode in new[] { "zero", "unquoted", "tie", "free", "unpaid" })
            {
                b = Start();
                f = new WaterMachine(false, mode == "free" ? "energy_credit_hyp" : "converter");
                Begin();
                if (mode == "zero") { QuotePower(0, 3, (f.Source, 3, 1f)); PayPower(0); }
                if (mode == "unquoted") PayPower(4);
                if (mode == "tie")
                {
                    var other = ConverterFor(Stock.Add("idle"));
                    QuotePower(4, 2, (f.Source, 3, 1f), (other, 3, 1f));
                    PayPower(4);
                }
                f.Draw(); f.Fill(); f.Complete();
                EndPowerNight();
                bool free = mode == "zero" || mode == "free";
                Check(f.Lot.Net == 20 && f.Lot.Shell?.Net == 20 && b.Journal.Last().Missing != free
                    && b.Balance(A.Expense) == (mode == "unquoted" || mode == "tie" ? 4 : 0)
                    && b.Balance(A.Wip) == 0, "collector distinguishes verified free power from unresolved cost: " + mode);
                b = Reload(b);
                ImproveTarget(f.Bottle, new GameItem { identifier = "drain" }, () => f.Bottle.volume = 0);
                Check(f.Lot.Net == 20 && b.Balance(A.Loss) == 0 && b.Journal.Last().Kind == Kind.Use,
                    "empty shell survives an unpriced fill, reload and drain: " + mode);
            }

            foreach (string mode in new[] { "no gain", "wrong frame", "swap", "day", "interrupted", "filter", "failed" })
            {
                b = Start();
                f = new WaterMachine(false);
                if (mode != "day") Begin();
                if (mode == "filter") f.Bottle.children.Add("filter");
                f.Draw(success: mode != "failed");
                f.Fill(mode == "no gain" ? 0 : 600000);
                if (mode == "wrong frame") UnityEngine.Time.frameCount++;
                if (mode == "swap") f.Bottle.MoveTo(Stock);
                if (mode == "interrupted") Economy.Reset();
                f.Complete();
                EndPowerNight();
                Check(f.Lot.Net == 20 && !b.Journal.Any(e => e.Kind == Kind.Finish)
                    && (mode != "failed" || b.Journal.Last().Kind == Kind.Issue)
                    && b.Balance(A.Expense) == (mode == "failed" ? 0 : 4.5m) && b.Balance(A.Wip) == 0,
                    "collector rejects " + mode);
            }

            foreach (string mode in new[] { "wrong amount", "volume", "zero", "press", "inverted", "changed source" })
            {
                b = Start();
                p = new WaterMachine(true);
                Begin();
                if (mode == "inverted") p.Draw();
                if (mode == "press") { p.Device.tags["press"] = 1; p.Bottle.tags["organic_waste"] = 100; }
                p.Purify(mode == "zero" ? 0 : 1200, mode == "wrong amount" ? 100 : 1200,
                    () => { p.Bottle.tags["organic_waste"] = 0; if (mode == "volume") p.Bottle.volume--; });
                if (mode == "changed source") p.Source.MoveTo(Stock);
                if (mode != "inverted") p.Draw();
                p.Complete();
                EndPowerNight();
                Check(p.Lot.Net == 30 && !b.Journal.Any(e => e.Kind == Kind.Finish) && b.Balance(A.Wip) == 0
                    && b.Balance(A.Expense) == 4.5m, "purifier rejects " + mode);
            }
        }
    }
}
