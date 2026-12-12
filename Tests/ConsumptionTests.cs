using System;
using System.Linq;

namespace ProbablyAccountant
{
    static class ConsumptionTests
    {
        static void Check(bool ok, string scenario)
        {
            if (!ok) throw new Exception("Consumption " + scenario);
        }

        public static void Run()
        {
            var b = new Book("bottle", 1);
            b.Opening(A.Cash, 100);
            var full = new Part("item/1/full", "full", 1, 7);
            var empty = new Part("item/2/empty", "empty", 1, 2);
            Check(!b.Drink("use", full, empty) && b.Lots.Count == 0, "no source");
            b.Buy("buy", 10, full);
            Check(!b.Drink("use", full, new Part("other", "empty", 1, 0))
                && !b.Drink("use", full, new Part("other", "empty", 1, 7))
                && !b.Drink("use", full, new Part("other", "empty", 2, 2))
                && b.Journal.Count == 2 && b.Lots[full.Key].Cost == 10, "invalid evidence is retryable");
            Check(b.Drink("use", full, empty) && b.Drink("use", full, empty)
                && b.Journal.Count == 3 && !b.Lots.ContainsKey(full.Key)
                && b.Lots[empty.Key].Net == 2.86m && b.Lots[empty.Key].Estimated
                && b.Journal.Last().Estimated && b.Journal.Last().Lines.Single().Flow == Flow.None
                && b.Balance(A.Draw) == 7.14m && b.Balance(A.Goods) == 2.86m, "new bottle once");
            b.Close(1, 90);
            var report = new Report(b, 1, 1);
            Check(report.Verified && report.Profit == 0 && report.Operating == -10
                && report.BridgeCheck == 0 && report.EquityCheck == 0, "noncash drawing");
            b.Sell("resale", 4, empty);
            Check(b.Balance(A.Cost) == 2.86m && b.Balance(A.Goods) == 0, "residual sale basis");

            b = new Book("wine", 1);
            full = new Part("item/3/wine", "wine", 1, 8);
            empty = new Part(full.Key, full.Type, 1, 3);
            b.Import(full, 20, false);
            b.Nrv[full.Key] = 13;
            b.Close(1, 0, true);
            Check(b.Drink("use", full, empty) && b.Lots.Count == 1 && b.Lots[full.Key].Qty == 1
                && b.Lots[full.Key].Cost == 7.5m && b.Lots[full.Key].Reserve == 2.62m
                && b.Balance(A.Draw) == 8.12m && b.Balance(A.Goods) == 4.88m, "same bottle after impairment");
            b = Storage.Decode(Storage.Encode(b, null, null), b.Run, null);
            b.Drink("use", full, empty);
            b.Nrv[full.Key] = 50;
            b.Close(2, 0, true);
            Check(b.Lots[full.Key].Net == 7.5m && b.Balance(A.Goods) == 7.5m
                && b.Balance(A.Draw) == 8.12m, "reversal limited to retained ceiling after reload");

            b = new Book("gift", 1);
            var power = new Part("power/body", "battery", 9, 1, A.Energy);
            var body = new Part("body", "battery");
            Check(!b.NewGift("cell", new[] { body, body }) && b.Lots.Count == 0, "duplicate component");
            Check(b.NewGift("cell", new[] { body, power }) && b.NewGift("cell", new[] { body, power })
                && b.Lots[power.Key].Qty == 9 && b.Lots[body.Key].Qty == 1
                && b.Journal.Single().Kind == Kind.Gift && b.Journal.Single().Lines.Count == 0
                && b.Lots.Values.All(l => !l.Missing && !l.Estimated && l.Net == 0), "free body and charge");
            Check(!b.NewGift("again", new[] { full, power }) && !b.Lots.ContainsKey(full.Key),
                "conflicting charge blocks whole receipt");
            b.Gift("free", full);
            Check(b.Drink("free.use", full, empty) && b.Balance(A.Draw) == 0
                && b.Lots[full.Key].Net == 0 && !b.Lots[full.Key].Missing, "free drink stays free");
            b = new Book("missing", 1);
            b.Import(full, null);
            Check(!b.Drink("use", full, empty) && b.Lots[full.Key].Missing && b.Journal.Count == 1,
                "unpriced drink is not a gift");
        }
    }
}
