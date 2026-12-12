using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace ProbablyAccountant
{
    internal static class CsvTests
    {
        static void Check(bool ok, string name)
        {
            if (!ok) throw new Exception("CSV: " + name);
        }

        // Parse logical records, including embedded delimiters, quotes and newlines.
        static List<string[]> Read(byte[] bytes)
        {
            Check(bytes.Take(3).SequenceEqual(new byte[] { 0xef, 0xbb, 0xbf }), "UTF-8 BOM");
            string text = new UTF8Encoding(false, true).GetString(bytes, 3, bytes.Length - 3);
            var rows = new List<string[]>();
            var row = new List<string>();
            var cell = new StringBuilder();
            bool quoted = false;
            for (int i = 0; i < text.Length; i++)
            {
                char ch = text[i];
                if (ch == '"')
                {
                    if (quoted && i + 1 < text.Length && text[i + 1] == '"') { cell.Append('"'); i++; }
                    else quoted = !quoted;
                }
                else if (!quoted && (ch == ',' || ch == '\r'))
                {
                    row.Add(cell.ToString());
                    cell.Clear();
                    if (ch == ',') continue;
                    Check(++i < text.Length && text[i] == '\n', "CRLF records");
                    Check(row.Count == 25, "consistent columns");
                    rows.Add(row.ToArray());
                    row.Clear();
                }
                else cell.Append(ch);
            }
            Check(!quoted && cell.Length == 0 && row.Count == 0, "final CRLF and balanced quotes");
            return rows;
        }

        public static void Run()
        {
            var book = new Book("csv", 3);
            book.Opening(A.Cash, 500);
            book.Close(3, 500);
            string key = "批次,乙\"\r\nQ";
            book.Buy("in", 3.75m, new Part(key, "goods", 1.5m));
            book.Sell("out", 2.50m, new Part(key, "goods", .5m));
            book.Issue("=unsafe", " \t+formula");
            book.Close(4, 498.75m);
            book.Journal.Last().Valuation = 90.15m;
            book.Journal.Last().Model = 2; // Archived valuation fixture.
            book.Buy("bundle", 20, new Part("a", "a"), new Part("b", "b"));
            book.Gift("free", new Part("free", "sample", 3));
            string Label(string k) => k == "date" ? "日号" : k;
            string Summary(Entry e) => e.Kind == Kind.Issue ? "\u200b@formula" : "说明, \"收入\"\r\n明细";
            string Snapshot() => Storage.Encode(book, (_, __) => throw new Exception("unexpected sidecar"), _ => null);
            var before = Snapshot();
            byte[] bytes;
            var culture = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
                bytes = LedgerCsv.Export(book, 4, 5, Label, Summary);
            }
            finally { CultureInfo.CurrentCulture = culture; }
            Check(bytes.SequenceEqual(LedgerCsv.Export(book, 4, 5, Label, Summary)), "culture-independent output");
            var rows = Read(bytes);
            Check(rows.Count == 9 && rows[0][0] == "日号" && rows[0][24] == "csvModel", "translated headers");
            var buy = rows[1];
            Check(buy[0] == "4" && buy[1] == "1" && buy[2] == "V00003" && buy[3] == "1" &&
                buy[4] == "csvClosed" && buy[5] == "kBuy" && buy[6] == Summary(book.Journal[2]) &&
                buy[7] == "in", "stable voucher IDs and escaped summary");
            Check(buy[8] == "aGoods" && buy[9] == "aCash" && buy[10] == buy[11] && buy[10] == "3.75" &&
                buy[12] == "csvCredits" && buy[13] == "fOperating" && buy[14] == "-3.75" &&
                buy[16] == key && buy[17] == "1.5", "paired entries and signed cash");
            Check(rows[2][2] == rows[3][2] && rows[3][3] == "2" && rows[2][14] == "2.5" &&
                rows[3][14] == "" && rows[3][15] == "1.25" && rows[2][17] == "0.5" && rows[3][17] == "",
                "cost line does not duplicate cash or sale quantity");
            Check(rows[4][6] == "'\u200b@formula" && rows[4][7] == "'=unsafe" &&
                rows[4][18] == "' \t+formula" && rows[4][10] == "" && rows[4][20] == "csvYes",
                "formula protection and missing-source notice");
            Check(rows[5][5] == "kSeal" && rows[5][21] == "csvNo" && rows[5][22] == "12" &&
                rows[5][23] == "90.15" && rows[5][24] == "2", "historical seal");
            Check(rows[6][0] == "5" && rows[6][1] == "1" && rows[6][4] == "csvOpen" &&
                rows[6][19] == "csvYes" && rows[7][17] == "1", "open day and estimate");
            Check(rows[8][10] == "" && rows[8][17] == "3", "zero-cost nonposting record");
            Check(Read(LedgerCsv.Export(book, 4, 4, Label, Summary)).Count == 6, "inclusive day filter");
            Check(Read(LedgerCsv.Export(book, 6, 7, Label, Summary)).Count == 1, "empty history has headers");
            Check(before == Snapshot() && book.Cash == 478.75m, "read-only export");
        }
    }
}
