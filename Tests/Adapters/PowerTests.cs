using System;
using System.Linq;

namespace ProbablyAccountant
{
    static partial class AdapterTests
    {
        static GameItem ConverterFor(GameItem machine)
        {
            machine.batterySlot = new GameSlotInventory { parent = machine };
            return machine.batterySlot.Add("converter");
        }

        static void QuotePower(int cost, int reactor, params (GameItem Source, int Units, float Rate)[] rows)
        {
            var service = new StoreService { id = StoreService.CURRENT_CONVERTER_SERVICE, cost = cost };
            object[] quote = { null };
            CraftHook("ConverterQuote", "Prefix", quote);
            foreach (var row in rows)
            {
                CraftHook("ConverterUsage", "Postfix", Economy.Host(row.Source), row.Units);
                CraftHook("ConverterRate", "Postfix", row.Source, row.Rate);
            }
            CraftHook("ConverterReactor", "Postfix", reactor);
            CraftHook("ConverterQuote", "Postfix", service, quote[0]);
            CraftHook("ConverterQuote", "Finalizer", quote[0]);
        }

        static void PayPower(int cost, string service = StoreService.CURRENT_CONVERTER_SERVICE)
        {
            CurrentConverterHelper.isNightCycle = true;
            Store.playerCash -= cost;
            CraftHook("Service", "Postfix", service, cost);
            CraftHook("Service", "Postfix", service, cost);
        }

        static void UseConverter(GameItem source, int units, bool success = true)
        {
            object[] draw = { source, null }, supply = { null };
            CraftHook("BatteryDraw", "Prefix", draw);
            CraftHook("Converter", "Prefix", supply);
            CraftHook("Converter", "Postfix", source, success, supply[0]);
            CraftHook("BatteryDraw", "Postfix", source, units, success, draw[1]);
        }

        static void EndPowerNight()
        {
            CurrentConverterHelper.isNightCycle = false;
            CraftHook("ConverterNight", "Finalizer");
        }

        static void MixedPower()
        {
            var b = Start();
            var chip = Printer();
            var printer = Economy.Host(chip);
            var print = ConverterFor(printer);
            var furnace = Stock.Add("furnace");
            var melt = ConverterFor(furnace);
            var standby = ConverterFor(Stock.Add("idle"));
            var ink = printer.children.Add("ink");
            var ore = furnace.children.Add("common_ore", 2);
            Buy(printer, 12);
            Buy(ink, 10);
            Buy(ore, 22);
            // Reactor offsets the most expensive converter first even though
            // it is second in encounter order. Net weights 3, 3 and 0.5.
            QuotePower(7, 2, (melt, 3, 1f), (print, 4, 1.5f), (standby, 1, .5f));
            PayPower(5, StoreService.POWER_SERVICE);
            PayPower(7);
            FeedPrinter(chip, ink.Destroy, ink);
            UseConverter(print, 4, false);
            Check(b.Balance(A.Wip) == 10 && b.Balance(A.Expense) == 12,
                "failed night draw leaves both service invoices in expenses");
            UseConverter(print, 4);
            UseConverter(print, 4);
            FinishPrinter(chip, () => { }, Stock.Add("print"));
            Check(b.Lots["pool/print"].Net == 13.23m && b.Lots["pool/print"].Estimated &&
                b.Balance(A.Expense) == 8.77m, "one quoted converter charged once despite repeated draw and invoice");
            UseConverter(melt, 3);
            Check(b.Balance(A.Expense) == 8.77m, "night furnace waits for a physical production match");
            ore.Destroy();
            furnace.children.Add("metal_ingot");
            Machine("Completed", "Prefix", furnace);
            Machine("Completed", "Prefix", furnace);
            EndPowerNight();
            Check(b.Lots["pool/metal_ingot"].Net == 25.23m && b.Balance(A.Expense) == 5.54m &&
                b.Balance(A.Equipment) == 12 && b.Balance(A.Wip) == 0 && b.Cash == Store.playerCash &&
                b.Journal.Count(e => e.Kind == Kind.Power) == 2 &&
                b.Journal.Count(e => e.Kind == Kind.Move) == 2, "fixed and idle shares stay expensed and no second cash leg");
            b.Close(1, Store.playerCash);
            var report = new Report(Reload(b), 1, 1);
            Check(report.Power == 12 && report.Production == 38.46m && report.Expenses == 5.54m &&
                report.Depreciation == 0 && report.Operating == -44 && report.Investing == -12 &&
                report.Cash == 44 && report.CashCheck == 0 && report.PositionCheck == 0 && report.BridgeCheck == 0,
                "restored reports count power once and production only for used shares");
        }

        static void PowerTies()
        {
            var b = Start();
            var high = Economy.Host(Printer());
            var low = Economy.Host(Printer(42));
            var a = ConverterFor(high);
            var c = ConverterFor(low);
            var other = ConverterFor(Stock.Add("idle"));
            string first = "print/" + Economy.Key(high), second = "print/" + Economy.Key(low);
            b.Start("batch1", first);
            b.Start("batch2", second);
            QuotePower(6, 1, (a, 2, 1.5f), (other, 2, 1.5f), (c, 1, 1f));
            PayPower(6);
            UseConverter(a, 2);
            UseConverter(c, 1);
            EndPowerNight();
            Check(b.Lots[first].Net == 0 && b.Lots[first].Missing && b.Lots[second].Net == 1.09m &&
                !b.Lots[second].Missing && b.Balance(A.Expense) == 4.91m && b.Cash == 94 &&
                b.Journal.Count(e => e.Id.StartsWith("power.unmatched#")) == 1,
                "partial reactor coverage of equal rates is unresolved without blocking a lower rate");

            b = Start();
            b.Start("batch1", first);
            b.Start("batch2", second);
            QuotePower(1, 2, (a, 2, 1.5f), (c, 1, 1f));
            PayPower(1);
            UseConverter(a, 2);
            UseConverter(c, 1);
            EndPowerNight();
            Check(!b.Lots[first].Missing && b.Lots[first].Net == 0 && b.Lots[second].Net == 1 &&
                b.Balance(A.Expense) == 0 && b.Journal.Count(e => e.Kind == Kind.Move) == 1,
                "fully reactor-covered machine has no incremental paid power");
        }

        static void RecyclerPower()
        {
            var b = Start();
            var machine = Stock.Add("recycler", uniqueId: 21);
            var source = ConverterFor(machine);
            var input = new GameInventory();
            var output = new GameInventory();
            var junk = input.Add("junk");
            Buy(junk, 9);
            QuotePower(3, 0, (source, 2, 1.5f));
            PayPower(3);
            object[] args = { machine, input, output, null };
            Machine("Recycle", "Prefix", args);
            UseConverter(source, 2);
            junk.Destroy();
            machine.count = 1;
            Machine("ProgressChange", "Prefix", machine, "glass");
            machine.progress = 5000;
            Machine("Completed", "Prefix", machine);
            Machine("Recycle", "Finalizer", args[3]);
            EndPowerNight();
            string carry = "recycle/progress/" + Economy.Key(machine);
            Check(b.Lots[carry].Net == 12 && b.Lots[carry].Qty == .5m && !b.Lots[carry].Estimated &&
                b.Balance(A.Expense) == 0 && b.Cash == 88, "single converter invoice enters recycler progress once");

            b = Start();
            machine = Stock.Add("deconstructor", uniqueId: 22);
            source = ConverterFor(machine);
            input = new GameInventory();
            output = new GameGridInventory();
            var body = input.Add("body");
            Buy(body, 10);
            QuotePower(3, 0, (source, 2, 1.5f));
            PayPower(3);
            args = new object[] { machine, input, output, null };
            Machine("Deconstruct", "Prefix", args);
            UseConverter(source, 2);
            body.Destroy();
            Machine("MaterialYield", "Prefix", output, "metal");
            output.Add("metal");
            Machine("Completed", "Prefix", machine);
            Machine("Deconstruct", "Finalizer", args[3]);
            EndPowerNight();
            Check(b.Lots["pool/metal"].Net == 13 && b.Balance(A.Wip) == 0 && b.Balance(A.Expense) == 0 &&
                b.Cash == 87, "single converter invoice follows the completed deconstruction batch");
        }

        static void PowerRounding()
        {
            var b = Start();
            var machines = Enumerable.Range(1, 3).Select(i => Economy.Host(Printer(i))).ToArray();
            var cells = machines.Select(ConverterFor).ToArray();
            var jobs = machines.Select(m => "print/" + Economy.Key(m)).ToArray();
            foreach (string job in jobs) b.Start(b.Id("start"), job);
            QuotePower(1, 0, (cells[0], 1, .3f));
            QuotePower(1, 0, (cells[0], 1, .3f), (cells[1], 1, .3f), (cells[2], 1, .3f));
            PayPower(1);
            foreach (var source in cells.Reverse()) UseConverter(source, 1);
            EndPowerNight();
            Check(b.Lots[jobs[0]].Net == .33m && b.Lots[jobs[1]].Net == .34m && b.Lots[jobs[2]].Net == .33m &&
                b.Balance(A.Expense) == 0 && b.Balance(A.Wip) == 1 && b.Cash == 99,
                "last quote replaces a same-price quote and rounds the whole invoice independently of draw order");

            b = Start();
            var furnace = Stock.Add("furnace");
            var meter = ConverterFor(furnace);
            var ore = furnace.children.Add("common_ore", 2);
            Buy(ore, 8);
            QuotePower(3, 0, (meter, 2, 1.5f));
            PayPower(3);
            UseConverter(meter, 2);
            ore.Destroy();
            Stock.Add("metal_ingot"); // not in the furnace
            Machine("Completed", "Prefix", furnace);
            EndPowerNight();
            Check(b.Balance(A.Expense) == 3 && b.Balance(A.Wip) == 0 && b.Lots[Economy.Key(ore)].Net == 8 &&
                !b.Lots.ContainsKey("pool/metal_ingot"), "unmatched furnace output leaves the converter payment expensed");
        }

        static void UnmatchedPower()
        {
            foreach (string test in new[] { "moved", "amount", "price", "missing", "interrupted", "unpaid", "book", "expired" })
            {
                var b = Start();
                var machine = Economy.Host(Printer());
                var source = ConverterFor(machine);
                string job = "print/" + Economy.Key(machine);
                b.Start("batch", job);
                if (test != "missing") QuotePower(3, 0, (source, 2, 1.5f));
                if (test == "interrupted")
                {
                    object[] abandoned = { null };
                    CraftHook("ConverterQuote", "Prefix", abandoned);
                    CraftHook("ConverterQuote", "Finalizer", abandoned[0]);
                }
                if (test == "moved")
                {
                    source.MoveTo(Stock);
                    source = machine.batterySlot.Add("converter");
                }
                int amount = test == "price" ? 4 : test == "unpaid" ? 0 : 3;
                PayPower(amount);
                if (test == "book") b = Reload(b);
                if (test == "expired") EndPowerNight();
                UseConverter(source, test == "amount" ? 1 : 2);
                EndPowerNight();
                Check(b.Lots[job].Net == 0 && b.Balance(A.Expense) == amount && b.Cash == Store.playerCash &&
                    b.Lots[job].Missing == (test != "unpaid" && test != "book" && test != "expired"),
                    "night invoice is not reassigned after " + test);
            }

            var original = Start();
            var cell = ConverterFor(Stock.Add("furnace"));
            object[] token = { null };
            CraftHook("Converter", "Prefix", token);
            var replacement = Reload(original);
            Store.playerCash -= 6;
            CraftHook("Converter", "Postfix", cell, true, token[0]);
            Check(replacement.Cash == 100 && original.Cash == 100,
                "direct converter settlement cannot cross a replacement book");
        }

        static void PowerLimits()
        {
            var b = Start();
            b.Start("start", "batch");
            PayPower(5, StoreService.POWER_SERVICE);
            var fixedFee = b.Journal.Last();
            PayPower(4);
            var service = b.Journal.Last();
            EndPowerNight();
            Check(!b.AssignConverter("batch", fixedFee, 0, 5, false) && b.AssignConverter("batch", service, 0, 3, true)
                && !b.AssignConverter("batch", service, 1, 2, true), "invoice cannot consume fixed power or exceed paid total");
            b = Reload(b);
            Check(!b.AssignConverter("batch", service, 1, 1, true), "foreign invoice reference rejected after reload");
            service = b.Journal.Single(e => e.Id == service.Id);
            Check(!b.AssignConverter("batch", service, 0, 1, true) && b.AssignConverter("batch", service, 1, 1, true) &&
                b.Balance(A.Expense) == 5 && b.Balance(A.Wip) == 4 && b.Cash == 91,
                "invoice row identities and aggregate cap survive reload");
            b.Close(1, Store.playerCash);
            Check(!b.AssignConverter("batch", service, 2, 1, true), "previous-day converter invoice rejected");
        }

        static void BatteryMeters()
        {
            var b = Start();
            var machine = Economy.Host(Printer());
            var cell = Stock.Add("battery", uniqueId: 87);
            cell.charge = 4;
            Buy(cell, 3);
            b.Import(Economy.Components(cell).Last(), 14, false);
            string energy = "power/" + Economy.Key(cell);
            string batch = "print/" + Economy.Key(machine);
            b.Start("feed", batch);
            void Meter(string hook, int after)
            {
                object[] state = { cell, null };
                CraftHook(hook, "Prefix", state);
                cell.charge = after;
                CraftHook(hook, "Postfix", state);
                CraftHook(hook, "Postfix", state);
            }
            Meter("Charger", 7);
            Meter("Recharge", 7);
            Check(b.Lots[energy].Qty == 7 && b.Lots[energy].Net == 14 &&
                b.Journal.Count(e => e.Kind == Kind.Gift) == 1 && b.Cash == 97,
                "actual recharge counted once and full or blocked recharge adds nothing");
            machine.batterySlot = new GameSlotInventory { parent = machine };
            cell.MoveTo(machine.batterySlot);
            object[] meter = { cell, null };
            CraftHook("BatteryDraw", "Prefix", meter);
            cell.charge = 4;
            CraftHook("BatteryDraw", "Postfix", cell, 3, true, meter[1]);
            CraftHook("BatteryDraw", "Postfix", cell, 3, true, meter[1]);
            Check(b.Lots[energy].Qty == 4 && b.Lots[energy].Net == 8 && b.Lots[batch].Net == 6 &&
                b.Lots[Economy.Key(cell)].Net == 3 && b.Balance(A.Expense) == 0,
                "battery swap carries storage basis and shell, one measured draw enters the printer");
            cell.MoveTo(Stock);
            Meter("GridDrain", 3);
            Meter("GridDraw", 2);
            Check(b.Lots[energy].Net == 4 && b.Balance(A.Expense) == 4 && b.Lots[batch].Net == 6,
                "grid drains outside the slot stay separate from printer consumption");
            foreach (string name in new[] { "Charger", "Recharge", "GridDraw", "GridDrain" })
            {
                object[] before = { cell, null };
                CraftHook(name, "Prefix", before);
                b = Reload(b);
                cell.charge = name.StartsWith("Grid") ? 1 : 3;
                CraftHook(name, "Postfix", before);
                Check(b.Lots[energy].Qty == 2 && b.Lots[energy].Net == 4 && b.Balance(A.Expense) == 4,
                    name + " cannot move old meter changes into a reloaded book");
                cell.charge = 2;
            }
            object[] interrupted = { cell, null };
            CraftHook("BatteryDraw", "Prefix", interrupted);
            cell.MoveTo(machine.batterySlot);
            cell.charge--;
            CraftHook("BatteryDraw", "Postfix", cell, 1, true, interrupted[1]);
            Check(b.Lots[batch].Net == 6 && b.Lots[energy].Qty == 2 && b.Journal.Last().Kind == Kind.Issue,
                "a battery moved during a draw cannot shift cost to its new machine");
            cell.MoveTo(Stock);
            cell.charge = 2;
            object[] outer = { cell, null };
            CraftHook("GridDrain", "Prefix", outer);
            Meter("GridDraw", 1);
            CraftHook("GridDrain", "Postfix", outer);
            Check(b.Lots[energy].Qty == 1 && b.Lots[energy].Net == 2 && b.Balance(A.Expense) == 6 &&
                b.Journal.Last().Kind == Kind.Issue, "overlapping meter observers do not post the same draw twice");
        }

        static void PowerReplay()
        {
            MixedPower();
            PowerTies();
            RecyclerPower();
            PowerRounding();
            UnmatchedPower();
            PowerLimits();
            BatteryMeters();
        }
    }
}
