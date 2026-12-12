using System;
using System.Linq;

namespace ProbablyAccountant
{
    static class FinanceTests
    {
        static void Check(bool ok, string message)
        {
            if (!ok) throw new Exception("Finance: " + message);
        }

        static Book Reload(Book b) => Storage.Decode(Storage.Encode(b, null, null), b.Run, null);

        static void Refunds()
        {
            var b = new Book("refund", 1) { Rate = .4641m };
            var machine = new Part("press", "press", 1, 1, A.Equipment);
            b.Opening(A.Cash, 1000);
            for (int day = 1; day <= 35; day++)
            {
                if (day % 7 == 1) b.Post(b.Id("sale"), A.Cash, A.Sales, 100, Flow.Operating);
                if (day == 7) b.Post("outside", A.Shop, A.Cash, 400, Flow.Investing);
                if (day == 8)
                {
                    b.ReversePost("outside");
                    b.Buy("equipment", 40, machine);
                    b.Post("short", A.Equipment, A.Cash, 40, Flow.Investing);
                    b.Post("inside", A.Shop, A.Cash, 400, Flow.Investing);
                }
                if (day == 9) b.ReversePost("short");
                if (day == 14) b.Sell("dispose", 60, machine);
                if (day == 15) b.ReversePost("inside");
                b.Close(day, b.Cash);
            }
            b = Reload(b);
            var report = new Report(b, 8, 35);
            var seal = b.LastClose(35).Seal;
            var d = Dcf.AtClose(b, seal);
            Check(report.Capex == -360 && report.Investing == 420 && report.Free == 760 &&
                report.BridgeCheck == 0 && report.Cash == 1520, "keep all realised refunds in cash flow");
            Check(seal.Model == 4 && d.From == 8 && d.Cases[1].Reinvestment == .1m &&
                d.Cases[1].Forecast.All(x => x == 90) && Math.Abs(d.Equity.Value - 2420) < .00001m,
                "apply only in-sample purchase reversals, irrespective of week or disposal");
            // Models 2 and 3 included the outside refund in their forecast.
            foreach (int model in new[] { 2, 3 })
            {
                // Saved values include the last decimal place of discounting.
                var old = new Entry { Day = 35, Kind = Kind.Seal, Rate = seal.Rate, Model = model,
                    Valuation = 3419.9999999999999999999999999m };
                Check(Dcf.AtClose(b, old)?.Cases[1].Forecast[0] == 190, "archived net investment " + model);
            }
        }

        static void Equipment()
        {
            var b = new Book("delivered", 1);
            var machine = new Part("machine", "machine", 1, 1, A.Equipment);
            b.Import(new Part(machine.Key, machine.Type, 2, 1, A.Equipment), 100, false);
            for (int day = 1; day <= 14; day++)
            {
                b.Post(b.Id("sale"), A.Cash, A.Sales, 10, Flow.Operating);
                if (day == 7) b.Use("permit.delivery", machine, A.Expense);
                if (day == 8) b.Use("vending.cost", machine, A.Cost);
                b.Close(day, b.Cash);
            }
            b = Reload(b);
            var r = new Report(b, 1, 14);
            Check(r.Verified && r.EBIT == 40 && r.NonCash == 100 && r.Free == 140 &&
                r.BridgeCheck == 0 && r.WorkingChange == 0 && r.Capex == 0, "equipment paid in kind");
            Check(Dcf.AtClose(b, b.LastClose(14).Seal)?.Equity != null &&
                Dcf.AtClose(b, new Entry { Day = 14, Kind = Kind.Seal, Rate = b.Rate, Model = 3 })?.Reason == "dcfGap",
                "preserve model 3 rejection of the same non-cash transactions");
        }

        static void CustomerRefund()
        {
            var b = new Book("customer", 1);
            b.Opening(A.Cash, 500);
            var p = new Part("goods", "goods");
            b.Import(p, 20, false);
            for (int day = 1; day <= 28; day++)
            {
                if (day % 7 == 1) b.Post(b.Id("fee"), A.Cash, A.Sales, 100, Flow.Operating);
                if (day == 28) b.Sell("sell", 60, p);
                b.Close(day, b.Cash);
            }
            var saved = b.LastClose(28).Seal.Valuation;
            b = Reload(b);
            // No goods are returned. Refund and compensation are both paid today.
            b.Post("refund#1", A.Sales, A.Cash, 60, Flow.Operating);
            b.Post("compensation#1", A.Expense, A.Cash, 40, Flow.Operating);
            b.Close(29, b.Cash);
            b = Reload(b);
            var across = new Report(b, 28, 29);
            var today = new Report(b, 29, 29);
            Check(across.Verified && across.Revenue == 0 && across.Cost == 20 && across.Profit == -60 &&
                across.Operating == -40 && across.BridgeCheck == 0 && across.Capex == 0,
                "month close does not net away the original sale");
            Check(today.Revenue == -60 && today.Operating == -100 && today.Inventory == 0 &&
                today.Ratios().Single(x => x.Key == "grossMargin").Reason == "noRevenue" &&
                saved.HasValue && Dcf.AtClose(b, b.LastClose(28).Seal)?.Equity == saved,
                "customer refund cannot change an earlier forecast or create stock");
        }

        static void Restart()
        {
            var b = new Book("gap", 1);
            b.Opening(A.Cash, 100);
            b.Close(1, 100);
            b.Post("open", A.Cash, A.Sales, 20, Flow.Operating);
            b.ResumeAfterGap(4);
            b.Opening(A.Cash, 500);
            b.Issue("import");
            b.Opening(A.Debt, -50);
            b.Import(new Part("goods", "goods", 2), 70, false);
            b.Sell("sold", 89, new Part("goods", "goods"));
            b.Close(4, 589);
            b = Reload(b);
            var r = new Report(b, 1, 4);
            void Verify(Func<Totals, decimal> read, decimal mean, decimal opening)
            {
                var points = Reconciliation.Daily(b, r, read);
                Check(points.Count == 2 && points.Last().Start == opening &&
                    points.Average(p => p.Mean) == mean && points.Last().Mean == (opening + read(r.End)) / 2,
                    "daily evidence uses the new opening");
            }
            Check(r.Gap && !r.Verified && r.Ratios().All(x => !x.Value.HasValue), "gap keeps ratios unavailable");
            Verify(t => t.Inventory, r.MeanInventory, 70);
            Verify(t => t.Assets, r.MeanAssets, 570);
            Verify(t => t.Equity, r.MeanEquity, 520);
        }

        static void WriteDown()
        {
            var b = new Book("inventory", 1);
            var p = new Part("goods", "goods");
            var split = new Part("split", "goods");
            b.Opening(A.Cash, 300);
            b.Buy("buy", 300, new Part(p.Key, p.Type, 3));
            b.Nrv[p.Key] = 90;
            b.Close(1, 0, true);
            b = Reload(b);
            b.Close(2, 0, false);
            Check(b.LastClose(1).Seal.Estimated && b.LastClose(2).Seal.Estimated &&
                new Report(b, 2, 2).Estimated && !b.Lots[p.Key].Estimated && b.Lots[p.Key].HasEstimatedCost,
                "a retained write-down affects net value only");
            b.Sell("sale", 60, p);
            Check(b.Journal.Last().Estimated && b.Journal.Last().SaleGross == 30, "sale releases estimated allowance");
            b.Move("move", p, split);
            b.Nrv[p.Key] = 70;
            b.Nrv[split.Key] = 100;
            b.Close(3, 60, true);
            b = Reload(b);
            Check(b.Lots[p.Key].Reserve == 30 && b.Lots[p.Key].HasEstimatedCost && !b.Lots[split.Key].HasEstimatedCost,
                "partial and full reversal after a same-account split");
            b.Sell("exact", 120, split);
            Check(!b.Journal.Last().Estimated && b.Journal.Last().SaleGross == 20, "split basis remains exact");
            b.Nrv[p.Key] = 120;
            b.Close(4, 180, true);
            b.Close(5, 180, false);
            Check(new Report(b, 4, 4).Estimated && !new Report(b, 5, 5).Estimated && !b.LastClose(4).Seal.Estimated,
                "full reversal no longer marks later periods");
            b.Nrv[p.Key] = 40;
            b.Close(6, 180, true);
            b.CraftStart("work", "job", Array.Empty<Part>(), new[] { new UseShare(p, 4, 1, 0) }, false);
            b.Finish("finish", "job", new Part("output", "output"));
            Check(b.Lots["output"].Net == 10 && b.Lots["output"].Estimated, "reduced basis follows partial usage");
        }

        static void LeaseAndForecast()
        {
            var b = new Book("partial", 6) { Rate = .4641m };
            b.Opening(A.Cash, 1000);
            b.LeaseOpening(70, 0);
            b.Post("early.sale", A.Cash, A.Sales, 500, Flow.Operating);
            b.Post("early.cost", A.Expense, A.Cash, 550, Flow.Operating);
            while (b.Day <= 56)
            {
                if (b.Day == 8 || b.Day == 15) b.Post(b.Id("sale"), A.Cash, A.Sales, 200, Flow.Operating);
                if (b.Day <= 21)
                {
                    if (b.Day % 7 == 0) b.RentPayment(70);
                    else b.LeaseClose(true, 70, 0);
                }
                if (b.Day == 21)
                {
                    b.Post("mortgage.down/21", A.Shop, A.Cash, 60, Flow.Investing);
                    b.Post("mortgage.loan/21", A.Shop, A.Debt, 420);
                }
                if (b.Day == 22)
                {
                    b.Post("mortgage.principal/14", A.Debt, A.Cash, 30, Flow.Financing);
                    b.Post("mortgage.interest/14", A.Interest, A.Cash, 5, Flow.Operating);
                }
                b.Close(b.Day, b.Cash);
            }
            b = Reload(b);
            Dcf At(int day) => Dcf.AtClose(b, b.LastClose(day).Seal);
            var value = At(21);
            Check(At(20).Reason == "dcfHistory" && value.From == 8 && value.To == 21 &&
                value.Sales == 400 && value.EBIT == 260 && value.Capex == 60 && value.Free == 200 &&
                value.Reserve == 70 && value.Cash == 1080 && value.Debt == 420 &&
                value.Cases[1].Forecast.All(x => x == 100) && Math.Abs(value.Equity.Value - 1590) < .00001m,
                "skip opening stub, reserve a week of rent and invest the cash down payment once");
            var payment = new ChartPeriod(22, 22).Read(b);
            var paid = At(22);
            Check(payment.Verified && payment.BridgeCheck == 0 && payment.Financing == -30 &&
                payment.Operating == -5 && payment.Free == 0 && payment.Profit == -5 &&
                paid.Cash == 1045 && paid.Debt == 390 && paid.Equity == value.Equity - 5 &&
                paid.Cases[1].Forecast.SequenceEqual(value.Cases[1].Forecast),
                "principal reduces cash and debt equally, mid-week interest affects equity alone");
            var idle = new Report(b, 29, 56);
            Check(idle.Verified && idle.Profit == 0 && idle.Cash == 1045 &&
                Navigation.Compare(idle, new Report(b, 1, 28)) == Comparison.Incomplete &&
                Navigation.Compare(new Report(b, 29, 31), new Report(b, 22, 24)) == Comparison.Ready &&
                At(42).Equity.HasValue && At(49).Reason == "dcfUnstable" && !At(49).Equity.HasValue,
                "sealed idle days are observed zeroes, valuation stops when sales leave the four-week sample");

            b = new Book("loss", 6);
            b.Opening(A.Cash, 25);
            b.LeaseOpening(70, 0);
            b.Post("sale", A.Cash, A.Sales, 5, Flow.Operating);
            b.Post("cost", A.Expense, A.Cash, 12, Flow.Operating);
            b.LeaseClose(true, 70, 0);
            b.Close(6, 18);
            var loss = new ChartPeriod(6, 6).Read(Reload(b));
            var ratios = loss.Ratios().ToDictionary(x => x.Key);
            Check(loss.Verified && loss.Profit == -17 && loss.Equity == -42 && loss.MeanAssets == 21.5m &&
                ratios["roe"].Reason == "noEquity" && ratios["cashProfit"].Reason == "noProfit" &&
                ratios["netMargin"].Value == -3.4m && ratios["roa"].Value == -17m / 21.5m &&
                ratios["quick"].Value == .3m && ratios["currentRatio"].Value == .3m &&
                ratios["leverage"].Value == 60m / 18,
                "negative equity and profit mask only invalid denominators, retain accrued rent");
        }

        internal static void Run()
        {
            LeaseAndForecast();
            Refunds();
            CustomerRefund();
            Equipment();
            Restart();
            WriteDown();
        }
    }
}
