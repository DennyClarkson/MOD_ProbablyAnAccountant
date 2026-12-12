using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace ProbablyAccountant
{
    internal static class LedgerCsv
    {
        static readonly string[] Columns = {
            "date", "csvOrder", "voucher", "csvLine", "csvStatus", "csvKind", "csvSummary", "csvSource",
            "csvDebit", "csvCredit", "csvDr", "csvCr", "csvCurrency", "csvFlow", "csvNet", "csvCost",
            "csvItem", "csvQty", "csvDetail", "csvEstimate", "csvMissing", "csvPolicy", "csvRate",
            "csvValue", "csvModel", "csvInternal", "csvGross"
        };
        static readonly string[] Separators = { " · ", " ← ", " → " };
        static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

        // Quotes alone do not stop spreadsheet formulas. Guard text only, so a
        // genuine negative cash flow remains a numeric cell.
        static bool NeedsPrefix(string text)
        {
            foreach (char c in text)
            {
                if (c == '\t' || c == '\r' || c == '\n') return true;
                if (char.IsWhiteSpace(c) || char.IsControl(c) ||
                    char.GetUnicodeCategory(c) == UnicodeCategory.Format) continue;
                return "=+-@＝＋－＠".IndexOf(c) >= 0;
            }
            return false;
        }

        internal static void WriteRow(TextWriter writer, params object[] cells)
        {
            for (int i = 0; i < cells.Length; i++)
            {
                if (i != 0) writer.Write(',');
                if (cells[i] is string text)
                {
                    writer.Write('"');
                    if (NeedsPrefix(text)) writer.Write('\'');
                    writer.Write(text.Replace("\"", "\"\""));
                    writer.Write('"');
                }
                else if (cells[i] is decimal amount) writer.Write(amount.ToString("0.############################", Invariant));
                else if (cells[i] is int number) writer.Write(number.ToString(Invariant));
            }
            writer.Write("\r\n");
        }

        // Quantities were saved in Book.Detail, not as fields on every posting.
        // Only extract an unambiguous historical quantity. Never use current lots.
        static decimal? ReadQuantities(Entry entry, Dictionary<string, decimal?> quantities)
        {
            quantities.Clear();
            if (string.IsNullOrEmpty(entry.Item) || entry.Item.IndexOf('×') < 0) return null;
            string[] items = entry.Item.Split(Separators, StringSplitOptions.None);
            foreach (var item in items)
            {
                int split = item.LastIndexOf(" ×", StringComparison.Ordinal);
                if (split < 1) continue;
                string key = item.Substring(0, split);
                decimal? value = !quantities.ContainsKey(key) && decimal.TryParse(item.Substring(split + 2),
                    NumberStyles.AllowDecimalPoint, Invariant, out decimal units) && units > 0 ? units : (decimal?)null;
                quantities[key] = value;
                if (items.Length == 1) return value; // Also usable on an unkeyed row.
            }
            return null;
        }

        // One row per paired line. Keep nonposting records (including seals and
        // missing-data notices) with blank accounting cells, never synthetic zeros.
        public static byte[] Export(Book book, int from, int to, Func<string, string> translate, Func<Entry, string> summary)
        {
            if (book == null) throw new ArgumentNullException(nameof(book));
            if (translate == null) throw new ArgumentNullException(nameof(translate));
            if (summary == null) throw new ArgumentNullException(nameof(summary));
            var labels = new Dictionary<string, string>(StringComparer.Ordinal);
            string T(string key)
            {
                if (!labels.TryGetValue(key, out string label)) labels[key] = label = translate(key);
                return label;
            }
            string Flag(bool value) => T(value ? "csvYes" : "csvNo");
            using (var bytes = new MemoryStream())
            {
                using (var writer = new StreamWriter(bytes, new UTF8Encoding(true), 4096, true))
                {
                    WriteRow(writer, Array.ConvertAll(Columns, T));
                    int day = 0, order = 0;
                    bool closed = false;
                    var seen = new HashSet<string>(StringComparer.Ordinal);
                    var quantities = new Dictionary<string, decimal?>(StringComparer.Ordinal);
                    for (int i = book.FirstIndex(from); i < book.Journal.Count; i++)
                    {
                        var entry = book.Journal[i];
                        if (entry.Day > to) break;
                        if (day != entry.Day) { day = entry.Day; order = 0; closed = book.IsClosed(day); }
                        order++;
                        string voucher = "V" + (i + 1).ToString("D5", Invariant);
                        string description = summary(entry);
                        bool seal = entry.Kind == Kind.Seal;
                        seen.Clear();
                        var single = ReadQuantities(entry, quantities);
                        for (int j = 0; j < Math.Max(1, entry.Lines.Count); j++)
                        {
                            Line line = entry.Lines.Count == 0 ? null : entry.Lines[j];
                            bool flow = line != null && line.Flow != Flow.None;
                            bool cost = line != null && (line.Debit == A.Cost || line.Credit == A.Cost);
                            string key = line?.Item;
                            decimal? quantity = null;
                            if (seen.Add(key))
                            {
                                if (string.IsNullOrEmpty(key)) quantity = single;
                                else quantities.TryGetValue(key, out quantity);
                            }
                            WriteRow(writer, day, order, voucher, line == null ? (int?)null : j + 1,
                                T(closed ? "csvClosed" : "csvOpen"), T("k" + entry.Kind), description, entry.Id,
                                line == null ? null : T("a" + line.Debit), line == null ? null : T("a" + line.Credit),
                                line?.Amount, line?.Amount, T("csvCredits"), flow ? T("f" + line.Flow) : null,
                                flow ? (decimal?)line.Delta(A.Cash) : null, cost ? (decimal?)line.Delta(A.Cost) : null,
                                key, quantity, entry.Item,
                                Flag(entry.Estimated), Flag(entry.Missing), seal ? Flag(entry.Impairment) : null,
                                seal ? (decimal?)(100m * entry.Rate) : null, seal ? entry.Valuation : null,
                                seal ? (int?)entry.Model : null,
                                j == 0 ? book.TransferCost(i) : null, j == 0 ? entry.SaleGross : null);
                        }
                    }
                }
                return bytes.ToArray();
            }
        }
    }
}
