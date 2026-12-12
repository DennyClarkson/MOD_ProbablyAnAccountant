using System;
using System.Linq;

namespace ProbablyAccountant
{
    internal static class ChartTests
    {
        private static void Check(bool ok, string message)
        {
            if (!ok) throw new Exception("Chart: " + message);
        }

        internal static void Run()
        {
            Pages(false);
            Pages(true);
            Check(ChartPage.Difference(15.45m, 30.08m) == -14.63m && ChartPage.Difference(-4, -9) == 5 &&
                ChartPage.Difference(0, 0) == 0 && ChartPage.Difference(null, 0) == null &&
                ChartPage.Difference(0, null) == null && ChartPage.Difference(decimal.MaxValue,-1) == null,
                "pair readings retain signs and never turn a gap into zero");
            foreach (var weekly in new[] { false, true })
                for (int selected = 12; selected <= 484; selected++)
                {
                    var page = new ChartPage(12, 484, weekly, selected);
                    var reading = page.Columns[page.Selected];
                    Check(reading.From <= selected && selected <= reading.To, "return to selected pair");
                }
            var monday = new ChartPage(29, 29, true, 0).Columns.Single();
            Check(monday.Earlier(28).To == 1 && monday.Earlier(7).To == 22, "Monday uses statement offset");
            var weeks = new ChartPage(31, 44, true, 0).Columns;
            Check(weeks.Length == 3 && weeks[0].From == 31 && weeks[0].To == 35 && weeks[1].From == 36 &&
                weeks[1].To == 42 && weeks[2].Earlier(28).From == 15 && weeks[2].Earlier(28).To == 16,
                "first and last partial weeks keep both endpoints");

            var b = new Book("chart", 2);
            b.Opening(A.Cash, 70);
            b.Close(2, 70);
            b.ResumeAfterGap(6);
            b.Opening(A.Cash, 55);
            b.Close(6, 55);
            b.Close(7, 55);
            var days = new ChartPage(1, 7, false, 0).Columns;
            Check(days[0].Read(b) == null && !days[0].CanOpen(b), "before installation");
            var partial = new ChartPeriod(1, 2);
            Check(!partial.Read(b).Complete && partial.CanOpen(b), "incomplete week with accessible close");
            Check(days[1].Read(b).Complete && days[1].Read(b).Cash == 70 && days[1].CanOpen(b), "exact close");
            Check(!days[3].Read(b).Complete && !days[3].CanOpen(b), "do not display or jump to a stale close");
            Check(!days[5].Read(b).Complete && days[5].CanOpen(b), "gap flag preserves a real closing day link");
            Check(days[6].Read(b).Complete && days[6].Read(b).Cash == 55, "resume after gap");
            Check(new ChartPeriod(2, 7).Read(b).Gap && new ChartPeriod(8, 8).Read(b) == null, "gap and open tail");
            Check(days[6].Read(b).Turnover == null, "inapplicable turnover stays blank");

            Check(ChartScale.Fit(new[] { new decimal?[] { null, null } }) == null, "all values unavailable");
            var scale = ChartScale.Fit(new[] { new decimal?[] { 0, null }, new decimal?[] { -12, 16 } });
            Check(scale.Labels.Contains("0") && scale.Position(-12) < scale.Position(0) &&
                scale.Position(0) < scale.Position(16), "zero line and shared scale across periods");
            foreach (decimal flat in new[] { 0m, 7.53m, -1m, decimal.MaxValue, decimal.MinValue, 1e-28m })
            {
                var constant = ChartScale.Fit(new[] { new decimal?[] { flat } });
                Check(constant.Position(flat) > 0 && constant.Position(flat) < 1, "constant value has margin");
            }
            CheckScale(decimal.MinValue, decimal.MaxValue);
            CheckScale(-1e-28m, 1e-28m);
            CheckScale(99999.99m, 100000m);
            CheckScale(decimal.MaxValue - 1, decimal.MaxValue);
            CheckScale(decimal.MinValue, decimal.MinValue + 1);
            CheckScale(-765.4321m, -765.4320m);
        }

        private static void Pages(bool weekly)
        {
            const int from = 9, to = 745;
            int next = from, number = 1;
            var page = new ChartPage(from, to, weekly, 0);
            Check(page.Last == to && page.Columns.Length == ChartPage.Capacity, "first screen uses newest dates");
            while (next <= to)
            {
                page = new ChartPage(from, to, weekly, next);
                Check(page.Number == number++ && page.Columns.Length <= ChartPage.Capacity &&
                    page.Columns.Length > 0 && page.First == next, "bounded contiguous page");
                foreach (var p in page.Columns)
                {
                    Check(p.From == next && p.To == Math.Min(to, weekly ? Period.Start(next, 7) + 6 : next),
                        "no skipped or duplicate dates");
                    next = p.To + 1;
                }
            }
            Check(page.Number == page.Total && next == to + 1, "all dates reachable");
            var huge = new ChartPage(1, int.MaxValue, weekly, -1);
            Check(huge.Last == int.MaxValue && huge.Columns.Length == ChartPage.Capacity, "bounded huge range");
        }

        private static void CheckScale(decimal min, decimal max)
        {
            var axis = ChartScale.Fit(new[] { new decimal?[] { min, null, max } });
            Check(axis.Position(min) >= 0 && axis.Position(min) < axis.Position(max) && axis.Position(max) <= 1,
                "preserve decimal change");
            Check(axis.Labels.Length <= 6 && axis.Labels.Distinct().Count() == axis.Labels.Length, "distinct ticks");
        }
    }
}
