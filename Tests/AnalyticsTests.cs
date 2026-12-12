using System;
using System.Linq;

namespace ProbablyAccountant
{
    internal static class AnalyticsTests
    {
        static void Check(bool ok, string message)
        {
            if (!ok) throw new Exception("DCF: " + message);
        }

        static Book History(int first = 1, int last = 14, decimal expense = 65, decimal capex = 5,
            decimal sales = 100, int missingSeal = 0, int issue = 0)
        {
            var b = new Book("valuation", first) { Day = last + 1 };
            for (int day = first; day <= last; day++)
            {
                void Post(A debit, A credit, decimal amount, Flow flow, Kind kind = Kind.Post)
                {
                    if (amount == 0) return;
                    b.Journal.Add(new Entry {
                        Id = b.Id("flow"), Day = day, Kind = kind,
                        Lines = { new Line { Debit = debit, Credit = credit, Flow = flow, Amount = amount } }
                    });
                }
                if (day == first)
                {
                    Post(A.Cash, A.Capital, 100, Flow.Financing);
                    Post(A.Cash, A.Debt, 20, Flow.Financing);
                }
                if (day % Period.Week == 1)
                {
                    Post(A.Cash, A.Sales, sales, Flow.Operating, Kind.Sell);
                    Post(A.Expense, A.Cash, expense, Flow.Operating);
                    Post(A.Equipment, A.Cash, capex, Flow.Investing, Kind.Buy);
                    Post(A.Interest, A.Cash, 3, Flow.Operating);
                }
                if (day == issue) b.Journal.Add(new Entry { Id = "issue", Day = day, Kind = Kind.Issue, Missing = true });
                if (day != missingSeal) b.Journal.Add(new Entry { Id = "seal/" + day, Day = day, Kind = Kind.Seal });
            }
            b.RestoreIndex();
            return b;
        }

        public static void Run()
        {
            // 1.1^4 - 1 per accounting month. With flat sales, FCFF 30 per week
            // gives an enterprise value of 300, including the discounted perpetuity.
            const decimal rate = .4641m;
            var book = History(last: 15);
            int count = book.Journal.Count;
            var d = Dcf.Evaluate(book, 14, rate);
            Check(d.Reason == "" && d.Equity.HasValue && d.From == 1 && d.To == 14, "valid history");
            Check(d.Cases.Length == 3 && Math.Abs(d.WeeklyRate - .1m) < .000000001m, "rate conversion");
            var baseline = d.Cases[1];
            Check(baseline.Forecast.Length == 8 && baseline.Forecast.All(x => x == 30) &&
                baseline.Margin == .35m && baseline.Reinvestment == .05m && baseline.Growth == 0, "FCFF bridge");
            var sample = new Report(book, 1, 14);
            Check(sample.Depreciation == 0 && sample.End[A.Accum] == 0 && sample.End[A.Equipment] == 10 &&
                sample.EBIT == 70 && sample.Capex == 10 && sample.Free == 60 && sample.BridgeCheck == 0,
                "capex affects free cash once and never enters EBIT");
            Check(Math.Abs(baseline.Enterprise - 300) < .00001m &&
                Math.Abs(baseline.TerminalShare - .46650738m) < .00001m, "terminal discount");
            Check(d.ExcessCash == 106 && d.Debt == 20 && Math.Abs(d.Equity.Value - 386) < .00001m,
                "cash and debt as of cutoff");
            Check(d.Weeks == 2 && d.Sales == 200 && d.WeeklySales == 100 && d.Free == 60 &&
                d.EBIT == 70 && d.Capex == 10 && d.NetInvestment == 10 && d.WorkingChange == 0 &&
                d.Payments == 136 && d.Reserve == 68 && d.Cash == 174 && !d.SampleEstimated &&
                d.Cases.All(c => c.ForecastPV + c.TerminalPV == c.Enterprise),
                "inputs reconcile to the original model and include gross operating payments");
            Check(d.Cases[0].Equity < d.Equity && d.Cases[2].Equity > d.Equity &&
                d.SensitivityDown > d.Equity && d.SensitivityUp < d.Equity, "scenarios and sensitivity");
            var mid = Dcf.Evaluate(book, 15, rate);
            Check(mid.To == 14 && mid.Equity == d.Equity + 27, "partial week affects the bridge only");
            Check(book.Journal.Count == count && book.Cash == 201, "valuation posted to ledger");

            Check(Dcf.Evaluate(book, 13, rate).Reason == "dcfHistory", "one complete week");
            Check(Dcf.Evaluate(History(first: 2), 14, rate).Reason == "dcfHistory", "partial first week");
            Check(Dcf.Evaluate(History(last: 42), 42, rate).From == 15, "four-week sample");
            Check(Dcf.Evaluate(History(missingSeal: 11), 14, rate).Reason == "dcfGap", "missing day");
            Check(Dcf.Evaluate(History(issue: 3), 14, rate).Reason == "dcfGap", "unverified history");
            Check(Dcf.Evaluate(book, 14, 0).Reason == "dcfRate" &&
                Dcf.Evaluate(book, 14, -.1m).Equity == null, "perpetuity denominator");
            Check(Dcf.Evaluate(History(expense: 120), 14, rate).Reason == "dcfUnstable", "negative FCFF");
            for(int first=1;first<=Period.Month;first++)
            {
                int earliest=Dcf.EarliestClose(first);
                var b=History(first,earliest+1);
                var tooEarly=Dcf.Evaluate(b,earliest-1,rate);
                var ready=Dcf.Evaluate(b,earliest,rate);
                Check(tooEarly.Reason=="dcfHistory" && tooEarly.ActualWeeks(b).Single().From>=first &&
                    ready.Equity.HasValue && ready.To==earliest && ready.ActualWeeks(b).Count()==2 &&
                    ready.ActualWeeks(b).Sum(w=>w.Free)==ready.Free,
                    "first two full weeks after opening on day "+first);
            }
            var weekGap=History(last:19,missingSeal:12);
            var failed=Dcf.Evaluate(weekGap,19,rate);
            Check(failed.BlockFrom==8 && failed.BlockTo==14 && failed.Explanation=="dcfBreak" &&
                failed.ActualWeeks(weekGap).Count(w=>!w.Complete)==1,"locate failed sample week");
            var partial=Dcf.Evaluate(History(last:19,issue:17),19,rate);
            Check(partial.BlockFrom==15 && partial.BlockTo==19 && partial.To==14 && partial.Explanation=="dcfSource",
                "partial week after the sample blocks only the cutoff");
            Check(Dcf.Evaluate(History(sales:0),14,rate).Explanation=="dcfSalesLow" &&
                Dcf.Evaluate(History(expense:95),14,rate).Explanation=="dcfFreeLow" &&
                Dcf.Evaluate(History(expense:120),14,rate).Explanation=="dcfFreeLow",
                "distinguish sales, zero and negative free cash");
            var reward=new Book("reward",1){Rate=rate};
            reward.Opening(A.Cash,100);
            for(int day=1;day<=14;day++)
            {
                reward.Post(reward.Id("sale"),A.Cash,A.Sales,2,Flow.Operating);
                reward.Post(reward.Id("bill"),A.Expense,A.Cash,3,Flow.Operating);
                reward.Post(reward.Id("reward"),A.Cash,A.Other,5,Flow.Operating);
                reward.Close(day,reward.Cash);
            }
            var low=Dcf.AtClose(reward,reward.LastClose(14).Seal);
            Check(low.Explanation=="dcfInvestLow" && !low.Equity.HasValue &&
                low.Free==56 && low.EBIT==-14 && low.NetInvestment==0,
                "one-off rewards cover payments but cannot sustain operations");
            var noInvestment = Dcf.Evaluate(History(capex: 0), 14, rate).Cases[1];
            Check(noInvestment.Reinvestment == 0 && noInvestment.Forecast.All(v => v == 35),
                "no imputed maintenance or depreciation");
            Check(Dcf.Evaluate(History(expense: 94), 14, rate).Cases[0].TerminalShare == 0,
                "loss-making downside perpetuity");

            // Exercise the real close path and retain the model/rate actually used at the time.
            var live = new Book("snapshot", 1) { Rate = rate };
            live.Opening(A.Cash, 100);
            for (int day = 1; day <= 14; day++)
            {
                live.Post(live.Id("sale"), A.Cash, A.Sales, 10, Flow.Operating);
                live.Post(live.Id("cost"), A.Expense, A.Cash, 6, Flow.Operating);
                live.Close(day, 100 + 4 * day);
            }
            var saved = live.Journal.Last();
            Check(saved.Kind == Kind.Seal && saved.Valuation.HasValue && saved.Rate == rate, "valuation at close");
            live.Rate = .15m;
            live.Issue(live.Id("future"));
            Check(Dcf.Evaluate(live, 14, rate).Equity == saved.Valuation &&
                Dcf.Evaluate(live, 14, live.Rate).Equity != saved.Valuation, "future information leaked");
            var checkpoint = Storage.Encode(live, (_, __) => throw new Exception("unexpected sidecar"), _ => null);
            var restored = Storage.Decode(checkpoint, live.Run, _ => null).Journal.Single(e => e.Id == "seal/14");
            Check(restored.Valuation == saved.Valuation && restored.Rate == rate && restored.Model == Dcf.CurrentModel,
                "historical valuation changed");
            Check(Dcf.AtClose(live,restored)?.Equity==saved.Valuation,"chart uses original monthly rate");
            restored.Model++;
            Check(Dcf.AtClose(live,restored)==null,"unavailable forecast model");
            restored.Model--;
            restored.Valuation+=1;
            Check(Dcf.AtClose(live,restored)==null,"unreproducible forecast");
            SmallRatios();
            SampleEvidence(rate);
            EquipmentBridge(rate);
        }

        static void SmallRatios()
        {
            var b = new Book("small", 1);
            b.Opening(A.Cash, 1000);
            var goods = new Part("unit", "unit", 1, 1);
            b.Buy("bundle", 1, goods, new Part("machine", "machine", 1, 99, A.Equipment));
            b.Close(1, 999);
            b.Sell("sold", 2, goods);
            while (b.Day <= 7) b.Close(b.Day, 1001);
            var week = new Report(b, 1, 7);
            Check(AnalysisFormat.Reading(185.18m/556*100) == "33.31" &&
                AnalysisFormat.Reading(-192.82m/556*100) == "-34.68" &&
                AnalysisFormat.Reading(0m)=="0" && AnalysisFormat.Reading(-.001243m)=="-0.0012" &&
                AnalysisFormat.Reading(.00000001m)!="0" && AnalysisFormat.Reading(1270.052857m)=="1,270.05",
                "glanceable ratios retain sign and tiny values");
            var turn = week.Ratios().Single(x => x.Key == "turnover");
            var daily = Reconciliation.Daily(b, week, t => t.Inventory);
            Check(turn.Num == .01m && turn.Den == daily.Average(x => x.Mean) &&
                AnalysisFormat.Number(turn.Den) == "0.001428571" &&
                AnalysisFormat.Number(daily[0].Mean) == "0.005" &&
                AnalysisFormat.Number(turn.Value.Value) == "7" &&
                AnalysisFormat.Number(0) == "0" && AnalysisFormat.Number(-.000000001m) != "0",
                "display fractional averages and turnover without a zero denominator");
        }

        static void SampleEvidence(decimal rate)
        {
            var b = new Book("evidence", 1) { Rate = rate };
            b.Opening(A.Cash, 1000);
            var goods = new Part("opening", "goods");
            b.Import(goods, 13, true);
            b.Sell("sold", 20, goods);
            for (int day = 1; day <= 15; day++)
            {
                b.Post(b.Id("sale"), A.Cash, A.Sales, 20, Flow.Operating);
                if (day == 15) b.LeaseClose(true, 101, 0);
                b.Close(day, b.Cash);
            }
            b = Storage.Decode(Storage.Encode(b, null, null), b.Run, null);
            var closed = Dcf.AtClose(b, b.LastClose(14).Seal);
            var mid = Dcf.AtClose(b, b.LastClose(15).Seal);
            Check(!new Report(b, 8, 14).Estimated && closed.SampleEstimated && !closed.PartialEstimated &&
                mid.SampleEstimated && mid.PartialEstimated && mid.From == 1 && mid.To == 14 &&
                mid.Cash == 1320 && mid.Equity == closed.Equity + 20 &&
                mid.Cases[1].Forecast.SequenceEqual(closed.Cases[1].Forecast),
                "sample estimates survive a clean second week and remain distinct from the partial week");
            Check(closed.FirstSales == 160 && closed.LastSales == 140 && closed.WeeklySales == 150 &&
                closed.RawGrowth == -20m / 150 && closed.Cases[1].Growth == -.03m &&
                closed.Sales == 300 && closed.EBIT == 287 && closed.WorkingChange == -13 &&
                closed.NetInvestment == 0 && closed.Cases[1].Forecast[0] == 139.195m,
                "raw trend, cap and excluded inventory release reproduce the first forecast");
        }

        static void EquipmentBridge(decimal rate)
        {
            var b=new Book("conversion",1){ Rate=rate };
            b.Opening(A.Cash,100);
            var machine=new Part("press","press",1,1,A.Equipment);
            var part=new Part("part","part",1,1,A.Raw);
            b.Import(machine,50,false);
            b.Import(part,10,false);
            for(int day=1;day<=14;day++)
            {
                b.Post(b.Id("sale"),A.Cash,A.Sales,10,Flow.Operating);
                if(day==7) b.Upgrade("improve",part,machine.Key);
                b.Close(day,b.Cash);
            }
            var current=b.LastClose(14).Seal;
            var first=new Report(b,1,7);
            Check(first.BridgeCheck==0 && first.WorkingChange==0 && first.Capex==0 &&
                first.Free==70 && first.End[A.Equipment]==60,"upgrades do not create operating cash");
            Check(current.Model==Dcf.CurrentModel && current.Valuation.HasValue &&
                Dcf.AtClose(b,current)?.Equity==current.Valuation,"new model at close");
            var legacy=new Entry { Kind=Kind.Seal,Model=1,Rate=rate,Day=14 };
            Check(Dcf.AtClose(b,legacy)?.Reason=="dcfGap","legacy unbridged sample was silently revalued");
            b.Use("destroy",machine,A.Loss);
            b.Post("down",A.Shop,A.Cash,20,Flow.Investing);
            b.ReversePost("down");
            b.Close(15,b.Cash);
            var lost=new Report(b,15,15);
            Check(lost.NonCash==60 && lost.Profit==-60 && lost.Free==0 && lost.Capex==0 &&
                lost.BridgeCheck==0 && lost.Verified,"non-cash equipment loss and reversed purchase");
            var oldBook=History();
            var oldSeal=oldBook.LastClose(14).Seal;
            oldSeal.Rate=rate;
            oldSeal.Valuation=Dcf.Evaluate(oldBook,14,rate).Equity;
            Check(oldSeal.Model==1 && oldSeal.Valuation.HasValue &&
                Dcf.AtClose(oldBook,oldSeal)?.Equity==oldSeal.Valuation,"legacy valuation unavailable");
        }
    }
}
