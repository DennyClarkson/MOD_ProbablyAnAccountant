using System;
using System.Linq;
using UnityEngine;
using static ProbablyAccountant.AnalysisFormat;
using static ProbablyAccountant.L;

namespace ProbablyAccountant
{
    internal static class AnalysisPages
    {
        private static string Percent(decimal n) => T("apUnitpct", Number(100m * n));
        private static void Text(CustomUIBuilder b, string key, params object[] args)=>Paragraph(b,T(key,args));
        private static void Paragraph(CustomUIBuilder b,string copy)
        {
            var e=b.AddLabel(copy).Last.SetFixedWidth(878);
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

        internal static void Policies(CustomUIBuilder b, Report r, Entry seal)
        {
            if (r == null) { b.AddLabel(T("none")); return; }
            Title(b,T("apScope"));
            Text(b, "apBasis", Period.Week, Period.Month);
            Text(b, "apBoundary");
            Text(b, "apReconcile", T("a" + A.Suspense));
            if (seal != null)
                Text(b, "apAsOf", seal.Day, T(seal.Impairment ? "apEnabled" : "apDisabled"), Percent(seal.Rate));
            if (r.Days > 0)
            {
                if (r.Estimated) Text(b, "apEstimate");
                if (r.StartsLate) Text(b, "startsLate", r.RecordedFrom);
                if (!r.Balanced || r.Provisional) Text(b, "apIncomplete");
            }
            else Text(b, "apWhynoDays");
            Title(b,T("apLimits"));
            Text(b, "apLimitsPower");
            Text(b, "apLimitsOther");
        }

        internal static void Costs(CustomUIBuilder b, int subject)
        {
            switch (subject)
            {
                case 0:
                    Text(b, "apOpening");
                    Text(b, "apCosts");
                    break;
                case 1:
                    Text(b, "apProduction");
                    Text(b, "growthPolicy");
                    Text(b, "basePolicy");
                    break;
                case 2:
                    Text(b, "leasePolicy");
                    Text(b, "apMortgage");
                    break;
                case 3: Text(b, "apStamps"); break;
                case 4: Text(b, "apImpair"); break;
                default: throw new ArgumentOutOfRangeException(nameof(subject));
            }
        }
    }
}
