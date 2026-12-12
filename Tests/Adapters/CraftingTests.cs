using System;
using System.Collections.Generic;
using System.Linq;

namespace ProbablyAccountant
{
    static partial class AdapterTests
    {
        static void CraftHook(string patch, string method, params object[] args) =>
            Call(typeof(Economy), patch, method, args);

        static GameItem Printer(int id = 41)
        {
            var printer = Stock.Add("printer", uniqueId: id);
            printer.machine = true;
            printer.tags["PRINTER_TAG"] = 1;
            var chip = printer.children.Add("chip");
            chip.tags["uses/supply"] = 1;
            return chip;
        }

        static GameItem Supply(GameInventory inventory, int uses, int id = 0)
        {
            var item = inventory.Add("supply", uniqueId: id);
            item.tags[UseCountHelper.USE_COUNT_ITEM_TAG] = 1;
            item.tags[UseCountHelper.CURRENT_USE_COUNT_INT] = uses;
            item.tags[UseCountHelper.USE_COUNT_DESTROY_ON_EMPTY_BOOL] = 1;
            return item;
        }

        static void FeedPrinter(GameItem chip, Action consume, params GameItem[] items)
        {
            object[] feed = { chip, items.ToList(), null };
            CraftHook("PrintStart", "Prefix", feed);
            consume();
            CraftHook("PrintStart", "Postfix", feed[2]);
            CraftHook("PrintStart", "Postfix", feed[2]);
            CraftHook("PrintStart", "Finalizer", feed[2]);
        }

        static void FinishPrinter(GameItem chip, Action deliver, params GameItem[] products)
        {
            object[] run = { Economy.Host(chip), null };
            CraftHook("PrintDelivery", "Prefix", run);
            CraftHook("PrintOutput", "Postfix", chip, products.ToList());
            deliver();
            CraftHook("PrintDelivery", "Postfix", run[1]);
            CraftHook("PrintDelivery", "Postfix", run[1]);
            CraftHook("PrintDelivery", "Finalizer", run[1]);
        }

        static void PrinterCosts()
        {
            var b = Start();
            var chip = Printer();
            var machine = Economy.Host(chip);
            var job = "print/" + Economy.Key(machine);
            var supply = Supply(machine.children, 5, 37);
            var pack = machine.children.Add("pack");
            pack.tags[MaterialCompactorHelper.COMPACTED_TAG] = 1;
            pack.tags["packed"] = 4;
            Buy(supply, 20);
            Buy(pack, 12);
            FeedPrinter(chip, () =>
            {
                supply.tags[UseCountHelper.CURRENT_USE_COUNT_INT] = 3;
                pack.tags["packed"] = 3;
            }, supply, supply, pack, pack);
            Check(b.Lots[job].Net == 11 && !b.Lots[job].Missing && b.Lots[Economy.Key(supply)].Qty == 1
                && b.Lots[Economy.Key(supply)].Net == 12 && b.Lots[Economy.Key(pack)].Qty == 3
                && b.Lots[Economy.Key(pack)].Net == 9, "printing meters actual uses and pack delta once");
            b.Close(1, Store.playerCash);
            b = Reload(b);
            var output = Stock.Add("stack", 2, 1);
            var copy = Stock.Add("copy", 1, 2);
            FinishPrinter(chip, () =>
            {
                Check(!b.Lots.ContainsKey(Economy.Key(output)) && b.Lots[job].Net == 11,
                    "printing defers cost until placement");
                output.unitValue = 3;
            }, output, copy);
            Check(b.Lots[Economy.Key(output)].Net == 8.25m && b.Lots[Economy.Key(copy)].Net == 2.75m
                && !b.Lots.ContainsKey(job) && b.Journal.Count(e => e.Kind == Kind.Finish) == 1
                && b.Cash == 68 && b.Balance(A.Suspense) == 0, "reload and split by final quantity times BASE");
            FeedPrinter(chip, () =>
            {
                supply.tags[UseCountHelper.CURRENT_USE_COUNT_INT] = 0;
                supply.Destroy();
            }, supply, supply, supply);
            CraftHook("PrintCancel", "Postfix", machine);
            CraftHook("PrintCancel", "Postfix", machine);
            Check(b.Balance(A.Loss) == 12 && b.Balance(A.Wip) == 0 && !b.Lots.ContainsKey(Economy.Key(supply)),
                "exhausted supply and cancellation only consume remaining cost");

            b = Start();
            chip = Printer();
            machine = Economy.Host(chip);
            supply = Supply(machine.children, 3);
            var extra = Supply(Stock, 7);
            Buy(supply, 12);
            Buy(extra, 18);
            FeedPrinter(chip, () => supply.tags[UseCountHelper.CURRENT_USE_COUNT_INT] = 1, supply, supply);
            Check(b.Lots[job].Net == 6 && b.Lots["pool/supply"].Net == 24 && b.Lots["pool/supply"].Qty == 2,
                "pooled supply uses include unselected stock");
            var failed = Stock.Add("failed");
            var ok = Stock.Add("ok");
            FinishPrinter(chip, failed.Destroy, ok, failed);
            Check(!b.Lots.ContainsKey(job) && !b.Lots.ContainsKey("pool/ok") && !b.Lots.ContainsKey("pool/failed")
                && b.Balance(A.Suspense) == 6, "failed print delivery cannot charge survivors or the next batch");
            var resumed = Stock.Add("resumed", 2, 4);
            FinishPrinter(chip, () => { }, resumed);
            Check(b.Lots["pool/resumed"].Net == 8 && b.Journal.Last().Kind == Kind.Base
                && b.Balance(A.Suspense) == -2, "mid-game printer finish without starting ledger uses output BASE");

            b = Start();
            chip = Printer();
            machine = Economy.Host(chip);
            var resin = machine.children.Add("resin");
            var foreign = Stock.Add("foreign").children.Add("film");
            var movable = machine.children.Add("tool");
            supply = Supply(machine.children, 5);
            supply.machine = true;
            Buy(resin, 9);
            Buy(supply, 17);
            Buy(movable, 4);
            FeedPrinter(chip, () =>
            {
                resin.Destroy();
                foreign.Destroy();
                movable.MoveTo(Stock);
                supply.tags[UseCountHelper.CURRENT_USE_COUNT_INT] = 4;
            }, resin, movable, foreign, supply);
            Check(b.Lots[job].Missing && b.Lots[job].Net == 9 && b.Balance(A.Equipment) == 17
                && b.Lots["pool/tool"].Net == 4, "partial print keeps known cost without charging moved or foreign items or equipment");
            var unnamed = Printer(0);
            var other = unnamed.parentInventory.Add("material");
            Buy(other, 10);
            FeedPrinter(unnamed, other.Destroy, other);
            CraftHook("PrintCancel", "Postfix", Economy.Host(unnamed));
            Check(!b.Lots.ContainsKey("print/pool/printer") && b.Lots[job].Net == 9
                && b.Lots["pool/material"].Net == 10, "unnumbered printer cannot share or cancel another batch");
        }

        static void PrintInterruptions()
        {
            var b = Start();
            var chip = Printer();
            var machine = Economy.Host(chip);
            string job = "print/" + Economy.Key(machine);
            var supply = Supply(machine.children, 5, 65);
            Buy(supply, 15);
            object[] feed = { chip, new List<GameItem> { supply }, null };
            CraftHook("PrintStart", "Prefix", feed);
            supply.tags[UseCountHelper.CURRENT_USE_COUNT_INT] = 4;
            CraftHook("PrintStart", "Finalizer", feed[2]);
            CraftHook("PrintStart", "Finalizer", feed[2]);
            Check(b.Lots[Economy.Key(supply)].Net == 12 && b.Balance(A.Suspense) == 3
                && b.Balance(A.Wip) == 0 && b.Journal.Last().Missing,
                "interrupted feed keeps actual use once in suspense");

            machine.batterySlot = new GameSlotInventory { parent = machine };
            var converter = machine.batterySlot.Add("converter");
            void Power(GameItem source)
            {
                object[] meter = { null };
                CraftHook("Converter", "Prefix", meter);
                Store.playerCash -= 3;
                CraftHook("Converter", "Postfix", source, true, meter[0]);
            }
            Power(converter);
            machine.tags[MachineProgressHelper.MACHINE_STATE_TAG] = 1;
            Power(machine.children.Add("converter"));
            Check(!b.Lots.ContainsKey(job) && b.Balance(A.Expense) == 6,
                "idle printer and unrelated power source cannot create WIP");
            Power(converter);
            Power(converter);
            Check(b.Lots[job].Net == 6 && b.Lots[job].Missing && b.Cash == Store.playerCash &&
                b.Journal.Count(e => e.Id.StartsWith("print.resume#")) == 1,
                "mid-print installation recognizes only later observed slot power");
            object[] unfinished = { machine, null };
            CraftHook("PrintDelivery", "Prefix", unfinished);
            CraftHook("PrintDelivery", "Finalizer", unfinished[1]);
            Check(b.Lots[job].Net == 6 && b.Journal.Last().Kind == Kind.Issue,
                "interrupted completion flags possibly resumable WIP");
            var item = Stock.Add("completed", 1, 99);
            FinishPrinter(chip, () => { }, item);
            Check(b.Lots[Economy.Key(item)].Net == 6 && b.Lots[Economy.Key(item)].Missing
                && b.Balance(A.Wip) == 0, "resumed print retains partial cost without adding full BASE");

            CraftHook("PrintStart", "Prefix", feed);
            var replacement = Reload(b);
            supply.tags[UseCountHelper.CURRENT_USE_COUNT_INT] = 3;
            CraftHook("PrintStart", "Postfix", feed[2]);
            CraftHook("PrintStart", "Finalizer", feed[2]);
            Check(!replacement.Lots.ContainsKey(job) && replacement.Lots[Economy.Key(supply)].Net == 12
                && b.Journal.Count == replacement.Journal.Count, "feed cannot cross a book replacement");
        }

        static void RecipeCosts()
        {
            var b = Start();
            var pack = Stock.Add("pack");
            pack.tags[MaterialCompactorHelper.COMPACTED_TAG] = 1;
            pack.tags["packed"] = 4;
            var stack = Stock.Add("wood", 3, 5);
            var tool = Stock.Add("template");
            var foreign = Stock.Add("foreign").children.Add("wood");
            Buy(pack, 12);
            Buy(stack, 15);
            Buy(tool, 9);
            object[] delivery = { null };
            CraftHook("RecipeDelivery", "Prefix", delivery);
            object[] craft = { new List<GameItem> { stack, stack, pack, tool, foreign }, null };
            CraftHook("Recipe", "Prefix", craft);
            pack.Destroy(); // last count tag is still four, unitCount is one
            stack.unitCount--;
            foreign.Destroy();
            var result = Stock.Add("poster", 2, 3);
            result.MoveTo(null);
            var other = Stock.Add("frame", 1, 2);
            CraftHook("Recipe", "Postfix", craft[1], new List<GameItem> { result, other, tool, result });
            CraftHook("Recipe", "Finalizer", craft[1]);
            Check(!b.Lots.ContainsKey("pool/poster") && b.Lots["pool/wood"].Qty == 3,
                "craft waits for TryCraftInside before mutating the book");
            result.MoveTo(Stock);
            CraftHook("RecipeDelivery", "Postfix", delivery[0], new List<GameItem>());
            CraftHook("RecipeDelivery", "Finalizer", delivery[0]);
            Check(b.Lots["pool/wood"].Qty == 2 && b.Lots["pool/wood"].Net == 10 && !b.Lots.ContainsKey("pool/pack")
                && b.Lots["pool/poster"].Net == 12.75m && b.Lots["pool/frame"].Net == 4.25m
                && b.Lots["pool/template"].Net == 9 && b.Lots["pool/template"].Qty == 1
                && b.Balance(A.Suspense) == 0, "whole compacted input, stack delta, owned parent, returned tool and duplicate references");

            b = Start();
            pack = Stock.Add("pack");
            pack.tags[MaterialCompactorHelper.COMPACTED_TAG] = 1;
            pack.tags["packed"] = 5;
            Buy(pack, 25);
            var battery = Stock.Add("battery", uniqueId: 52);
            battery.charge = 3;
            Buy(battery, 1);
            b.Import(Economy.Components(battery).Last(), 9, false);
            craft = new object[] { new List<GameItem> { pack, battery }, null };
            void Draw()
            {
                object[] meter = { battery, null };
                CraftHook("GridDraw", "Prefix", meter);
                battery.charge--;
                CraftHook("GridDraw", "Postfix", meter);
            }
            CraftHook("Recipe", "Prefix", craft);
            pack.tags["packed"] = 3;
            Draw();
            CraftHook("Recipe", "Postfix", craft[1], new List<GameItem> { Stock.Add("new") });
            CraftHook("Recipe", "Finalizer", craft[1]);
            Check(b.Lots["pool/new"].Net == 13 && b.Balance(A.Energy) == 6 && b.Balance(A.Expense) == 0
                && b.Lots["pool/pack"].Qty == 3, "recipe combines partial pack and measured energy");
            CraftHook("Recipe", "Prefix", craft);
            pack.tags["packed"] = 2;
            Draw();
            CraftHook("Recipe", "Finalizer", craft[1]); // interrupted before return
            Draw();
            Check(b.Balance(A.Energy) == 0 && b.Balance(A.Expense) == 6 && b.Balance(A.Wip) == 0
                && b.Balance(A.Suspense) == 5 && b.Lots["pool/pack"].Qty == 2,
                "interrupted craft clears scope, separates power and flags lost input once");

            b = Start();
            battery = Stock.Add("battery", uniqueId: 72);
            battery.charge = 4;
            Buy(battery, 7);
            b.Buy("charge", 12, Economy.Components(battery).Last());
            Store.playerCash -= 12;
            craft = new object[] { new List<GameItem> { battery }, null };
            CraftHook("Recipe", "Prefix", craft);
            Draw();
            battery.Destroy();
            CraftHook("Recipe", "Postfix", craft[1], new List<GameItem> { Stock.Add("assembly") });
            CraftHook("Recipe", "Finalizer", craft[1]);
            Check(b.Lots["pool/assembly"].Net == 19 && !b.Lots["pool/assembly"].Missing
                && b.Balance(A.Energy) == 0 && b.Balance(A.Expense) == 0 && b.Balance(A.Suspense) == 0,
                "recipe consumes battery body, measured draw and remaining charge exactly once");
            b.Close(1, Store.playerCash);
            b = Reload(b);
            var mixed = new Report(b, 1, 1);
            Check(mixed.Verified && mixed.BridgeCheck == 0 && mixed.Cash == 81 && mixed.Operating == -19 &&
                mixed.Inventory == 19 && mixed.Assets == 100 && mixed.Production == 19 && mixed.Power == 3 &&
                !mixed.LegacyRecipePower,
                $"recipe meters one unit at 3, keeps remaining charge in materials, reported power {mixed.Power}");

            b = Start();
            var raw = Stock.Add("ink");
            Buy(raw, 8);
            craft = new object[] { new List<GameItem> { raw }, null };
            CraftHook("RecipeDelivery", "Prefix", delivery);
            CraftHook("Recipe", "Prefix", craft);
            raw.Destroy();
            var rejected = Stock.Add("rejected");
            var leftovers = new List<GameItem> { rejected };
            CraftHook("Recipe", "Postfix", craft[1], leftovers);
            CraftHook("Recipe", "Finalizer", craft[1]);
            CraftHook("RecipeDelivery", "Postfix", delivery[0], leftovers);
            CraftHook("RecipeDelivery", "Finalizer", delivery[0]);
            Check(!b.Lots.ContainsKey("pool/rejected") && b.Balance(A.Suspense) == 8 && b.Balance(A.Wip) == 0,
                "unplaced return list prevents successful production");
            craft = new object[] { new List<GameItem>(), null };
            CraftHook("RecipeDelivery", "Prefix", delivery);
            CraftHook("Recipe", "Prefix", craft);
            CraftHook("Recipe", "Postfix", craft[1], new List<GameItem> { Stock.Add("mod", 2, 4) });
            CraftHook("Recipe", "Finalizer", craft[1]);
            CraftHook("RecipeDelivery", "Postfix", delivery[0], new List<GameItem>());
            CraftHook("RecipeDelivery", "Finalizer", delivery[0]);
            Check(b.Lots["pool/mod"].Net == 8 && b.Lots["pool/mod"].Estimated && b.Journal.Last().Missing &&
                b.Balance(A.Suspense) == 0 && b.Balance(A.Sales) == 0, "confirmed unpriced recipe uses BASE without revenue");
            CraftHook("Recipe", "Prefix", craft);
            CraftHook("Recipe", "Postfix", craft[1], new List<GameItem> { Stock.Add("preview") });
            CraftHook("Recipe", "Finalizer", craft[1]);
            Check(!b.Lots.ContainsKey("pool/preview"), "direct preview with no consumption skipped");
        }

        static void RecipeDraws()
        {
            foreach (int count in new[] { 0, 1, 2, 4 })
            {
                var b = Start();
                var cell = Stock.Add("battery", uniqueId: 73);
                cell.charge = 4;
                b.Import(Economy.Components(cell).Last(), 12, false);
                b.Gift("body", Economy.Describe(cell));
                object[] order = { null };
                object[] craft = { new List<GameItem> { cell }, null };
                CraftHook("RecipeDelivery", "Prefix", order);
                CraftHook("Recipe", "Prefix", craft);
                for (int i = 0; i < count; i++)
                {
                    object[] meter = { cell, null };
                    CraftHook("GridDraw", "Prefix", meter);
                    cell.charge--;
                    CraftHook("GridDraw", "Postfix", meter);
                }
                cell.Destroy();
                var products = new List<GameItem> { Stock.Add("assembly") };
                CraftHook("Recipe", "Postfix", craft[1], products);
                CraftHook("Recipe", "Postfix", craft[1], new List<GameItem>());
                CraftHook("Recipe", "Finalizer", craft[1]);
                CraftHook("RecipeDelivery", "Postfix", order[0], new List<GameItem>());
                CraftHook("RecipeDelivery", "Postfix", order[0], new List<GameItem>());
                CraftHook("RecipeDelivery", "Finalizer", order[0]);
                Economy.Audit(b);
                b.Close(1, Store.playerCash);
                b = Reload(b);
                var r = new Report(b, 1, 1);
                Check(r.Verified && !r.LegacyRecipePower && r.Operating == 0 && r.BridgeCheck == 0 &&
                    r.Inventory == 12 && r.Production == 12 && r.Power == count * 3 &&
                    b.Journal.Count(e => e.Kind == Kind.Finish) == 1 && b.Lots.Count == 1 &&
                    b.Lots["pool/assembly"].Net == 12, "one recipe delivery with repeated callbacks, draws " + count);
            }

            var book = Start();
            var battery = Stock.Add("battery", uniqueId: 74);
            battery.charge = 4;
            book.Import(Economy.Components(battery).Last(), 12, false);
            book.Gift("body", Economy.Describe(battery));
            object[] outer = { new List<GameItem> { battery }, null };
            object[] inner = { new List<GameItem> { battery }, null };
            CraftHook("Recipe", "Prefix", outer);
            CraftHook("Recipe", "Prefix", inner);
            object[] draw = { battery, null };
            CraftHook("GridDraw", "Prefix", draw);
            battery.charge--;
            CraftHook("GridDraw", "Postfix", draw);
            battery.Destroy();
            var items = new List<GameItem> { Stock.Add("product") };
            foreach (var call in new[] { inner, outer })
            {
                CraftHook("Recipe", "Postfix", call[1], items);
                CraftHook("Recipe", "Finalizer", call[1]);
            }
            Check(book.Lots.Count == 1 && book.Lots["pool/product"].Net == 12 &&
                book.Balance(A.Wip) == 0 && book.Balance(A.Expense) == 0 &&
                book.Journal.Count(e => e.Kind == Kind.Finish) == 1 && book.Journal.Last().Kind == Kind.Issue,
                "nested recipe owns its draw and materials once, outer overlap flagged");
            var spare = Stock.Add("battery", uniqueId: 75);
            spare.charge = 2;
            book.Import(Economy.Components(spare).Last(), 6, false);
            book.Gift("spare", Economy.Describe(spare));
            object[] late = { new List<GameItem> { spare }, null };
            CraftHook("Recipe", "Prefix", late);
            draw = new object[] { spare, null };
            CraftHook("GridDraw", "Prefix", draw);
            spare.charge--;
            CraftHook("GridDraw", "Postfix", draw);
            book.Close(1, 100);
            int countBefore = book.Journal.Count;
            CraftHook("Recipe", "Postfix", late[1], items);
            CraftHook("Recipe", "Finalizer", late[1]);
            Check(book.Journal.Count == countBefore && book.Balance(A.Energy) == 6,
                "late recipe callback cannot spend yesterday's draw on a new day");
        }

        static void CraftingReplay()
        {
            EnergyValueReplay();
            PrinterCosts();
            PrintInterruptions();
            RecipeCosts();
            RecipeDraws();
            PowerReplay();
        }
    }
}
