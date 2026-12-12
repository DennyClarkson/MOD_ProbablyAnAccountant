using System;
using System.Collections.Generic;
using System.Linq;

namespace ProbablyAccountant
{
    internal static class DailyTests
    {
        static void Check(bool condition, string test)
        {
            if (!condition) throw new Exception("Daily books: " + test);
        }

        static Book RoundTrip(Book source)
        {
            var blocks = new Dictionary<string, byte[]>();
            string token = Storage.Encode(source, (k, v) => blocks.Add(k, v),
                k => blocks.TryGetValue(k, out var v) ? v : null);
            return Storage.Decode(token, source.Run, k => blocks[k]);
        }

        static void Totals(TAccount t, decimal open, decimal dr, decimal cr, decimal close, string test)
        {
            Check(t.Open == open && t.Dr == dr && t.Cr == cr && t.Closing == close, test);
            Check(t.Left.Sum(row => row.Amount) == dr && t.Right.Sum(row => row.Amount) == cr,
                test + " detail sums");
        }

        // The reader displays the one-based journal position, including intervening day seals.
        static void Row(Book book, TAccount.Posting row, int voucher,
            string source, int day, A against, decimal amount)
        {
            Check(row.Index + 1 == voucher, source + " voucher number");
            var entry = book.Journal[row.Index];
            Check(entry.Id == source && entry.Day == day, source + " voucher target");
            Check(row.Against == against && row.Amount == amount, source + " counterpart");
        }

        static void CheckDates(Book b)
        {
            var first = new TAccount(b, A.Cash, 6, 6);
            Totals(first, 0, 500, 120, 380, "opening day");
            Row(b, first.Left.Single(), 1, "opening#1", 6, A.Capital, 500);
            Check(first.Right.Count == 2, "split purchase has two cash credits");
            Row(b, first.Right[0], 2, "bundle", 6, A.Goods, 80);
            Row(b, first.Right[1], 2, "bundle", 6, A.Raw, 40);

            var second = new TAccount(b, A.Cash, 7, 7);
            Totals(second, 380, 70, 5, 445, "sale and expense");
            Row(b, second.Left.Single(), 4, "sale", 7, A.Sales, 70);
            Row(b, second.Right.Single(), 5, "fee", 7, A.Expense, 5);
            var stock = new TAccount(b, A.Goods, 7, 7);
            Totals(stock, 80, 0, 40, 40, "cost release");
            Row(b, stock.Right.Single(), 4, "sale", 7, A.Cost, 40);
            Row(b, new TAccount(b, A.Cost, 7, 7).Left.Single(), 4, "sale", 7, A.Goods, 40);

            var idle = new TAccount(b, A.Cash, 8, 8);
            Totals(idle, 445, 0, 0, 445, "empty day carries opening");
            Check(idle.Left.Count == 0 && idle.Right.Count == 0, "no synthetic lines");
            Totals(new TAccount(b, A.Cash, 6, 7), 0, 570, 125, 445, "comparison period");
            var current = new TAccount(b, A.Cash, 8, 9);
            Totals(current, 445, 45, 30, 460, "current period includes unclosed trades");
            Row(b, current.Left.Single(), 8, "later", 9, A.Sales, 45);
            Row(b, current.Right.Single(), 9, "restock", 9, A.Goods, 30);
            Totals(new TAccount(b, A.Sales, 8, 9), -70, 0, 45, -115, "credit balances retain sign");
            var report = Report.WeekToDate(b);
            Check(report.Days == 1 && report.Cash == 445 && report.Revenue == 0, "closed reports exclude today");
        }

        static void Dates()
        {
            var mixed = new Book("mixed", 1);
            mixed.Opening(A.Cash, 200);
            Part Item(int n) => new Part("item/"+n+"/fruit","fruit",1,16);
            mixed.Buy("three",48,Item(760),Item(761),Item(762));
            mixed.Gift("gift",Item(763));
            mixed.Sell("paid",21,Item(760));
            mixed.Sell("free",0,Item(761));
            mixed.Issue("test");
            var t = new TAccount(mixed,A.Cash,1,1);
            Check(t.Right.Select(x=>x.Item).SequenceEqual(new[]{Item(760).Key,Item(761).Key,Item(762).Key})
                && t.Right.All(x=>x.Amount==16 && x.Index==1),"distinguish identical split amounts");
            Check(t.NonCash==2 && mixed.Journal.Where(e=>Report.InFlow(mixed,e,Flow.None,true))
                .Select(e=>e.Id).SequenceEqual(new[]{"gift","free"}),"two stock moves without a cash posting");
            mixed.Close(1,mixed.Cash);
            var frozen=RoundTrip(mixed);
            Check(new TAccount(frozen,A.Cash,1,1).NonCash==2 &&
                frozen.Journal.Count(e=>Report.InFlow(frozen,e,Flow.None))==2,
                "noncash filter excludes seals and cash sale cost entries");

            var b = new Book("daily", 6);
            var unit = new Part("stock", "goods");
            b.Opening(A.Cash, 500);
            b.Buy("bundle", 120, new Part("stock", "goods", 2), new Part("material", "material", 1, 1, A.Raw));
            b.Close(6, 380);
            b.Sell("sale", 70, unit);
            b.Post("fee", A.Expense, A.Cash, 5, Flow.Operating);
            b.Close(7, 445);
            b.Close(8, 445);
            var checkpoint = RoundTrip(b);
            b.Sell("later", 45, unit);
            b.Buy("restock", 30, new Part("stock", "goods", 2));
            CheckDates(b);
            var restored = RoundTrip(b);
            restored.Sell("later", 45, unit);
            CheckDates(restored);
            Check(restored.Journal.Count == 9 && restored.Lots["stock"].Qty == 2, "no replay after load");
            Totals(new TAccount(checkpoint, A.Cash, 9, 9), 445, 0, 0, 445, "old checkpoint has no future");
            checkpoint.Sell("later", 100, unit);
            var branch = new TAccount(checkpoint, A.Cash, 9, 9);
            Row(checkpoint, branch.Left.Single(), 8, "later", 9, A.Sales, 100);
            Check(checkpoint.Cash == 545 && restored.Cash == 460, "same voucher number on independent branches");
            restored.Close(9, 460);
            foreach (A account in Enum.GetValues(typeof(A)))
            {
                var daily = new TAccount(restored, account, 9, 9);
                Check(daily.Closing == restored.Balance(account), "working balance " + account);
            }
        }

        static void LoanHistory()
        {
            var b = new Book("principal", 1);
            b.Opening(A.Cash, 500);
            b.Opening(A.Receivable, 30);
            for (int day = 1; day <= 14; day++)
            {
                b.Post(b.Id("vending.sale"), A.Receivable, A.Sales, 2);
                b.Post(b.Id("sale"), A.Cash, A.Sales, 10, Flow.Operating);
                b.Close(day, b.Cash);
            }
            Check(b.GeorgioPrincipal(14, true) == 0 && b.Balance(A.Receivable) == 58,
                "modern till imports and unpaid vending sales cannot settle a loan");
            var before = b.LastClose(14).Seal.Valuation;
            b.AdvanceGeorgioLoan(40, 40);
            b.AdvanceGeorgioLoan(40, 40);
            b.CollectGeorgioLoan(12, 40, 12);
            b.AdvanceGeorgioLoan(15, 55);
            b.Close(15, b.Cash);
            var fork = RoundTrip(b);
            fork.RestoreIndex();
            fork.CollectGeorgioLoan(12, 55, 12);
            Check(fork.GeorgioPrincipal(15) == 43 && fork.GeorgioPrincipal(14) == 0 &&
                before.HasValue && Dcf.AtClose(fork, fork.LastClose(15).Seal)?.Equity == before,
                "duplicate notifications and repeated index rebuilds preserve the historical valuation");
            b.CollectGeorgioLoan(50, 55, 62);
            b.CollectGeorgioLoan(50, 55, 62);
            fork.CollectGeorgioLoan(5, 55, 17);
            Check(b.GeorgioPrincipal(16) == 0 && b.Balance(A.Other) == -7 && b.Balance(A.Receivable) == 58 &&
                fork.GeorgioPrincipal(16) == 38, "excess repayment is income only on the paid-off branch");
            fork.ResumeAfterGap(20);
            fork.Opening(A.Receivable, 8);
            fork.OpenGeorgioLoan(11);
            fork = RoundTrip(fork);
            Check(fork.GeorgioPrincipal(20, true) == 11 && fork.GeorgioPrincipal(16) == 38 &&
                fork.GeorgioPrincipal(15) == 43 && RoundTrip(b).GeorgioPrincipal(20) == 0,
                "gap resets principal without crossing branches or changing the open tail");

            var legacy = new Book("unmarked", 1);
            legacy.Opening(A.Receivable, 20);
            legacy.Close(1, 0);
            legacy.LastClose(1).Seal.Model = 2;
            legacy = RoundTrip(legacy);
            legacy.CollectGeorgioLoan(5, 20, 5);
            legacy.Post("Georgio.loan#5", A.Receivable, A.Cash, 9, Flow.Investing);
            legacy.Post("Georgio.principal#6", A.Cash, A.Receivable, 2, Flow.Investing);
            legacy = RoundTrip(legacy);
            Check(legacy.GeorgioPrincipal(1) == 0 && legacy.GeorgioPrincipal(1, true) == 20 &&
                legacy.GeorgioPrincipal(2) == 7 && legacy.GeorgioPrincipal(2, true) == 22 &&
                legacy.Balance(A.Suspense) == 0, "old opening settles a payment without reducing a later advance");
        }

        static void Upgrades()
        {
            var b = new Book("upgrade", 1) { AssetLife = 2 };
            b.Opening(A.Cash, 1000);
            b.Buy("machine", 200, new Part("press", "machine", 1, 1, A.Equipment));
            b.Buy("supplies", 120, new Part("chip", "chip", 4, 1, A.Raw));
            b.Nrv["chip"] = 80;
            b.Close(1, 680, true);
            var pair = new Part("chip", "chip", 2, 1, A.Raw);
            b.Upgrade("improve", pair, "press");
            b = RoundTrip(b);
            b.Upgrade("improve", pair, "press");
            var parts = b.Lots["chip"];
            var machine = b.Lots["press"];
            Check(parts.Qty == 2 && parts.Cost == 60 && parts.Reserve == 20, "upgrade transfers net material cost");
            Check(machine.Qty == 1 && machine.Cost == 240 && machine.Reserve == 0 && machine.Net == 240,
                "upgrade preserves equipment and capitalises only the parts' net value");
            Check(b.Cash == 680 && b.Balance(A.Raw) == 40 && b.Balance(A.Accum) == 0,
                "upgrade does not spend twice");
            var equipment = new TAccount(b, A.Equipment, 2, 2);
            Totals(equipment, 200, 40, 0, 240, "capitalised improvement");
            Check(equipment.Left.Single().Against == A.Raw, "upgrade counterpart");
            int count = b.Journal.Count;
            try { b.Upgrade("invalid", pair, "chip"); throw new Exception("accepted self-upgrade"); }
            catch (ArgumentException) { }
            Check(b.Journal.Count == count && b.Lots["chip"].Qty == 2, "invalid upgrade is atomic");
            b.Close(2, 680);
            Check(b.Lots["press"].Net == 240, "old equipment life is ignored");
            b.Upgrade("renew", pair, "press");
            machine = b.Lots["press"];
            Check(!b.Lots.ContainsKey("chip") && machine.Qty == 1 && machine.Net == 280 &&
                machine.Reserve == 0, "second improvement retains both upgrades");
            Check(b.Balance(A.Raw) == 0 && b.Balance(A.Equipment) == 280 && b.Balance(A.Accum) == 0,
                "remaining equipment reconciles");
            int last = 5 * Period.Month;
            while (b.Day <= last)
            {
                b.Close(b.Day, 680);
                if (b.Day == Period.Month + 1) b = RoundTrip(b);
            }
            var held = new Report(b, 3, last);
            Check(held.Verified && held.Profit == 0 && held.Depreciation == 0 && held.Cash == 680 &&
                held.Assets == 960 && b.Lots["press"].Net == 280, "long-term upgraded asset stays at cost");
            Check(!b.HasLegacyDepreciation && !b.Journal.Any(e => e.Kind == Kind.Depreciation), "no periodic equipment entries");
            Totals(new TAccount(b, A.Accum, 1, last), 0, 0, 0, 0, "no accumulated depreciation");
            b.Sell("disposal", 250, new Part("press", "machine", 1, 1, A.Equipment));
            b.Close(last + 1, 930);
            var disposed = new Report(b, last + 1, last + 1);
            Check(!b.Lots.ContainsKey("press") && disposed.Verified && disposed.Profit == -30 &&
                disposed.Investing == 250 && disposed.End[A.Equipment] == 0, "sell against full improved cost");
        }

        static void LegacyEquipment()
        {
            // Construct one old-format voucher and its matching lot before loading it.
            var b = new Book("legacy", 1) { AssetLife = 10 };
            b.Import(new Part("press", "machine", 1, 1, A.Equipment), 200, false);
            b.Post("dep/1/press", A.Depreciation, A.Accum, 20);
            Check(b.HasLegacyDepreciation, "legacy balances are visible with older event labels");
            b.Journal.Last().Kind = Kind.Depreciation;
            b.Lots["press"].Life = 10;
            b.Lots["press"].Used = 1;
            b.Lots["press"].Reserve = 20;
            b.Close(1, 0);
            b = RoundTrip(b);
            b.Close(2, 0);
            Row(b, new TAccount(b, A.Depreciation, 1, 1).Left.Single(), 2, "dep/1/press", 1, A.Accum, 20);
            Totals(new TAccount(b, A.Accum, 2, 2), -20, 0, 0, -20, "keep old reserve without new charges");
            Check(b.Lots["press"].Net == 180 && !b.Lots["press"].HasEstimatedCost &&
                !b.LastClose(2).Seal.Estimated && new Report(b, 2, 2).Profit == 0 &&
                b.Journal.Count(e => e.Kind == Kind.Depreciation) == 1, "legacy history preserved");
            b.Sell("sale", 190, new Part("press", "machine", 1, 1, A.Equipment));
            b.Close(3, 190);
            Check(b.HasLegacyDepreciation && RoundTrip(b).HasLegacyDepreciation,
                "zero accumulated depreciation after disposal keeps prior history visible");
            var disposal = new Report(RoundTrip(b), 3, 3);
            Check(disposal.Verified && !disposal.Estimated && disposal.Profit == 10 && disposal.Investing == 190 &&
                disposal.End[A.Equipment] == 0 && disposal.End[A.Accum] == 0 && disposal.Depreciation == 0,
                "legacy sale clears only the historical reserve and releases net cost");
            b.Journal.Clear();
            b.RestoreIndex();
            Check(!b.HasLegacyDepreciation, "a replacement history clears the legacy flag");
        }

        static void Portions()
        {
            var b = new Book("portion", 1);
            b.Opening(A.Cash, 100);
            var bottle = new Part("bottle", "drink");
            b.Buy("drink", 50.05m, bottle);
            b.Nrv["bottle"] = 40.04m;
            b.Close(1, 49.95m, true);
            b.Portion("pour", "bottle", .5m);
            b = RoundTrip(b);
            b.Portion("pour", "bottle", .5m);
            var remaining = b.Lots["bottle"];
            Check(remaining.Qty == 1 && remaining.Cost == 25.02m && remaining.Reserve == 5,
                "partial serving keeps container and rounded residual");
            Check(remaining.Estimated && remaining.Net == 20.02m && b.Balance(A.Goods) == 20.02m,
                "partial serving releases proportional reserve");
            Totals(new TAccount(b, A.Cost, 2, 2), 0, 20.02m, 0, 20.02m, "serving cost once");
            int count = b.Journal.Count;
            foreach (decimal fraction in new[] { 0m, -.1m, 1.01m })
            {
                try { b.Portion("bad", "bottle", fraction); throw new Exception("accepted invalid serving"); }
                catch (ArgumentException) { }
            }
            Check(b.Journal.Count == count && b.Lots["bottle"].Net == 20.02m, "bad fractions leave no posting");
            b.Portion("last", "bottle", 1);
            Check(b.Lots["bottle"].Qty == 1 && b.Lots["bottle"].Cost == 0 && b.Lots["bottle"].Reserve == 0,
                "empty container retained until disposal");
            b.Use("discard", bottle, A.Loss);
            b.Close(2, 49.95m);
            var r = new Report(b, 2, 2);
            Check(!b.Lots.ContainsKey("bottle") && r.Verified && r.Inventory == 0 && r.Cost == 40.04m &&
                r.Profit == -40.04m && r.Operating == 0, "empty container has no second expense");
        }

        public static void Run()
        {
            Dates();
            LoanHistory();
            Upgrades();
            LegacyEquipment();
            Portions();
        }
    }
}
