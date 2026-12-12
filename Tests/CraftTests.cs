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
    }
}
