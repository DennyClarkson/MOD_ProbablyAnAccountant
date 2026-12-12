using System;
using System.Linq;

namespace ProbablyAccountant
{
    static class CraftTests
    {
        static void Check(bool condition, string scenario)
        {
            if (!condition) throw new Exception("Craft " + scenario);
        }

        internal static void Run()
        {
            RecipePower();
            var b = new Book("craft", 1);
            b.Opening(A.Cash, 100);
            var supply = new Part("pool/supply", "supply", 2, 1, A.Raw);
            var film = new Part("film", "film");
            b.Buy("supplies", 10, supply);
            b.Buy("film", 7, film);
            b.Nrv[supply.Key] = 7;
            b.Nrv[film.Key] = 7;
            b.Close(1, 83, true);
            var share = new UseShare(supply, 6, 2, 1);
            void Feed() => b.CraftStart("feed", "job", new[] { film }, new[] { share }, false);
            Feed();
            Feed();
            var left = b.Lots[supply.Key];
            Check(left.Qty == 1 && left.Cost == 6.67m && left.Reserve == 2
                && b.Lots["job"].Net == 9.33m && !b.Lots["job"].Missing
                && b.Journal.Last().Item.Contains("pool/supply ×2/6")
                && b.Journal.Count(e => e.Kind == Kind.Start) == 1, "mixed feed releases reserve once");
            b = Storage.Decode(Storage.Encode(b, null, null), b.Run, null);
            b.Finish("done", "job", new Part("print", "print"));
            var last = new Part("pool/supply", "supply", 1, 1, A.Raw);
            void Use(string id, int available, int used, int exhausted) =>
                b.CraftStart(id, "next", Array.Empty<Part>(),
                    new[] { new UseShare(last, available, used, exhausted) }, false);
            Use("part", 4, 1, 0);
            Check(b.Lots[last.Key].Qty == 1 && b.Lots[last.Key].Net == 3.5m &&
                b.Lots["next"].Net == 1.17m, "part-used stock remains one physical item");
            Use("last", 3, 3, 1);
            Check(!b.Lots.ContainsKey(last.Key) && b.Lots["next"].Net == 4.67m
                && b.Lots["print"].Net == 9.33m && b.Balance(A.Raw) == 0 && b.Cash == 83,
                "final uses take the rounded remainder after reload");
            b.Finish("done-next", "next", new Part("print", "print"));
            b.Close(2, 83);
            var report = new Report(b, 1, 2);
            Check(report.Verified && report.Production == 14 && report.BridgeCheck == 0 &&
                b.Lots["print"].Net == 14, "production and statements reconcile");

            b = new Book("invalid", 1);
            var machine = new Part("machine", "machine", 1, 1, A.Equipment);
            b.Import(machine, 25, false);
            b.Import(last, 13, false);
            b.Import(film, 1, false);
            b.CraftStart("reject", "job", new[] { film }, new[] {
                new UseShare(machine, 8, 1, 0), new UseShare(last, 4, 4, 0) }, false);
            Check(b.Lots[machine.Key].Net == 25 && b.Lots[last.Key].Net == 13 &&
                b.Lots["job"].Net == 1 && b.Lots["job"].Missing, "equipment and inconsistent use count stay untouched");
            Use("excess", 4, 5, 1);
            b.Finish("base", "next", new Part("new", "new", 2, 3));
            Check(b.Lots[last.Key].Net == 13 && b.Lots["new"].Net == 6 &&
                b.Balance(A.Suspense) == -6 && b.Journal.Last().Kind == Kind.Base, "bad count cannot invent known-zero cost");
            int position = b.Journal.Count;
            try
            {
                b.CraftStart("duplicate", "other", new[] { last }, new[] { new UseShare(last, 2, 1, 0) }, false);
                throw new Exception("overlap accepted");
            }
            catch (ArgumentException) { }
            Check(b.Journal.Count == position && b.Lots[last.Key].Net == 13 && !b.Lots.ContainsKey("other"),
                "overlap leaves both records retryable");
        }

        static void RecipePower()
        {
            var b = new Book("recipe", 1);
            var body = new Part("item/31/battery", "battery");
            string key = "power/" + body.Key;
            Part Charge(decimal n) => new Part(key, "battery", n, 1, A.Energy);
            var result = new Part("unit", "unit");
            b.Import(body, 7, false);
            b.Import(Charge(4), 12, true);
            string job = b.Id("recipe");
            bool Feed(int left) => b.RecipeInputs(job, new[] { body, Charge(left) }, new[] { Charge(1) });
            try { Feed(0); throw new Exception("bad material accepted"); }
            catch (ArgumentException) { }
            Check(b.Journal.Count == 2 && b.Lots[body.Key].Net == 7 && b.Lots[key].Net == 12 &&
                b.Balance(A.Wip) == 0 && b.Lots.Count == 2 && Feed(3), "failed material leaves meter retryable");
            b = Storage.Decode(Storage.Encode(b, null, null), b.Run, null);
            Check(!Feed(3) && b.Lots[job].Net == 19 && b.Lots[job].Estimated &&
                b.TraceCost(2, job) == 3 && b.TraceCost(3, job) == 16 &&
                b.TraceCost(2, key) == 3 && b.TraceCost(3, key) == 9, "one feed, two traceable sources");
            b.Finish("made", job, result);
            b.Close(1, 0);
            var rows = CsvTests.Read(LedgerCsv.Export(b, 1, 1, k => k, e => e.Id));
            var charges = rows.Where(row => row[9] == "aEnergy").ToArray();
            Check(charges.Length == 2 && charges[0][7] == "power.batch/" + job &&
                charges[0][10] == "3" && charges[0][17] == "1" && charges[1][7] == Book.RecipeMaterials + job &&
                charges[1][10] == "9" && charges[1][17] == "3" && charges.All(row => row[8] == "aWip" &&
                    row[14] == "" && row[16] == key), "CSV uses separate quantities without another cash leg");

            b = new Book("old", 1);
            b.Import(body, 7, false);
            b.Import(Charge(5), 15, false);
            b.Start("recipe.start#3", "old1", body, Charge(3), Charge(1));
            b.Finish("out1", "old1", result);
            b.Close(1, 0);
            b.Start("recipe.start#6", "old2", Charge(1));
            b.Finish("out2", "old2", result);
            b.Close(2, 0);
            b = Storage.Decode(Storage.Encode(b, null, null), b.Run, null);
            var old = new Report(b, 1, 1);
            var clear = new Report(b, 2, 2);
            Check(old.Power == 12 && old.LegacyRecipePower && clear.Power == 3 && !clear.LegacyRecipePower &&
                new Report(b, 1, 2).LegacyRecipePower, "keep old totals and flag only potentially mixed charges");

            b = new Book("overflow", 1);
            b.Import(body, 7, false);
            b.Import(Charge(2), 2, false);
            b.Post("limit", A.Wip, A.Debt, decimal.MaxValue - 1);
            try { Feed(1); throw new Exception("overflow accepted"); }
            catch (OverflowException) { }
            Check(b.Journal.Count == 3 && b.Balance(A.Wip) == decimal.MaxValue - 1 &&
                b.Lots[key].Qty == 2 && b.Lots[body.Key].Net == 7 && !b.Lots.ContainsKey(job),
                "second voucher overflow publishes neither voucher");
            b.ReversePost("limit");
            Check(Feed(1) && b.Lots[job].Net == 9, "both voucher IDs remain available");

            b = new Book("round", 1);
            b.Import(Charge(2), .01m, false);
            b.Gift("free", body);
            Feed(1);
            b.Finish("unit", job, result);
            b.Close(1, 0);
            var tiny = new Report(b, 1, 1);
            Check(tiny.Power == .01m && tiny.Inventory == .01m && tiny.Production == .01m &&
                tiny.BridgeCheck == 0 && tiny.Verified, "metered draw precedes rounding of the residual");
        }
    }
}
