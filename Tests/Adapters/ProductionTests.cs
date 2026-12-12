using System;
using System.Linq;

namespace ProbablyAccountant
{
    static partial class AdapterTests
    {
        static void Machine(string patch, string method, params object[] args) =>
            Call(typeof(OtherProduction), patch, method, args);

        static void Recycle(GameItem machine, int after, int cost, bool deliver = true, bool transfer = false)
        {
            var input = new GameInventory();
            var output = new GameInventory();
            var junk = input.Add("junk");
            Buy(junk, cost);
            object[] args = { machine, input, output, null };
            Machine("Recycle", "Prefix", args);
            Machine("ProgressChange", "Prefix", machine, "glass");
            machine.progress = after;
            machine.count = 1;
            if (transfer) junk.MoveTo(Stock);
            else junk.Destroy();
            if (deliver)
            {
                Machine("RecyclerYield", "Prefix", output, "metal");
                Machine("RecyclerYield", "Prefix", output, "glass");
                output.Add("metal", 1, 10);
                output.Add("glass", 1, 15);
            }
            Machine("Completed", "Prefix", machine);
            Machine("Recycle", "Finalizer", args[3]);
        }

        static void Recycling()
        {
            var b = Start();
            var recycler = Stock.Add("recycler", uniqueId: 1);
            string carry = "recycle/progress/" + Economy.Key(recycler);
            Recycle(recycler, 5000, 12, deliver: false);
            Check(b.Lots[carry].Qty == .5m && b.Lots[carry].Net == 12, "progress-only batch");
            b.Close(1, Store.playerCash);
            b = Reload(b);
            Recycle(recycler, 5000, 13);
            Check(b.Day == 2 && b.Lots[carry].Net == 5 && b.Lots["pool/metal"].Net == 8 &&
                b.Lots["pool/glass"].Net == 12 && b.Cash == 75, "cross-day split of 25 into 5 WIP, 8 metal, 12 glass");

            b = Start();
            recycler = Stock.Add("recycler", uniqueId: 1);
            recycler.progress = 3000;
            Recycle(recycler, 5000, 25);
            Check(b.Lots[carry].Net == 5 && b.Lots[carry].Missing && b.Lots["pool/metal"].Net == 8 &&
                b.Lots["pool/glass"].Net == 12, "missing opening progress retains traceable cost");
            recycler.progress = 9000;
            Recycle(recycler, 3000, 25);
            Check(!b.Lots.ContainsKey(carry) && b.Balance(A.Suspense) == 5 && b.Journal.Last().Kind == Kind.Issue,
                "mismatched carry moved to suspense");

            b = Start();
            recycler = Stock.Add("recycler", uniqueId: 1);
            Recycle(recycler, 0, 10, transfer: true);
            Check(!b.Lots.ContainsKey("pool/metal") && b.Lots["pool/junk"].Cost == 10 &&
                b.Journal.Last().Kind == Kind.Issue, "transfer cannot establish consumption");
            b = Start();
            recycler = Stock.Add("recycler");
            Recycle(recycler, 5000, 10, deliver: false);
            Check(b.Balance(A.Wip) == 0 && b.Journal.Last().Kind == Kind.Issue, "no carry for an unnumbered recycler");
        }

        static void Deconstruction(bool delivered)
        {
            var b = Start();
            var machine = Stock.Add("deconstructor", uniqueId: 1);
            var input = new GameInventory();
            var output = new GameGridInventory();
            var body = input.Add("body");
            var part = body.children.Add("part");
            var stack = output.Add("metal", 2);
            Buy(body, 10);
            Buy(part, 3);
            Buy(stack, 8);
            object[] args = { machine, input, output, null };
            Machine("Deconstruct", "Prefix", args);
            Machine("Carried", "Prefix", part, output);
            part.MoveTo(output);
            Machine("Carried", "Postfix", part, output, true);
            body.Destroy();
            Machine("MaterialYield", "Prefix", output, "metal");
            if (delivered) stack.unitCount++;
            Machine("Completed", "Prefix", machine);
            Machine("Deconstruct", "Finalizer", args[3]);
            var metal = b.Lots["pool/metal"];
            if (delivered)
                Check(metal.Qty == 3 && metal.Net == 18 && b.Lots["pool/part"].Net == 3 &&
                    !b.Lots.ContainsKey("pool/body"), "stack growth and intact component transfer");
            else
                Check(metal.Qty == 2 && metal.Net == 8 && b.Lots["pool/body"].Net == 10 &&
                    b.Journal.Last().Kind == Kind.Issue, "unmatched material delivery blocks the batch");
        }

        static void Furnace(string supply, bool missing = false, bool late = false, bool success = true)
        {
            var b = Start();
            var furnace = Stock.Add("furnace");
            var source = furnace.children.Add(supply);
            var ore = furnace.children.Add("common_ore", 2);
            if (!missing) Buy(ore, 22);
            if (supply == "battery")
            {
                source.charge = 1;
                b.Gift("shell", Economy.Describe(source));
                b.Buy("energy", 3, Economy.Components(source).Single(p => p.Account == A.Energy));
                Store.playerCash -= 3;
            }
            object[] draw = { source, null };
            Call(typeof(Economy), "BatteryDraw", "Prefix", draw);
            if (supply == "converter")
            {
                object[] quote = { null };
                Call(typeof(Economy), "Converter", "Prefix", quote);
                Store.playerCash -= 3;
                Call(typeof(Economy), "Converter", "Postfix", source, true, quote[0]);
            }
            if (supply == "service")
            {
                Store.playerCash -= 5;
                Call(typeof(Economy), "Service", "Postfix", StoreService.POWER_SERVICE, 5);
            }
            if (supply == "battery" && success) source.charge--;
            Call(typeof(Economy), "BatteryDraw", "Postfix", source, 1, success, draw[1]);
            ore.Destroy();
            var ingot = furnace.children.Add("metal_ingot", 1, 50);
            if (late) UnityEngine.Time.frameCount++;
            Machine("Completed", "Prefix", furnace);
            Machine("Completed", "Prefix", furnace);
            if (!success || late)
            {
                Check(!b.Lots.ContainsKey(Economy.Key(ingot)) && b.Balance(A.Expense) == (late ? 3 : 0) &&
                    b.Lots[Economy.Key(ore)].Net == 22, late ? "late furnace callback" : "failed power draw");
                return;
            }

            var result = b.Lots[Economy.Key(ingot)];
            int power = supply == "battery" || supply == "converter" ? 3 : 0;
            int traced = (missing ? 0 : 22) + power;
            Check(result.Qty == 1 && result.Net == (traced == 0 ? 50 : traced) &&
                result.Missing == (missing && traced != 0) && b.Cash == Store.playerCash &&
                b.Balance(A.Wip) == 0 && b.Balance(A.Expense) == (supply == "service" ? 5 : 0) &&
                b.Balance(A.Suspense) == (traced == 0 ? -50 : 0) &&
                b.Journal.Count(e => e.Kind == Kind.Move) == (power == 0 ? 0 : 1),
                "furnace " + supply + (missing ? " with missing material" : "") + " and duplicate callback");
        }

        static void Production()
        {
            GrowingReplay();
            Recycling();
            RecyclerDisposals();
            Deconstruction(true);
            Deconstruction(false);
            NightSalvageReplay();
            Furnace("battery");
            Furnace("converter");
            Furnace("service");
            Furnace("free");
            Furnace("converter", missing: true);
            Furnace("free", missing: true);
            Furnace("battery", late: true);
            Furnace("battery", success: false);
        }
    }
}
