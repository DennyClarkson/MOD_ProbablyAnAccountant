using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine;
using static ProbablyAccountant.L;

namespace ProbablyAccountant
{
    internal static class AnalysisPages
    {
        private static readonly A[] Inventory = { A.Raw, A.Wip, A.Goods, A.Energy };
        private static readonly A[] Current = Inventory.Concat(new[] { A.Cash, A.Receivable, A.Prepaid }).ToArray();
        private static readonly A[] Assets = Current.Concat(new[] { A.Equipment, A.Accum, A.Shop }).ToArray();
        private static readonly A[] Equity = Book.Income.Concat(new[] { A.Capital, A.Draw, A.Retained }).ToArray();
        private static readonly A[] Sales = { A.Sales }, Payable = { A.Payable,A.RentDue };
        private static readonly Dictionary<string, (A[] Top, A[] Bottom)> Sources =
            new Dictionary<string, (A[], A[])>
            {
                ["grossMargin"] = (new[] { A.Sales, A.Cost }, Sales),
                ["operatingMargin"] = (new[] { A.Sales, A.Cost, A.Expense, A.Rent, A.Depreciation, A.Loss }, Sales),
                ["netMargin"] = (Book.Income, Sales),
                ["turnover"] = (new[] { A.Cost }, Inventory),
                ["inventoryDays"] = (Inventory, Inventory.Concat(new[] { A.Cost }).ToArray()),
                ["assetTurn"] = (Sales, Assets),
                ["roa"] = (Book.Income, Assets),
                ["roe"] = (Book.Income, Equity),
                ["currentRatio"] = (Current, Payable),
                ["quick"] = (new[] { A.Cash, A.Receivable }, Payable),
                ["leverage"] = (new[] { A.Payable, A.RentDue, A.Debt }, Assets),
                ["cashProfit"] = (new[] { A.Cash }, Book.Income)
            };

        private static string Number(decimal n) => n.ToString("0.####", CultureInfo.InvariantCulture);
        private static string Percent(decimal n) => T("apUnitpct", Number(100m * n));
        private static string Value(Ratio x) => x.Value.HasValue
            ? x.Unit == "pct" ? Percent(x.Value.Value) : T("apUnit" + x.Unit, Number(x.Value.Value))
            : T("apNA", T("apWhy" + x.Reason));

        private static void Text(CustomUIBuilder b, string key, params object[] args) =>
            b.AddLabel(T(key, args)).Last.SetPreferredSize(850, 0);

        public static void Ratios(CustomUIBuilder b, Report r, Report prior, Action<A[]> details)
        {
            if (r == null) { b.AddLabel(T("none")); return; }
            var previous = prior?.Ratios().ToDictionary(x => x.Key);
            Text(b, "apRatioIntro");
            if (r.Days > 0) Text(b, "apCurrent", r.From, r.To, r.Days);
            if (prior != null && prior.Days > 0) Text(b, "apPrior", prior.From, prior.To, prior.Days);
            Text(b, "apMean");
            if (r.Estimated) Text(b, "apEstimate");
            foreach (var x in r.Ratios())
            {
                var accounts = Sources[x.Key];
                RectTransform fold = null;
                var parent = b.CurrentContainer;
                b.BeginRow(8, TextAnchor.MiddleLeft);
                b.AddButton(T("apName" + x.Key), () =>
                {
                    fold.gameObject.SetActive(!fold.gameObject.activeSelf);
                    CustomUIBuilder.RebuildLayout(parent);
                }).Last.SetPreferredSize(308, 42);
                b.AddLabel(Value(x)).Last.SetPreferredSize(255, 0);
                if (previous != null && previous.TryGetValue(x.Key, out var old))
                    b.AddLabel(Value(old)).Last.SetPreferredSize(255, 0);
                b.End();
                b.BeginColumn(4);
                fold = b.CurrentContainer;
                Text(b, "apFormula" + x.Key);
                Text(b, "apAbout" + x.Key);
                if (r.Days > 0)
                {
                    bool days = x.Key == "inventoryDays";
                    string num = days ? T("apUnitdays", Number(x.Num)) : Reader.N(x.Num);
                    string den = days ? r.Turnover.HasValue ? T("apUnittimes", Number(r.Turnover.Value)) : T("none")
                        : Reader.N(x.Den);
                    b.BeginRow(8);
                    b.AddButton(T("apNumerator", num), () => details(accounts.Top)).Last.SetPreferredSize(410, 42);
                    b.AddButton(T("apDenominator", den), () => details(accounts.Bottom)).Last.SetPreferredSize(410, 42);
                    b.End();
                }
                b.End();
                fold.gameObject.SetActive(false);
            }
        }

        public static void Valuation(CustomUIBuilder b, Book book, Report r)
        {
            if (r == null || book == null) { b.AddLabel(T("none")); return; }
            int cutoff = Math.Min(r.To, book.Day - 1);
            var seal = book.Journal.LastOrDefault(e => e.Day == cutoff && e.Kind == Kind.Seal);
            if (seal == null) { b.AddLabel(T(cutoff < book.First ? "dcfHistory" : "dcfGap")); return; }
            Text(b, "apSnapshot", cutoff, seal.Model, Percent(seal.Rate));
            if (seal.Valuation.HasValue) b.AddHeader(T("apValue", Reader.N(seal.Valuation.Value)));
            Text(b, "apDCFIntro");
            // The saved point is authoritative. Never replace it with a new model or today's rate.
            var model = Dcf.AtClose(book, seal);
            if (model == null) { Text(b, "apDifferentModel"); return; }
            if (!model.Equity.HasValue || model.Cases == null || model.Cases.Length != 3)
            {
                Text(b, string.IsNullOrEmpty(model.Reason) ? "dcfUnstable" : model.Reason);
                Text(b, "apSampleRule");
                return;
            }
            var cases = model.Cases;
            var middle = cases[1];
            Text(b, "apSample", model.From, model.To, middle.Forecast.Length, Percent(model.WeeklyRate));
            Text(b, "apRange", Reader.N(cases.Min(c => c.Equity)), Reader.N(cases.Max(c => c.Equity)));
            Text(b, "apBridge", Reader.N(middle.Enterprise), Reader.N(model.ExcessCash), Reader.N(model.Debt),
                Reader.N(seal.Valuation.Value));
            Text(b, "apReserve");
            for (int i = 0; i < cases.Length; i++)
            {
                var c = cases[i];
                b.AddHeader(T("apCase", T("apScenario" + i), Reader.N(c.Equity)));
                Text(b, "apAssumptions", Percent(c.Growth), Percent(c.Margin), Percent(c.Reinvestment));
                Text(b, "apCaseBridge", Reader.N(c.Enterprise), Percent(c.TerminalShare),
                    Reader.N(c.Forecast[0]), Reader.N(c.Forecast[c.Forecast.Length - 1]));
            }
            b.AddHeader(T("apSensitivity"));
            Text(b, "apShock", Percent(seal.Rate * .9m), Reader.N(model.SensitivityDown),
                Percent(seal.Rate * 1.1m), Reader.N(model.SensitivityUp));
            b.AddHeader(T("apMethod"));
            Text(b, "apSampleRule");
            Text(b, "apTrend");
            Text(b, "apFCFF");
            Text(b, "apInvestment");
            Text(b, "apTerminal", Period.Week, Period.Month);
        }

        public static void Notes(CustomUIBuilder b, Report r)
        {
            if (r == null) { b.AddLabel(T("none")); return; }
            b.AddHeader(T("apScope"));
            Text(b, "apBasis", Period.Week, Period.Month);
            Text(b, "apBoundary");
            if (r.Days > 0)
            {
                Text(b, "apAsOf", r.To, T(r.Impairment ? "apEnabled" : "apDisabled"), Percent(r.MonthlyRate));
                if (r.Estimated) Text(b, "apEstimate");
                if (!r.Verified) Text(b, "apIncomplete");
            }
            else Text(b, "apWhynoDays");
            b.AddHeader(T("apMeasurement"));
            Text(b, "apOpening");
            Text(b, "apCosts");
            Text(b, "apImpair");
            Text(b, "apProduction");
            Text(b, "basePolicy");
            Text(b, "leasePolicy");
            Text(b, "apMortgage");
            var store=PlayerStore.Instance;
            if(store.IsPayingRent()) Text(b,"rentStatus",store.rentValue,store.temporaryRent,store.GetRentDayCounter());
            else if(store.isPayingMortgage) Text(b,"mortgageStatus",store.mortgageWeekLeft,store.mortgageWeeklyPayment);
            else Text(b,"ownedStatus");
            b.AddHeader(T("apLimits"));
            Text(b, "apLimitsPower");
            Text(b, "apLimitsOther");
            Text(b, "apReconcile", T("a" + A.Suspense));
            b.AddHeader(T("apSettings"));
            Text(b, "apNext", T(Main.Impair ? "apEnabled" : "apDisabled"), Main.Rate);
        }
    }
}
