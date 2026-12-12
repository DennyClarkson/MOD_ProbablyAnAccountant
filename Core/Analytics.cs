using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace ProbablyAccountant
{
    // Daily averages and turnover can be much smaller than one cent.
    // Keep significant digits for small values on both sides of the drilldown.
    internal static class AnalysisFormat
    {
        // Only for the glanceable column. Keep small non-zero readings
        // signed and legible, even when they would round to zero cents.
        internal static string Reading(decimal value) => value.ToString(
            value!=0 && Math.Abs(value)<.01m ? "G2" : "#,##0.##", CultureInfo.InvariantCulture);

        internal static string Number(decimal value) => value.ToString(
            value != 0 && Math.Abs(value) < .01m ? "G7" : "#,##0.######", CultureInfo.InvariantCulture);
    }

    internal sealed class Case
    {
        public decimal[] Forecast = new decimal[8];
        public decimal Growth, Margin, Reinvestment, Enterprise, Equity, TerminalShare;
        internal decimal ForecastPV, TerminalPV;
    }

    // Rates are fractions. From and To describe the historical sample,
    // while cash and debt are measured at the supplied, possibly mid-week cutoff.
    internal sealed class Dcf
    {
        internal const int CurrentModel = 4;
        public string Reason = "";
        public decimal? Equity;

        // Keep the original public reason for compatibility. Describe the
        // failed condition separately, without producing an invented price.
        internal string Explanation=>blockReason??(Reason!="dcfUnstable"?Reason:
            Weeks==0?"dcfLimit":Sales<=0?"dcfSalesLow":Free<=0?"dcfFreeLow":"dcfInvestLow");
        string blockReason;
        internal static string Status(int first,int cutoff,Entry seal,Dcf d)=>
            seal==null?cutoff<first?"dcfHistory":"dcfMissingClose":
            d==null?"apDifferentModel":d.Equity.HasValue?null:d.Explanation;
        internal int BlockFrom,BlockTo;
        int version;
        List<Report> sample;
        static int FirstWholeWeek(int first)=>
            Period.Start(first-1+Period.Week,Period.Week);
        internal static int EarliestClose(int first)=>FirstWholeWeek(first)+2*Period.Week-1;

        // Reuse the exact reports evaluated for this one replay. For short
        // histories and rejected samples, disclose other observed weeks with
        // the saved model as well. These reports never live on a book or seal.
        internal IEnumerable<Report> ActualWeeks(Book book)
        {
            if(From<1 || To>=book.Day) yield break;
            int i=0;
            for(int day=From;day<=To-Period.Week+1;day+=Period.Week,i++)
            {
                if(sample!=null && i<sample.Count) yield return sample[i];
                else yield return new Report(book,day,day+Period.Week-1,version);
            }
        }

        void Reject(Report bad)
        {
            Reason="dcfGap";
            blockReason=!bad.Complete?"dcfBreak":bad.Missing?"dcfSource":
                !bad.Balanced?"dcfBalance":"dcfBridge";
            BlockFrom=bad.From;
            BlockTo=bad.To;
        }
        public int From, To;
        public decimal WeeklyRate, ExcessCash, NonOperating, Debt, SensitivityUp, SensitivityDown;
        public Case[] Cases = Array.Empty<Case>();

        // Reconstructed with the original model from the verified reports.
        // No extra data is stored on a seal or carried into another day.
        internal bool SampleEstimated, PartialEstimated;
        internal int Weeks;
        internal decimal Sales, WeeklySales, FirstSales, LastSales, RawGrowth, EBIT, Free;
        internal decimal Capex, OutsideRefunds, WorkingChange, NonCash, NetInvestment;
        internal decimal Payments, Reserve, Cash;

        public static Dcf Evaluate(Book book, int cutoff, decimal monthlyRate) =>
            Evaluate(book, cutoff, monthlyRate, CurrentModel);

        static Dcf Evaluate(Book book, int cutoff, decimal monthlyRate, int model)
        {
            var d = new Dcf { version=model };
            try { d.Calculate(book, cutoff, monthlyRate, model); }
            catch (OverflowException) { return new Dcf { Reason = "dcfUnstable" }; }
            return d;
        }

        // Both the forecast chart and the valuation page must match the
        // original close. Never substitute today's rate or a different model.
        public static Dcf AtClose(Book book, Entry seal)
        {
            if (seal == null || seal.Kind != Kind.Seal || seal.Model < 1 || seal.Model > CurrentModel) return null;
            var replay = Evaluate(book, seal.Day, seal.Rate, seal.Model);
            return replay.Equity == seal.Valuation ? replay : null;
        }

        static decimal Weekly(decimal monthlyRate) =>
            (decimal)(Math.Pow(1 + (double)monthlyRate, (double)Period.Week / Period.Month) - 1);

        // Actual cash flow includes every refund. In the forecast a refund
        // can cancel only its own purchase, anywhere in the complete sample.
        static decimal OutsidePurchaseRefunds(Book book, int from, int to)
        {
            var purchases = new HashSet<(string Source, A Account, decimal Amount)>();
            decimal refunds = 0;
            foreach (var e in book.Entries(from, to))
            {
                if (e.Kind != Kind.Post && e.Kind != Kind.Reversal) continue;
                foreach (var l in e.Lines)
                {
                    if (l.Flow != Flow.Investing) continue;
                    if (e.Kind == Kind.Post && l.Credit == A.Cash && (l.Debit == A.Shop || l.Debit == A.Equipment))
                        purchases.Add((e.Id, l.Debit, l.Amount));
                    if (e.Kind == Kind.Reversal && l.Debit == A.Cash && (l.Credit == A.Shop || l.Credit == A.Equipment)
                        && !purchases.Remove((e.Item, l.Credit, l.Amount)))
                        refunds += l.Amount;
                }
            }
            return refunds;
        }

        void Calculate(Book book, int cutoff, decimal monthlyRate, int model)
        {
            if (cutoff < book.First) { Reason = "dcfHistory"; return; }
            if (cutoff > book.Day) { Reason = "dcfGap"; return; }
            To = cutoff - cutoff % Period.Week;
            int first = FirstWholeWeek(book.First);
            From = Math.Max(first, To - 4 * Period.Week + 1);
            int n = (To - From + 1) / Period.Week;
            if (n < 2) { Reason = "dcfHistory"; return; }
            if (monthlyRate <= 0 || Weekly(monthlyRate * .9m) <= 0) { Reason = "dcfRate"; return; }
            WeeklyRate = Weekly(monthlyRate);

            var weeks = sample = new List<Report>(n);
            for (int i = 0; i < n; i++)
            {
                int start = From + i * Period.Week;
                var w = new Report(book, start, start + Period.Week - 1, model);
                weeks.Add(w);
                if (!w.Verified || w.BridgeCheck != 0) { Reject(w); return; }
            }
            var current = cutoff == To ? weeks[n - 1] : new Report(book, To + 1, cutoff, model);
            if (!current.Verified || model >= 3 && current.BridgeCheck != 0)
            { Reject(current); return; }

            Weeks = n;
            SampleEstimated = weeks.Any(w => w.Estimated);
            PartialEstimated = cutoff > To && current.Estimated;
            Sales = weeks.Sum(w => w.Revenue);
            Free = weeks.Sum(w => w.Free);
            if (Sales <= 0 || Free <= 0) { Reason = "dcfUnstable"; return; }
            // A short history cannot establish an enduring trend. Limit the weekly
            // revenue change to +/-3% before applying the one-point scenario spread.
            WeeklySales = Sales / n;
            FirstSales = weeks[0].Revenue;
            LastSales = weeks[n - 1].Revenue;
            RawGrowth = (LastSales - FirstSales) / WeeklySales / (n - 1);
            decimal trend = Math.Max(-.03m, Math.Min(.03m, RawGrowth));
            // Realised rewards change cash, but are not recurring sales or
            // a reason to raise the forecast operating margin.
            EBIT = weeks.Sum(w => w.EBIT);
            decimal margin = EBIT / Sales;
            // Only paid capex. Never manufacture a replacement schedule or
            // extrapolate temporary liquidations into perpetual inflows.
            Capex = weeks.Sum(w => w.Capex);
            if (model >= 4) OutsideRefunds = OutsidePurchaseRefunds(book, From, To);
            WorkingChange = weeks.Sum(w => w.WorkingChange);
            NonCash = weeks.Sum(w => w.NonCash);
            NetInvestment = Capex + OutsideRefunds + Math.Max(0, WorkingChange) - NonCash;
            decimal investment = NetInvestment / Sales;
            if (margin <= investment) { Reason = "dcfUnstable"; return; }

            // Only cash beyond one sample week's gross operating payments is excess.
            Payments = book.Entries(From, To)
                .SelectMany(e => e.Lines)
                .Where(line => line.Credit == A.Cash && line.Flow == Flow.Operating)
                .Sum(line => line.Amount);
            Reserve = Payments / n;
            Cash = current.Cash;
            ExcessCash = Math.Max(0, Cash - Reserve);
            // Principal is carried at face value. Do not capitalise future
            // returns, vending receivables, or ambiguous legacy opening amounts.
            if (model >= 3 && current.End[A.Receivable] > 0)
                NonOperating = Math.Min(current.End[A.Receivable], book.GeorgioPrincipal(cutoff));
            Debt = current.Debt;
            decimal OwnerValue(decimal enterprise) => enterprise + ExcessCash + NonOperating - Debt;
            Cases = new Case[3];
            for (int k = -1; k <= 1; k++)
            {
                // Stress EBIT margin by two percentage points. With no modeled
                // income tax, FCFF = revenue * (EBIT margin - net investment / sales).
                var c = new Case { Growth = trend + k * .01m, Margin = margin + k * .02m,
                    Reinvestment = investment };
                decimal revenue = WeeklySales;
                for (int i = 0; i < c.Forecast.Length; i++)
                {
                    revenue *= 1 + c.Growth;
                    c.Forecast[i] = revenue * (c.Margin - c.Reinvestment);
                }
                c.Enterprise = PresentValue(c.Forecast, WeeklyRate, out c.ForecastPV, out c.TerminalPV);
                c.TerminalShare = c.Enterprise > 0 ? c.TerminalPV / c.Enterprise : 0;
                c.Equity = OwnerValue(c.Enterprise);
                Cases[k + 1] = c;
            }
            Equity = Cases[1].Equity;
            // A relative 10% shock to the monthly rate, with the same baseline cash flows.
            SensitivityUp = OwnerValue(PresentValue(Cases[1].Forecast, Weekly(monthlyRate * 1.1m), out _, out _));
            SensitivityDown = OwnerValue(PresentValue(Cases[1].Forecast, Weekly(monthlyRate * .9m), out _, out _));
        }

        static decimal PresentValue(decimal[] forecast, decimal rate, out decimal explicitValue, out decimal terminal)
        {
            explicitValue = 0;
            decimal factor = 1;
            foreach (decimal flow in forecast)
            {
                factor /= 1 + rate;
                explicitValue += flow * factor;
            }
            // Zero perpetual growth. A loss-making downside has only a finite horizon.
            terminal = Math.Max(0, forecast[forecast.Length - 1]) / rate * factor;
            return explicitValue + terminal;
        }
    }
}
