using System;
using System.Linq;

namespace ProbablyAccountant
{
    static class BridgeTests
    {
        static void Check(bool ok, string message)
        {
            if (!ok) throw new Exception("Reconciliation: " + message);
        }

        static Book TwoWeeks(bool reward, bool prize = false)
        {
            var b = new Book("weekly", 1) { Rate = .4641m };
            b.Opening(A.Cash, 50);
            for (int day = 1; day <= 14; day++)
            {
                b.Post(b.Id("sale"), A.Cash, A.Sales, 20, Flow.Operating);
                if (reward && day == 7)
                {
                    var ticket = new Part("ticket", "ticket");
                    if (prize) b.Buy("buy", 10, ticket);
                    b.Post(prize ? "prize" : "report.reward", A.Cash, A.Other, 100, Flow.Operating);
                    if (prize) b.Use("prize.ticket", ticket, A.Other);
                }
                b.Close(day, b.Cash);
            }
            return Storage.Decode(Storage.Encode(b, null, null), b.Run, null);
        }

        static void LoanValuation()
        {
            var b = TwoWeeks(false);
            var before = Dcf.AtClose(b, b.LastClose(14).Seal);
            b.AdvanceGeorgioLoan(25, 25);
            b.Post("vending.sale#1", A.Receivable, A.Sales, 17);
            b.Close(15, b.Cash);
            var loan = Dcf.AtClose(b, b.LastClose(15).Seal);
            Check(loan.NonOperating == 25 && loan.ExcessCash == before.ExcessCash - 25 &&
                loan.Equity == before.Equity && loan.SensitivityDown == before.SensitivityDown &&
                loan.SensitivityUp == before.SensitivityUp &&
                loan.Cases.Select(c => c.Equity).SequenceEqual(before.Cases.Select(c => c.Equity)),
                "all valuations include only identified principal, never vending sales");
            foreach (int model in new[] { 1, 2 })
            {
                var archive = new Entry { Kind = Kind.Seal, Day = 15, Rate = b.Rate, Model = model,
                    Valuation = before.Equity - 25 };
                var historical = Dcf.AtClose(b, archive);
                Check(historical != null && historical.NonOperating == 0 &&
                    historical.SensitivityUp == before.SensitivityUp - 25,
                    "legacy model " + model + " retains the original cash-only bridge");
            }
            b.CollectGeorgioLoan(10, 25, 10);
            b.Close(16, b.Cash);
            b = Storage.Decode(Storage.Encode(b, null, null), b.Run, null);
            Check(Dcf.AtClose(b, b.LastClose(16).Seal).NonOperating == 15 &&
                Dcf.AtClose(b, b.LastClose(15).Seal).NonOperating == 25 &&
                Dcf.AtClose(b, b.LastClose(14).Seal).NonOperating == 0,
                "historical valuations use their own principal after partial repayment and reload");
            b.ResumeAfterGap(22);
            b.Opening(A.Cash, 140);
            b.Opening(A.Receivable, 31);
            b.OpenGeorgioLoan(8);
            b.OpenGeorgioLoan(8);
            Check(b.GeorgioPrincipal(22) == 8 && b.Balance(A.Receivable) == 39 &&
                b.GeorgioPrincipal(16) == 15, "replacement balance after a gap does not stack with a previous loan");

            var legacy = new Book("old", 1);
            legacy.Opening(A.Cash, 100);
            legacy.Opening(A.Receivable, 50);
            legacy.Post("Georgio.loan#3", A.Receivable, A.Cash, 30, Flow.Investing);
            legacy.Post("Georgio.principal#4", A.Cash, A.Receivable, 7, Flow.Investing);
            for (int day = 1; day <= 14; day++)
            {
                legacy.Post(legacy.Id("sale"), A.Cash, A.Sales, 20, Flow.Operating);
                legacy.Close(day, legacy.Cash);
            }
            var old = Dcf.AtClose(legacy, legacy.LastClose(14).Seal);
            Check(legacy.Balance(A.Receivable) == 73 && old.NonOperating == 23,
                "identify old source IDs without guessing the origin of opening receivables");
            var unmarked = new Book("unmarked", 1);
            unmarked.Opening(A.Receivable, 50);
            unmarked.Close(1, 0);
            unmarked.LastClose(1).Seal.Model = 2;
            unmarked.CollectGeorgioLoan(23, 23, 23);
            Check(unmarked.GeorgioPrincipal(1) == 0 && unmarked.GeorgioPrincipal(2) == 0 &&
                unmarked.Balance(A.Receivable) == 27 && unmarked.Balance(A.Suspense) == 0,
                "an actual legacy repayment can clear old receivables without valuing unmarked balances");
        }

        public static void Run()
        {
            LoanValuation();
            var clean = TwoWeeks(false);
            var b = TwoWeeks(true);
            var rewarded = new Report(b, 1, 7);
            Check(rewarded.Verified && rewarded.EBIT == 140 && rewarded.OperatingOther == 100
                && rewarded.Free == 240 && rewarded.BridgeCheck == 0, "operating reward reconciles");
            var baseline = Dcf.AtClose(clean, clean.LastClose(14).Seal);
            var close = b.LastClose(14).Seal;
            var actual = Dcf.AtClose(b, close);
            Check(close.Model == Dcf.CurrentModel && close.Valuation.HasValue && actual.Equity == baseline.Equity + 100
                && actual.Cases[1].Forecast.SequenceEqual(baseline.Cases[1].Forecast),
                "nonrecurring receipts change excess cash alone");
            var old = new Entry { Day = 14, Kind = Kind.Seal, Rate = close.Rate, Model = 2 };
            Check(new Report(b, 1, 7, 2).BridgeCheck == 100 && Dcf.AtClose(b, old)?.Reason == "dcfGap",
                "historical model 2 keeps its original reason");
            var legacySample=Dcf.AtClose(b,old);
            Check(legacySample.BlockFrom==1 && legacySample.BlockTo==7 && legacySample.Explanation=="dcfBridge" &&
                legacySample.ActualWeeks(b).First().BridgeCheck==100 &&
                legacySample.ActualWeeks(b).Last().From==8,
                "archived evidence and gap explanation both use the archived model");
            old.Valuation = baseline.Equity;
            Check(Dcf.AtClose(clean, old)?.Equity == old.Valuation, "model 2 archival value");
            var prize = TwoWeeks(true, true);
            var week = new Report(prize, 1, 7);
            Check(week.Verified && week.OperatingOther == 90 && week.Profit == 230 && week.BridgeCheck == 0
                && prize.LastClose(14).Seal.Valuation.HasValue, "ticket consumption reduces one-off winnings");
            var equipment = new Part("machine", "machine", 1, 10, A.Equipment);
            b.Buy("machine", 15, equipment);
            b.Sell("disposal", 25, equipment);
            b.Post("loan.return", A.Cash, A.Other, 6, Flow.Investing);
            b.Close(15, b.Cash);
            var assets = new Report(b, 15, 15);
            Check(assets.Verified && assets.OperatingOther == 0 && assets.Profit == 16
                && assets.Investing == 16 && assets.BridgeCheck == 0, "asset and loan return stay investing");

            var exchange = new Book("exchange", 1);
            var body = new Part("battery", "battery", 1, 10);
            var power = new Part("power", "battery", 5, 1, A.Energy);
            exchange.Import(body, 10, false);
            exchange.Import(power, 5, false);
            exchange.Start("barter.out#1", "barter", body, power);
            exchange.Finish("barter.in#2", "barter", new Part("item", "item"));
            exchange.Close(1, 0);
            var swap = new Report(exchange, 1, 1);
            Check(swap.Power == 0 && swap.Production == 0 && swap.Inventory == 15 && swap.Verified,
                "bartered stored energy is not power consumed");

            var estimated = new Book("estimates", 1);
            estimated.Opening(A.Cash, 100);
            var part = new Part("part", "part");
            for (int day = 1; day <= 21; day++)
            {
                if (day == 7) estimated.Buy("bundle", 100, part, equipment);
                if (day == 15) estimated.Sell("bundle.sale", 120, part, equipment);
                estimated.Close(day, estimated.Cash);
            }
            estimated = Storage.Decode(Storage.Encode(estimated, null, null), estimated.Run, null);
            Check(estimated.Lots.Count == 0 && new Report(estimated, 8, 14).Estimated
                && new Report(estimated, 15, 15).Estimated && !new Report(estimated, 16, 21).Estimated,
                "estimated lots survive across idle weeks only until disposal");

            var gaps = new Book("gaps", 1);
            gaps.Opening(A.Cash, 100);
            gaps.Close(1, 100);
            gaps.ResumeAfterGap(4);
            gaps.Opening(A.Cash, 120);
            gaps.Close(4, 130);
            var links = gaps.Journal.Where(e => Report.InFlow(gaps, e, Flow.Unclassified)).ToList();
            Check(links.Count == 1 && links[0].Kind == Kind.Adjust
                && links[0].Lines.Sum(l => l.Delta(A.Cash)) == new Report(gaps, 4, 4).Unknown,
                "cash-flow drilldown excludes reversal of unrecorded interval");
            gaps.Post("today", A.Cash, A.Sales, 20, Flow.Operating);
            Check(!Report.InFlow(gaps, gaps.Journal.Last(), Flow.Operating), "unclosed cash excluded");
        }
    }
}
