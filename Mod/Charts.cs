using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using static ProbablyAccountant.L;

namespace ProbablyAccountant
{
    // Value type so Back and a bookmark retain independent chart readings.
    internal struct ChartPick
    {
        internal int Day, Future, Solo;
    }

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
                new Metric("chartGrossPct", (r, e) => r.MarginsAvailable ? 100 * r.Gross / r.Revenue : null),
                new Metric("chartNetPct", (r, e) => r.MarginsAvailable ? 100 * r.Profit / r.Revenue : null) }),
            ("chartHistory", new[] { new Metric("chartValue", (r, e) => e.Valuation) }),
            ("chartForecast", Array.Empty<Metric>())
        };

        internal static readonly int ValueHistory=Array.FindIndex(Views,v=>v.Key=="chartHistory");
        internal static readonly int ProjectionChart=Array.FindIndex(Views,v=>v.Key=="chartForecast");
        internal static readonly int FreeHistory=Array.FindIndex(Views,v=>v.Key=="chartFlows");

        internal static void Show(CustomUIBuilder b, Book book, int from, int to, int shift, Action<int> openDay,
            int view, bool weekly, bool compare, Action<int, bool, bool> changed, ChartPick pick, Action<ChartPick> keep, Action openQuote)
        {
            int cutoff = Math.Min(to, book.Day - 1);
            if (cutoff < from || cutoff < book.First) { Caption(b, T("noClose")); return; }
            from = Math.Max(from, book.First);
            var windowReports=new ChartWindow();
            int focus=pick.Day;
            if (focus < from || focus > cutoff) focus = cutoff;
            void Remember(int day) {focus=pick.Day=day;keep(pick);}
            void Isolate(int oneBased) {pick.Solo=oneBased;keep(pick);}
            void Future(int week) {pick.Future=week;keep(pick);}
            Action redraw = null;
            void Focus(int day)
            {
                Remember(day);
                redraw?.Invoke();
            }
            // The native toggle caption has almost the same ink as our paper.
            // Give both choices a labelled target and keep the date in view.
            b.BeginRow(6, UnityEngine.TextAnchor.MiddleLeft);
            b.AddDropdown(Views.Select(v => T(v.Key)).ToArray(), view, i => {
                if (view == i) return;
                Isolate(0); view = i; redraw?.Invoke();
            });
            b.Last.SetPreferredSize(320, 40).SetFixedWidth(320);
            CustomUIElement Option(string key,int width,bool time,bool value)
            {
                b.AddButton(T(key), () => {
                    if ((time ? weekly : compare) == value) return;
                    if (time) weekly = value; else compare = value;
                    redraw?.Invoke();
                });
                var e=b.Last.SetPreferredSize(width,40).SetFixedWidth(width);
                e.text.richText=false;
                e.text.enableAutoSizing=true;
                e.text.fontSizeMin=14; e.text.fontSizeMax=18;
                e.text.enableWordWrapping=false;
                return e;
            }
            var dailyButton=Option("chartDaily",110,true,false);
            var weeklyButton=Option("chartWeekly",121,true,true);
            var singleButton=Option("chartSingle",145,false,false);
            var compareButton=Option("chartCompare",186,false,true);
            Caption(b,T("chartForecastUnit"),580);
            var forecastNote=b.Last;
            b.End();
            b.BeginColumn(6);
            var host = b.CurrentContainer;
            // GetWindow() hides the active window in this build.
            var window = b.Handle;
            b.End();
            bool initial = true;
            redraw = () =>
            {
                if (!host) return;
                changed(view, weekly, compare);
                CustomUIBuilder.ClearContainer(host);
                var content = new CustomUIBuilder(CustomUIManager.Instance, window, host);
                bool forecast = Views[view].Key == "chartForecast";
                void Select(CustomUIElement option,bool selected)
                {
                    option.SetVisible(!forecast);
                    Paper.Tab(option,selected,false);
                    if(!initial && !forecast) Paper.ButtonInk(option.button,false);
                }
                Select(dailyButton,!weekly);
                Select(weeklyButton,weekly);
                Select(singleButton,!compare);
                Select(compareButton,compare);
                forecastNote.SetVisible(forecast);
                if (forecast) Projection(content, book, cutoff, openQuote, pick, Isolate, Future);
                else History(content, book, windowReports, new ChartPage(from, cutoff, weekly, focus), shift, view, compare, Focus, openDay, Remember, pick.Solo, Isolate);
                // Reader applies the paper style to the entire page on first render.
                if (!initial) Paper.Letter(host, false);
            };
            redraw();
            initial = false;
        }

        private static string Percent(decimal rate) => (100 * rate).ToString("0.####", CultureInfo.InvariantCulture);
        private static string Span(int start, int end) => start == end ? T("chartDay", end) : T("chartSpan", start, end);
        internal static void Caption(CustomUIBuilder b, string text, int width = Plot.Width)
        {
            var label = b.AddLabel(text).Last.SetFixedWidth(width).text;
            label.richText = false;
            label.enableWordWrapping = true;
            label.fontSize = 18;
        }

        private static void History(CustomUIBuilder b, Book book, ChartWindow window,ChartPage page, int shift, int view,
            bool compare, Action<int> focus, Action<int> openDay, Action<int> remember, int solo, Action<int> isolate)
        {
            // The offset belongs to the whole statement, even on a short page or a single Monday.
            window.Prepare(book,page,shift);
            var metrics = Views[view].Items;
            var names = metrics.Select(m => T(m.Key)).ToArray();
            bool previous = compare && book.LastClose(page.Last - shift)?.Seal.Day >= page.First - shift;
            string range = previous ? T("chartPair", Span(page.First,page.Last), Span(Math.Max(book.First,page.First-shift),page.Last-shift))
                : Span(page.First, page.Last) + (compare ? "   ·   " + T("chartNoPrior") : "");
            if (page.Total > 1)
            {
                b.BeginRow(6, UnityEngine.TextAnchor.MiddleLeft);
                void Turn(string label, bool enabled, int day)
                {
                    var e = b.AddButton(label, () => focus(day)).Last;
                    e.SetPreferredSize(52, 34).SetFixedWidth(52).SetInteractable(enabled);
                }
                Turn("‹", page.Number > 1, page.First - 1);
                Turn("›", page.Number < page.Total, page.Last + 1);
                Caption(b, T("pages", page.Number, page.Total) + "     " + range, Plot.Width - 116);
                b.End();
            }
            else if (compare && (!previous || page.Columns.Length > 1)) Caption(b, range);
            if (page.FirstShortDays != 0 || page.LastShortDays != 0)
            {
                var coverage = page.FirstShortDays == 0 ? T("chartLastShort", page.LastShortDays)
                    : page.LastShortDays == 0 ? T("chartFirstShort", page.FirstShortDays)
                    : T("chartBothShort", page.FirstShortDays, page.LastShortDays);
                Caption(b, T("chartShort", coverage));
            }

            var rows = new PlotRow[previous ? 2 : 1];
            bool legacyPower = false;
            for (int p = 0; p < rows.Length; p++)
            {
                var row = rows[p] = new PlotRow(metrics.Length, page.Columns.Length);
                for (int i = 0; i < page.Columns.Length; i++)
                {
                    var period = page.Columns[i].Earlier(p * shift);
                    if (period.To < book.First)
                    {
                        row.Dates[i] = "—";
                        row.Notes[i] = T("startsLate", book.First);
                        continue;
                    }
                    int start = Math.Max(book.First, period.From);
                    row.Dates[i] = Span(start, period.To);
                    if (start != period.From || i == 0 && page.FirstShortDays != 0 ||
                        i == page.Columns.Length - 1 && page.LastShortDays != 0) row.Dates[i] += " *";
                    if (period.CanOpen(book))
                    {
                        // Returning from either date link should show the same
                        // pair of readings, even if the prior date is off-page.
                        int selected = page.Columns[i].To;
                        row.Open[i] = () => { remember(selected); openDay(period.To); };
                    }
                    var report = window.Read(period,i,p!=0);
                    if (report == null)
                    {
                        row.Notes[i] = row.Unavailable = T("chartMissing");
                        row.Marks[i] = PlotMark.Gap;
                        continue;
                    }
                    legacyPower |= Views[view].Key == "chartInputs" && report.LegacyRecipePower;
                    row.Days[i] = report.Days;
                    var seal = report.Observed ? book.LastClose(period.To)?.Seal : null;
                    if (seal != null)
                        for (int s = 0; s < metrics.Length; s++)
                            row.Values[s][i] = metrics[s].Value(report, seal);
                    row.Notes[i] = Events(book, report, seal, Views[view].Key, i == 0, out row.Marks[i], out row.Unavailable);
                }
            }
            if (previous && page.First-shift < book.First && page.Columns.Any(c =>
                c.From-shift < book.First && c.To-shift >= book.First))
                Caption(b, T("chartPriorShort",book.First));
            if (legacyPower) Caption(b, T("legacyPower"));
            Plot.Draw(b, names, rows, false, Views[view].Key == "chartMargins", page.Selected,
                i=>remember(page.Columns[i].To),solo,isolate);
            if (page.Columns.Length > 1)
            {
                bool any=rows.Any(row=>row.Values.Any(line=>line.Any(value=>value.HasValue)));
                Caption(b,T(!any?"chartBlankHint":metrics.Length==1?"chartSoloHint":"chartHint"));
                return;
            }
            if (rows.All(row => row.Unavailable != null)) { Caption(b, T("chartDateHint")); return; }
            foreach (var row in rows)
                if (row.Unavailable != null) Caption(b, T("chartNoReading", row.Dates[0], row.Unavailable));
            Caption(b, T(previous ? "chartBarsPair" : "chartBars"));
        }

        private static string Events(Book book, Report report, Entry seal, string view, bool first, out PlotMark mark,
            out string unavailable)
        {
            var events = new List<string>();
            if (view == "chartInputs" && report.LegacyRecipePower) events.Add(T("legacyPower"));
            unavailable = null;
            if (seal == null) unavailable = T("chartMissing");
            else
            {
                if (report.Provisional) events.Add(T("chartCheck"));
                if (view == "chartMargins" && !report.MarginsAvailable)
                    unavailable = T(report.Revenue == 0 ? "chartNoSales" : report.Revenue < 0 ? "apWhynoRevenue" : "apWhymissingCost");
                else if (view == "chartTurns" && !report.Turnover.HasValue)
                    unavailable = T(report.MeanInventory <= 0 ? "apWhynoInventory" : "apWhynoTurn");
                else if (view == "chartHistory" && !seal.Valuation.HasValue)
                    unavailable = T("chartNoValuation");
            }
            if (unavailable != null) events.Add(unavailable);
            var previous = book.LastClose(report.From - 1)?.Seal;
            bool changed = false, policy = false, rent = false, grace = false, loss = false, equipment = false;
            foreach (var current in book.Entries(report.From, report.To))
            {
                policy |= current.Kind == Kind.Policy;
                rent |= current.Kind == Kind.RentPayment;
                grace |= current.Kind == Kind.Grace;
                foreach (var line in current.Lines)
                {
                    loss |= line.Debit == A.Loss;
                    equipment |= current.Kind == Kind.Buy && line.Debit == A.Equipment;
                }
                if (current.Kind != Kind.Seal) continue;
                if (previous != null && (previous.Rate != current.Rate || previous.Model != current.Model))
                    changed = true;
                previous = current;
            }
            if (policy) events.Add(T("chartPolicy"));
            if (rent) events.Add(T("kRentPayment"));
            if (grace) events.Add(T("kGrace"));
            if (loss) events.Add(T("chartLoss"));
            if (equipment) events.Add(T("chartEquipment"));
            if (changed) events.Add(T("chartRate"));
            if (seal != null && view == "chartHistory" && (changed || first))
                events.Add(T("chartModel", seal.Model, Percent(seal.Rate)));
            mark = seal == null ? PlotMark.Gap : events.Count > 0 ? PlotMark.Event :
                report.Estimated ? PlotMark.Estimate : PlotMark.None;
            if (report.Estimated) events.Add(T("chartEstimate"));
            return string.Join(" · ", events);
        }

        private static void Projection(CustomUIBuilder b, Book book, int cutoff, Action openQuote, ChartPick pick,
            Action<int> isolate, Action<int> future)
        {
            var seal = book.IsClosed(cutoff) ? book.LastClose(cutoff).Seal : null;
            var model = Dcf.AtClose(book, seal);
            void Details()=>b.AddButton(T("quoteOpen"),openQuote).Last.SetPreferredSize(478,40);
            if (model==null || !model.Equity.HasValue)
            {
                Caption(b,T(Dcf.Status(book.First,cutoff,seal,model)));
                Details();
                return;
            }
            var names = new[] { T("chartDown"), T("chartBase"), T("chartUp") };
            var row = new PlotRow(names.Length, model.Cases[0].Forecast.Length);
            for (int i = 0; i < row.Dates.Length; i++)
            {
                row.Dates[i] = T("chartFuture", i + 1);
                for (int s = 0; s < names.Length; s++) row.Values[s][i] = model.Cases[s].Forecast[i];
            }
            row.Notes[0] = T("chartStart");
            row.Marks[0] = PlotMark.Event;
            Caption(b, T("chartProjection", cutoff, Percent(seal.Rate)));
            Plot.Draw(b, names, new[] { row }, true,false,pick.Future,future,pick.Solo,isolate);
            Caption(b, T("chartForecastHint"));
            Details();
        }
    }
}
