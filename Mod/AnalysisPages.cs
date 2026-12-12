using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using static ProbablyAccountant.AnalysisFormat;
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

        private static string Percent(decimal n) => T("apUnitpct", Number(100m * n));
        private static string Value(Ratio x) => x.Value.HasValue
            ? x.Unit == "pct" ? Percent(x.Value.Value) : T("apUnit" + x.Unit, Number(x.Value.Value))
            : T("apNA", T("apWhy" + x.Reason));

        private static void Text(CustomUIBuilder b, string key, params object[] args)
        {
            var e=b.AddLabel(T(key,args)).Last.SetFixedWidth(878);
            e.text.fontSize=19;
            e.text.enableWordWrapping=true;
            e.text.richText=false;
        }

        private static void Title(CustomUIBuilder b,string title)
        {
            b.AddSpace(8);
            var e=b.AddLabel(title).Last.SetFixedWidth(880);
            e.text.fontStyle=TMPro.FontStyles.Bold;
            e.text.fontSize=22;
            e.text.enableWordWrapping=true;
            e.text.richText=false;
            e.SetTextColor(new Color32(253,210,135,255));
        }

        private static void RatioButton(CustomUIBuilder b, string label, Action click)
        {
            var text = b.AddButton(label, click).Last.SetPreferredSize(432, 44).text;
            text.enableAutoSizing = true;
            text.fontSizeMin = 13;
            text.fontSizeMax = 19;
            text.enableWordWrapping = true;
        }

        public static void Ratios(CustomUIBuilder b, Report r, Report prior, Action<string,bool,A[]> details,int expanded,Action<int> expand)
        {
            if (r == null) { b.AddLabel(T("none")); return; }
            var previous = prior?.Ratios().ToDictionary(x => x.Key);
            Text(b, "apRatioIntro");
            if(r.Provisional || prior?.Provisional==true) Text(b,"apProvisional");
            if (r.Days > 0) Text(b, "apCurrent", r.From, r.To, r.Days);
            if (prior != null && prior.Days > 0) Text(b, "apPrior", prior.From, prior.To, prior.Days);
            Text(b, "apMean");
            if (r.Estimated) Text(b, "apEstimate");
            b.BeginRow(8,TextAnchor.MiddleLeft);
            b.AddLabel(T("metric")).Last.SetFixedWidth(308);
            b.AddLabel(T("current")).Last.SetFixedWidth(288);
            if(previous!=null) b.AddLabel(T("prior")).Last.SetFixedWidth(288);
            b.End();
            int row=-1;
            RectTransform opened=null;
            foreach (var x in r.Ratios())
            {
                int index=++row;
                RectTransform fold = null;
                bool ready=false;
                void Explain(CustomUIBuilder target)
                {
                    var accounts = Sources[x.Key];
                    Text(target, "apFormula" + x.Key);
                    Text(target, "apAbout" + x.Key);
                    if (r.Days > 0)
                    {
                        bool days = x.Key == "inventoryDays";
                        string num = days ? T("apUnitdays", Number(x.Num)) : Number(x.Num);
                        string den = days ? r.Turnover.HasValue ? T("apUnittimes", Number(r.Turnover.Value)) : T("none")
                            : Number(x.Den);
                        target.BeginRow(8);
                        RatioButton(target, T("apNumerator", num), () => details(x.Key,true,accounts.Top));
                        RatioButton(target, T("apDenominator", den), () => details(x.Key,false,accounts.Bottom));
                        target.End();
                    }
                    ready=true;
                }
                b.BeginRow(8, TextAnchor.MiddleLeft);
                b.AddButton(T("apName" + x.Key), () =>
                {
                    if(!fold) return;
                    bool show=!fold.gameObject.activeSelf;
                    if(opened && opened!=fold) opened.gameObject.SetActive(false);
                    if(show && !ready)
                    {
                        Explain(new CustomUIBuilder(CustomUIManager.Instance,b.Handle,fold));
                        Paper.Letter(fold,false);
                    }
                    expand(show?index:-1);
                    opened=show?fold:null;
                    fold.gameObject.SetActive(show);
                }).Last.SetPreferredSize(308, 42);
                b.AddLabel(Value(x)).Last.SetFixedWidth(288);
                if (previous != null && previous.TryGetValue(x.Key, out var old))
                    b.AddLabel(Value(old)).Last.SetFixedWidth(288);
                b.End();
                b.BeginColumn(4);
                fold = b.CurrentContainer;
                if(index==expanded) Explain(b);
                b.End();
                fold.gameObject.SetActive(index==expanded);
                if(index==expanded) opened=fold;
            }
        }

        static void Calculation(CustomUIBuilder b, Dcf model, int version, Action<int,int> review)
        {
            var middle = model.Cases[1];
            Title(b, T("apInputs"));
            Text(b, "apInputSales", model.Weeks, Number(model.Sales), Number(model.WeeklySales),
                Number(model.EBIT), Number(model.Free));
            Text(b, "apInputTrend", Number(model.LastSales), Number(model.FirstSales),
                model.Weeks - 1, Percent(model.RawGrowth), Percent(middle.Growth));
            if (version >= 4)
                Text(b, "apInputCapex", Number(model.Capex), Number(model.OutsideRefunds),
                    Number(model.Capex + model.OutsideRefunds));
            else Text(b, "apLegacyCapex", Number(model.Capex));
            Text(b, "apInputWorking", Number(model.WorkingChange), Number(Math.Max(0, model.WorkingChange)),
                Number(model.NonCash), Number(model.NetInvestment));
            Text(b, "apInputRates", Percent(middle.Margin), Percent(middle.Reinvestment));
            Text(b, "apInputForecast", string.Join(" · ", middle.Forecast.Select(Number)));
            Text(b, "apInputPV", Number(middle.ForecastPV), Number(middle.TerminalPV), Number(middle.Enterprise));
            Text(b, "apInputRounding");
            if (version < Dcf.CurrentModel) Text(b, "historicCheck");
            b.AddButton(T("reviewDcf", model.From, model.To), () => review(model.From, model.To))
                .Last.SetPreferredSize(470, 38);
        }

        // Even where no projection is justified, show which complete weeks
        // actually contributed observations. Never replace a saved valuation.
        internal static void ObservedWeeks(CustomUIBuilder b,Book book,Dcf model)
        {
            if(model.From<1 || model.To<model.From || model.To>=book.Day) return;
            Text(b,"actualWeeks");
            for(int d=model.From;d<=model.To-Period.Week+1;d+=Period.Week)
            {
                var w=new Report(book,d,d+Period.Week-1);
                if(!w.Complete) { Text(b,"sampleGap",w.From,w.To); continue; }
                Text(b,"actualWeek",w.From,w.To,Reader.N(w.Revenue),Reader.N(w.Free),
                    T(w.Provisional?"provisional":w.Estimated?"estimated":"verified"));
            }
        }

        public static void Valuation(CustomUIBuilder b, Book book, Report r, Action<int,int> review)
        {
            if (r == null || book == null) { b.AddLabel(T("none")); return; }
            int cutoff = Math.Min(r.To, book.Day - 1);
            var seal = book.IsClosed(cutoff)?book.LastClose(cutoff).Seal:null;
            if (seal == null) { b.AddLabel(T(cutoff < book.First ? "dcfHistory" : "dcfGap")); return; }
            Text(b, "apSnapshot", cutoff, seal.Model, Percent(seal.Rate));
            if (seal.Valuation.HasValue) Title(b,T("apValue", Reader.N(seal.Valuation.Value)));
            Text(b, "apDCFIntro");
            // The saved point is authoritative. Never replace it with a new model or today's rate.
            var model = Dcf.AtClose(book, seal);
            if (model == null) { Text(b, "apDifferentModel"); return; }
            if (!model.Equity.HasValue || model.Cases == null || model.Cases.Length != 3)
            {
                Text(b, string.IsNullOrEmpty(model.Reason) ? "dcfUnstable" : model.Reason);
                ObservedWeeks(b,book,model);
                if (model.Reason == "dcfGap" && model.From > 0)
                {
                    if (seal.Model < Dcf.CurrentModel) Text(b, "historicCheck");
                    b.AddButton(T("reviewDcf",model.From,cutoff),()=>review(model.From,cutoff))
                        .Last.SetPreferredSize(470,38);
                }
                Text(b, "apSampleRule");
                return;
            }
            var cases = model.Cases;
            var middle = cases[1];
            Text(b, "apSample", model.From, model.To, middle.Forecast.Length, Percent(model.WeeklyRate));
            if (model.SampleEstimated) Text(b, "apSampleEstimate");
            if (cutoff > model.To) Text(b, "apCutoffDays", model.To + 1, cutoff);
            if (model.PartialEstimated) Text(b, "apCutoffEstimate");
            Text(b, "apRange", Reader.N(cases.Min(c => c.Equity)), Reader.N(cases.Max(c => c.Equity)));
            if(model.NonOperating>0)
            {
                Text(b,"apBridgeLoan", Reader.N(middle.Enterprise), Reader.N(model.ExcessCash),
                    Reader.N(model.NonOperating), Reader.N(model.Debt),Reader.N(seal.Valuation.Value));
                Text(b,"apLoan");
            }
            else Text(b, "apBridge", Reader.N(middle.Enterprise), Reader.N(model.ExcessCash), Reader.N(model.Debt),
                Reader.N(seal.Valuation.Value));
            Text(b, "apInputCash", Number(model.Payments), Number(model.Reserve),
                Number(model.Cash), Number(model.ExcessCash));
            for (int i = 0; i < cases.Length; i++)
            {
                var c = cases[i];
                Title(b,T("apCase", T("apScenario" + i), Reader.N(c.Equity)));
                Text(b, "apAssumptions", Percent(c.Growth), Percent(c.Margin), Percent(c.Reinvestment));
                Text(b, "apCaseBridge", Reader.N(c.Enterprise), Percent(c.TerminalShare),
                    Reader.N(c.Forecast[0]), Reader.N(c.Forecast[c.Forecast.Length - 1]));
            }
            Title(b,T("apSensitivity"));
            Text(b, "apShock", Percent(seal.Rate * .9m), Reader.N(model.SensitivityDown),
                Percent(seal.Rate * 1.1m), Reader.N(model.SensitivityUp));
            Calculation(b, model, seal.Model, review);
            Title(b,T("apMethod"));
            Text(b, "apSampleRule");
            Text(b, "apTrend");
            Text(b, "apFCFF");
            Text(b, "apInvestment");
            if(seal.Model>=2) Text(b,"reclassModel");
            if(seal.Model>=3) Text(b,"rewardModel");
            if(seal.Model>=4) Text(b,"investmentModel");
            Text(b, "apTerminal", Period.Week, Period.Month);
        }

        public static void Notes(CustomUIBuilder b, Report r)
        {
            if (r == null) { b.AddLabel(T("none")); return; }
            Title(b,T("apScope"));
            Text(b, "apBasis", Period.Week, Period.Month);
            Text(b, "apBoundary");
            if (r.Days > 0)
            {
                Text(b, "apAsOf", r.To, T(r.Impairment ? "apEnabled" : "apDisabled"), Percent(r.MonthlyRate));
                if (r.Estimated) Text(b, "apEstimate");
                if (!r.Verified) Text(b, "apIncomplete");
            }
            else Text(b, "apWhynoDays");
            Title(b,T("apMeasurement"));
            Text(b, "apOpening");
            Text(b, "apCosts");
            Text(b, "apImpair");
            Text(b, "apStamps");
            Text(b, "apProduction");
            Text(b, "growthPolicy");
            Text(b, "basePolicy");
            Text(b, "leasePolicy");
            Text(b, "apMortgage");
            var store=PlayerStore.Instance;
            if(store.IsPayingRent()) Text(b,"rentStatus",store.rentValue,store.temporaryRent,store.GetRentDayCounter());
            else if(store.isPayingMortgage) Text(b,"mortgageStatus",store.mortgageWeekLeft,store.mortgageWeeklyPayment);
            else Text(b,"ownedStatus");
            Title(b,T("apLimits"));
            Text(b, "apLimitsPower");
            Text(b, "apLimitsOther");
            Text(b, "apReconcile", T("a" + A.Suspense));
            Title(b,T("apSettings"));
            Text(b, "apNext", T(Main.Impair ? "apEnabled" : "apDisabled"), Main.Rate);
        }
    }
}
