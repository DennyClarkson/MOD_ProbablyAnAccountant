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
        internal static List<string[]> Read(byte[] bytes)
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
                    Check(row.Count == 27, "consistent columns");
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
            Check(rows.Count == 9 && rows[0][0] == "日号" && rows[0][24] == "csvModel" &&
                rows[0][25]=="csvInternal" && rows[0][26]=="csvGross", "translated headers");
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
            Check(rows[2][26]=="1.25" && rows[3][26]=="" && rows[2][25]=="", "gross once per sale");
            Transfers();
            Quantities();
            VoucherLookupTests.Run();
        }

        static void Quantities()
        {
            var b = new Book("quantity", 1);
            void Add(string detail, params string[] keys) => b.Journal.Add(new Entry {
                Day = 1, Id = b.Id("in"), Kind = Kind.Buy, Item = detail,
                Lines = keys.Select(k => new Line { Item = k, Debit = A.Goods, Credit = A.Cash, Amount = 1 }).ToList()
            });
            Add("a ×1 · a ×2 · b ×3 ← c ×2/5 → d ×0 · e ×-1 · f ×.12 · g ×? · g ×1",
                "a", "b", "b", "c", "d", "e", "f", "g", "", null);
            Add("a ×1.20", null, "", "a", "a", "b");
            Add("a", "a");
            var rows = Read(LedgerCsv.Export(b, 1, 1, k => k, e => e.Id));
            Check(rows.Skip(1).Select(r => r[17]).SequenceEqual(new[] {
                "", "3", "", "", "", "", "0.12", "", "", "",
                "1.2", "1.2", "1.2", "", "", ""
            }), "only the first row of each unambiguous key has quantity");
        }

        static void Transfers()
        {
            var b = new Book("water", 9);
            var bottle = new Part("item/398/wine_bottle","wine_bottle");
            var water = new Part("item/114/water_ration","water_ration");
            var other = new Part("item/115/water_ration_small","water_ration_small");
            b.Opening(A.Cash, 269);
            b.Gift("bottle", bottle);
            water = new Part(water.Key,water.Type,1,24);
            other = new Part(other.Key,other.Type,1,12);
            b.Buy("pair",36,water,other);
            b.BottleInputs("wine.water#4",bottle,new[]{water},false);
            b.BottleInputs("wine.water#4",bottle,new[]{water},false);
            var t = new TAccount(b,A.Goods,9,9);
            Check(t.Dr==36 && t.Cr==0 && b.Cash==233 && b.Journal.Count==4 &&
                b.Journal[3].Lines.Count==0 && b.Journal[3].InternalCost==24, "same-account transfer");
            Book Reload()
            {
                string token = Storage.Encode(b,(_,__)=>throw new Exception("expected inline"),_=>null);
                return Storage.Decode(token,"water",_=>null);
            }
            b = Reload();
            Check(b.Journal[3].InternalCost==24 && !b.Journal[3].Valuation.HasValue &&
                b.RelatedBefore(3,4).SequenceEqual(new[]{2,1}),"stored memo and exact earlier receipts");
            b.Journal[3].InternalCost=null; // Legacy v1 fill, prior to memo amounts.
            b = Reload();
            b.BottleInputs("wine.start#5",bottle,Array.Empty<Part>(),true);
            b.Close(9,233);
            b.Finish("wine.finish#7",bottle.Key,bottle);
            b.Sell("sell",21,bottle);
            Check(b.TransferCost(3)==24 && b.Journal[3].InternalCost==null && b.Journal[7].SaleGross==-3 &&
                !b.Lots.ContainsKey(bottle.Key), "legacy fill uses only earlier evidence");
            var rows = Read(LedgerCsv.Export(b,9,10,k=>k,e=>e.Id));
            Check(rows[5][25]=="24" && rows[5][23]=="" && rows[5][10]=="" && rows[5][14]=="" &&
                rows.Count(r=>r[25]!="")==2 && rows.Count(r=>r[26]=="-3")==1, "memo outside GL and valuation");
            b.Journal[2].Missing=true;
            Check(b.TransferCost(3)==null,"uncertain history stays blank");
            b.Journal[2].Missing=false;
            b.Journal[1].Item=water.Key+" ×1";
            Check(b.TransferCost(3)==null,"ambiguous history stays blank");
            b.Journal[2].Kind=Kind.Gap;
            Check(b.TransferCost(3)==null && !b.RelatedBefore(3,4).Any(), "never cross a gap");

            var p=new Book("parts",1);
            var from=new Part("pool/p","p",2);
            var to=new Part("item/1/p","p");
            p.Import(from,11.33m,false);
            p.Move("split",new Part(from.Key,from.Type),to);
            Check(p.Journal.Last().InternalCost==5.67m && p.Lots[to.Key].Net==5.67m, "partial split rounds once");
            p.Sell("asset",6,new Part("absent","p"));
            Check(!p.Journal.Last().SaleGross.HasValue, "missing cost cannot imply profit");
            var fixedAsset=new Part("item/10/machine","machine",1,10,A.Equipment);
            p.Import(fixedAsset,10,false);
            p.Sell("equipment",9,fixedAsset);
            Check(!p.Journal.Last().SaleGross.HasValue,"equipment proceeds excluded");
            p.Gift("free",new Part("item/12/gift","gift"));
            p.Move("free-move",new Part("item/12/gift","gift"),new Part("pool/gift","gift"));
            Check(p.Journal.Last().InternalCost==0,"known free motion is zero");
        }
    }
}
