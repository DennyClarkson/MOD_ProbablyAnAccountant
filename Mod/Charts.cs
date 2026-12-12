using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using static ProbablyAccountant.L;

namespace ProbablyAccountant
{
    internal static class Charts
    {
        private sealed class Metric
        {
            internal readonly string Key;
            internal readonly Func<Report, Entry, decimal?> Value;
            internal Metric(string key, Func<Report, Entry, decimal?> value) { Key = key; Value = value; }
        }

        private static readonly (string Key, Metric[] Items)[] Views =
        {
            ("chartEarnings", new[] {
                new Metric("chartSales", (r, e) => r.Revenue),
                new Metric("chartGross", (r, e) => r.Gross),
                new Metric("chartNet", (r, e) => r.Profit) }),
            ("chartBalance", new[] { new Metric("chartBalance", (r, e) => r.Cash) }),
            ("chartFlows", new[] {
                new Metric("chartOperations", (r, e) => r.Operating),
                new Metric("chartFree", (r, e) => r.Free) }),
            ("chartStock", new[] { new Metric("chartStock", (r, e) => r.Inventory) }),
            ("chartTurns", new[] { new Metric("chartTurn", (r, e) => r.Turnover) }),
            ("chartPosition", new[] {
                new Metric("chartAssets", (r, e) => r.Assets),
                new Metric("chartDebts", (r, e) => r.Liabilities),
                new Metric("chartEquity", (r, e) => r.Equity) }),
            ("chartInputs", new[] {
                new Metric("chartProduction", (r, e) => r.Production),
                new Metric("chartPower", (r, e) => r.Power) }),
            ("chartMargins", new[] {
                new Metric("chartGrossPct", (r, e) => r.Verified && r.Revenue > 0 ? 100 * r.Gross / r.Revenue : null),
                new Metric("chartNetPct", (r, e) => r.Verified && r.Revenue > 0 ? 100 * r.Profit / r.Revenue : null) }),
            ("chartHistory", new[] { new Metric("chartValue", (r, e) => e.Valuation) }),
            ("chartForecast", Array.Empty<Metric>())
        };

        internal static void Show(CustomUIBuilder b, Book book, int from, int to, int shift, Action<int> openDay)
        {
            int cutoff = Math.Min(to, book.Day - 1);
            if (cutoff < from || cutoff < book.First) { b.AddLabel(T("none")); return; }
            int view = 0;
            bool weekly = false, compare = false;
            Action redraw = null;
            b.BeginRow(10);
            b.AddDropdown(Views.Select(v => T(v.Key)).ToArray(), view, i => { view = i; redraw?.Invoke(); });
            b.Last.SetPreferredSize(330, 40);
            b.AddToggle(T("chartWeekly"), weekly, value => { weekly = value; redraw?.Invoke(); });
            var weeklyButton = b.Last.SetPreferredSize(175, 40);
            b.AddToggle(T("chartCompare"), compare, value => { compare = value; redraw?.Invoke(); });
            var compareButton = b.Last.SetPreferredSize(305, 40);
            b.End();
            b.BeginColumn(6);
            var host = b.CurrentContainer;
            // GetWindow() hides the active window in this build.
            var window = b.Handle;
            b.End();
            redraw = () =>
            {
                if (!host) return;
                CustomUIBuilder.ClearContainer(host);
                var content = new CustomUIBuilder(CustomUIManager.Instance, window, host);
                bool forecast = Views[view].Key == "chartForecast";
                weeklyButton.SetInteractable(!forecast);
                compareButton.SetInteractable(!forecast);
                if (forecast) Projection(content, book, cutoff);
                else History(content, book, from, cutoff, shift, view, weekly, compare, openDay);
                Paper.Letter(host,false);
                CustomUIBuilder.RebuildLayout(host);
            };
            redraw();
        }

        private static string Percent(decimal rate) => (100 * rate).ToString("0.####", CultureInfo.InvariantCulture);
        private static string Span(int start, int end) => start == end ? T("chartDay", end) : T("chartSpan", start, end);
        private static void Caption(CustomUIBuilder b, string text) => b.AddLabel(text).Last.SetPreferredSize(850, 0);

        private static void History(CustomUIBuilder b, Book book, int from, int cutoff, int shift, int view,
            bool weekly, bool compare, Action<int> openDay)
        {
            var endpoints = new List<int>();
            for (int start = from; start <= cutoff;)
            {
                int end = weekly ? Math.Min(cutoff, Period.Start(start, Period.Week) + Period.Week - 1) : start;
                endpoints.Add(end);
                start = end + 1;
            }
            // The first days of a month can be both WTD and MTD. Use the same
            // period offset as the statements, including for an individual Monday.
            var metrics = Views[view].Items;
            var names = metrics.Select(m => T(m.Key)).ToList();
            if (compare)
            {
                names.AddRange(metrics.Select(m => T("chartPrior", T(m.Key))));
                Caption(b, cutoff - shift > 0 ? T("chartPair", from, cutoff, Math.Max(1, from - shift), cutoff - shift)
                    : T("chartNoPrior"));
            }
            int n = endpoints.Count;
            var dates = new string[n];
            var markers = new string[n];
            var values = names.Select(_ => new decimal?[n]).ToArray();
            for (int i = 0; i < n; i++)
            {
                int end = endpoints[i], start = i == 0 ? from : endpoints[i - 1] + 1;
                dates[i] = Span(start, end);
                var flags = new List<string>();
                for (int prior = 0; prior <= (compare ? 1 : 0); prior++)
                {
                    // Shift both endpoints by the same length, even for a short final week.
                    int lo = start - prior * shift, hi = end - prior * shift;
                    if (lo < book.First) continue;
                    var report = new Report(book, lo, hi);
                    var entries = book.Journal.Where(e => lo <= e.Day && e.Day <= hi).ToList();
                    var seal = entries.LastOrDefault(e => e.Kind == Kind.Seal && e.Day == hi);
                    bool valid = report.Complete && seal != null;
                    if (valid)
                        for (int s = 0; s < metrics.Length; s++)
                            values[prior * metrics.Length + s][i] = metrics[s].Value(report, seal);
                    var events = new List<string>();
                    if (!valid || entries.Any(e => e.Kind == Kind.Gap)) events.Add(T("chartMissing"));
                    if (valid && !report.Verified) events.Add(T("chartCheck"));
                    if (entries.Any(e => e.Kind == Kind.Policy)) events.Add(T("chartPolicy"));
                    if (entries.Any(e => e.Kind == Kind.RentPayment)) events.Add(T("kRentPayment"));
                    if (entries.Any(e => e.Kind == Kind.Grace)) events.Add(T("kGrace"));
                    if (report.Estimated) events.Add(T("chartEstimate"));
                    if (entries.Any(e => e.Lines.Any(l => l.Debit == A.Loss))) events.Add(T("chartLoss"));
                    if (entries.Any(e => e.Kind == Kind.Buy && e.Lines.Any(l => l.Debit == A.Equipment)))
                        events.Add(T("chartEquipment"));
                    var previous = book.Journal.LastOrDefault(e => e.Kind == Kind.Seal && e.Day < lo);
                    bool changed = false;
                    foreach (var current in entries.Where(e => e.Kind == Kind.Seal))
                    {
                        if (previous != null && (previous.Rate != current.Rate || previous.Model != current.Model))
                            changed = true;
                        previous = current;
                    }
                    if (changed) events.Add(T("chartRate"));
                    if (valid && Views[view].Key == "chartHistory" && (changed || i == 0))
                        events.Add(T("chartModel", seal.Model, Percent(seal.Rate)));
                    if (events.Count != 0)
                    {
                        string detail = string.Join(" · ", events);
                        flags.Add(prior == 0 ? detail : T("chartPrior", detail));
                    }
                }
                markers[i] = string.Join("\n", flags);
            }
            Plot.Draw(b, dates, names.ToArray(), values, null, markers, i => openDay(endpoints[i]));
            Caption(b, T("chartHint"));
        }

        private static void Projection(CustomUIBuilder b, Book book, int cutoff)
        {
            var seal = book.Journal.LastOrDefault(e => e.Kind == Kind.Seal && e.Day == cutoff);
            if (seal == null) { b.AddLabel(T("none")); return; }
            var model = Dcf.AtClose(book, seal);
            if (model == null) { b.AddLabel(T("apDifferentModel")); return; }
            if (model.Cases == null || model.Cases.Length != 3)
            {
                b.AddLabel(T(string.IsNullOrEmpty(model.Reason) ? "none" : model.Reason));
                return;
            }
            var values = model.Cases.Select(c => c.Forecast.Select(v => (decimal?)v).ToArray()).ToArray();
            var dates = Enumerable.Range(1, values[0].Length).Select(i => T("chartFuture", i)).ToArray();
            var names = new[] { T("chartDown"), T("chartBase"), T("chartUp") };
            var markers = new string[dates.Length];
            markers[0] = T("chartStart");
            Caption(b, T("chartProjection", cutoff, Percent(seal.Rate)));
            CustomUIElement detail = null;
            Plot.Draw(b, dates, names, values, new[] { true, true, true }, markers, i =>
            {
                var cells = names.Select((name, s) => name + " " + values[s][i].Value.ToString("0.##", CultureInfo.InvariantCulture));
                detail.SetText(dates[i] + "   " + string.Join("   ", cells));
            });
            Caption(b, T("chartForecastHint"));
            detail = b.Last;
        }
    }
}
