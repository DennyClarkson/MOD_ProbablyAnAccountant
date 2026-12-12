using System;
using System.Globalization;

namespace ProbablyAccountant
{
    internal readonly struct ChartPeriod
    {
        internal readonly int From, To;
        internal ChartPeriod(int from, int to) { From = from; To = to; }
        // A clipped week must be compared with the same number of earlier days.
        internal ChartPeriod Earlier(int shift) => new ChartPeriod(From - shift, To - shift);
        internal bool CanOpen(Book book) => To >= book.First && book.IsClosed(To);
        internal Report Read(Book book) => To < book.First || To >= book.Day ? null : new Report(book, From, To);
    }

    // Count from the newest end so the default page fills the chart. No sampling:
    // every period, including a gap, keeps its own column and exact date.
    internal sealed class ChartPage
    {
        internal const int Capacity = Period.Month;
        internal readonly ChartPeriod[] Columns;
        internal readonly int Number, Total;
        internal int First => Columns[0].From;
        internal int Last => Columns[Columns.Length - 1].To;
        internal readonly int Selected;
        internal readonly int FirstShortDays, LastShortDays;

        // The change belongs to a pair of recorded readings. A gap on
        // either side is not a zero, even when the other reading exists.
        internal static decimal? Difference(decimal? current, decimal? prior)
        {
            if (!current.HasValue || !prior.HasValue) return null;
            try { return current.Value - prior.Value; }
            catch (OverflowException) { return null; }
        }

        internal ChartPage(int from, int to, bool weekly, int focus)
        {
            if (from < 1 || to < from) throw new ArgumentOutOfRangeException(nameof(from));
            int length = weekly ? Period.Week : 1;
            int count = Period.Number(to, length) - Period.Number(from, length) + 1;
            if (focus < from || focus > to) focus = to;
            int back = (Period.Number(to, length) - Period.Number(focus, length)) / Capacity;
            Total = (count - 1) / Capacity + 1;
            Number = Total - back;
            int stop = count - back * Capacity, start = Math.Max(0, stop - Capacity);
            Selected = Period.Number(focus, length) - Period.Number(from, length) - start;
            Columns = new ChartPeriod[stop - start];
            int origin = Period.Start(from, length);
            for (int i = start; i < stop; i++)
            {
                int first = i == 0 ? from : origin + i * length;
                int last = i == count - 1 ? to : origin + (i + 1) * length - 1;
                Columns[i - start] = new ChartPeriod(first, last);
            }
            // A clipped week on the same line as a full week can look like
            // a sharp decline. Warn about the range, never scale up a total.
            if (weekly && Columns.Length > 1)
            {
                int head = Columns[0].To - First + 1;
                int tail = Last - Columns[Columns.Length - 1].From + 1;
                if (head < Period.Week) FirstShortDays = head;
                if (tail < Period.Week) LastShortDays = tail;
            }
        }
    }

    internal sealed class ChartScale
    {
        private readonly decimal origin;
        private readonly double low, span;
        internal readonly string[] Labels;
        internal string Offset => origin == 0 ? null : origin.ToString("G29", CultureInfo.InvariantCulture);

        internal static ChartScale Fit(decimal?[][] values, bool includeZero = false)
        {
            // Bars encode distance from zero. A history line can instead
            // magnify a narrow range of balances. Neither invents a value.
            bool any = false;
            decimal min = includeZero ? 0 : decimal.MaxValue;
            decimal max = includeZero ? 0 : decimal.MinValue;
            foreach (var series in values)
                foreach (var amount in series)
                {
                    if (!amount.HasValue) continue;
                    any = true;
                    min = Math.Min(min, amount.Value);
                    max = Math.Max(max, amount.Value);
                }
            if (!any) return null;
            // Small changes on large balances can round to identical tick labels
            // or even the same double. Subtract the base in decimal first.
            bool relative = min != max && Math.Sign(min) == Math.Sign(max) &&
                (double)(max - min) * 10000 < Math.Abs((double)min);
            return new ChartScale(min, max, relative ? min : 0);
        }

        private ChartScale(decimal min, decimal max, decimal origin)
        {
            this.origin = origin;
            double a = (double)(min - origin), b = (double)(max - origin);
            if (a == b)
            {
                double margin = a == 0 ? 1 : Math.Abs(a) * .1;
                a -= margin;
                b += margin;
            }
            double raw = (b - a) / 4;
            double power = Math.Pow(10, Math.Floor(Math.Log10(raw)));
            double ratio = raw / power;
            double step = power * (ratio <= 1 ? 1 : ratio <= 2 ? 2 : ratio <= 2.5 ? 2.5 : ratio <= 5 ? 5 : 10);
            int first = (int)Math.Floor(a / step + 1e-9), last = (int)Math.Ceiling(b / step - 1e-9);
            low = first * step;
            span = (last - first) * step;
            Labels = new string[last - first + 1];
            for (int i = first; i <= last; i++)
                Labels[i - first] = (i * step).ToString("G6", CultureInfo.InvariantCulture);
        }

        internal float Position(decimal value) =>
            (float)Math.Max(0, Math.Min(1, ((double)(value - origin) - low) / span));
    }
}
