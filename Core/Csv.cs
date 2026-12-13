using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace ProbablyAccountant
{
    internal static class LedgerCsv
    {
        internal static readonly string[] Columns = {
            "date", "csvOrder", "voucher", "csvLine", "csvStatus", "csvKind", "csvSummary", "csvSource",
            "csvDebit", "csvCredit", "csvDr", "csvCr", "csvCurrency", "csvFlow", "csvNet", "csvCost",
            "csvItem", "csvQty", "csvDetail", "csvEstimate", "csvMissing", "csvPolicy", "csvRate",
            "csvValue", "csvModel", "csvInternal", "csvGross"
        };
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

        // High-volume exports stream typed fields, avoiding one object array
        // and many boxed numbers per line. All paths still quote and protect
        // text in exactly the same way. The number cache lives for one file.
        internal abstract class Sheet
        {
            internal abstract void Empty(int count=1);
            internal abstract void Text(string text);
            internal abstract void Integer(int number);
            internal abstract void Amount(decimal? amount);
            internal abstract void End();

            internal void Row(params object[] cells)
            {
                foreach(object cell in cells)
                    if(cell is string text) Text(text);
                    else if(cell is decimal amount) Amount(amount);
                    else if(cell is int number) Integer(number);
                    else if(cell==null) Empty();
                    else throw new InvalidOperationException("Unsupported CSV field");
                End();
            }
        }

        internal sealed class CsvSheet : Sheet
        {
            readonly TextWriter writer;
            readonly int columns;
            int used;
            readonly Dictionary<decimal,string> formatted=new Dictionary<decimal,string>();
            internal CsvSheet(TextWriter output,string[] header)
            {
                writer=output; columns=header.Length;
                foreach(string value in header) Text(value);
                End();
            }
            void Next()
            {
                if(used++!=0) writer.Write(',');
            }
            internal override void Empty(int count=1)
            {
                for(int i=0;i<count;i++) Next();
            }
            internal override void Text(string text)
            {
                Next();
                if(text==null) return;
                writer.Write('"');
                if(NeedsPrefix(text)) writer.Write('\'');
                writer.Write(text.IndexOf('"')<0?text:text.Replace("\"","\"\""));
                writer.Write('"');
            }
            internal override void Integer(int number)
            {
                Next(); writer.Write(number.ToString(Invariant));
            }
            internal override void Amount(decimal? amount)
            {
                Next();
                if(!amount.HasValue) return;
                decimal value=amount.Value;
                if(!formatted.TryGetValue(value,out string text))
                {
                    text=value.ToString("0.############################",Invariant);
                    if(formatted.Count<512) formatted.Add(value,text);
                }
                writer.Write(text);
            }
            internal override void End()
            {
                if(used!=columns) throw new InvalidOperationException("CSV column count");
                writer.Write("\r\n");
                used=0;
            }
        }

        // Quantities were saved in Book.Detail, not as fields on every posting.
        // Only extract an unambiguous historical quantity. Never use current lots.
        static decimal? ReadQuantities(Entry entry, Dictionary<string, decimal?> quantities)
        {
            quantities.Clear();
            if (string.IsNullOrEmpty(entry.Item) || entry.Item.IndexOf('×') < 0) return null;
            decimal? Read(string item)
            {
                int split=item.LastIndexOf(" ×",StringComparison.Ordinal);
                if(split<1) return null;
                string key=item.Substring(0,split);
                decimal? quantity=!quantities.ContainsKey(key) &&
                    decimal.TryParse(item.Substring(split+2),NumberStyles.AllowDecimalPoint,Invariant,out decimal units)
                    && units>0?units:(decimal?)null;
                quantities[key]=quantity;
                return quantity;
            }
            if(!Book.MultipleDetails(entry.Item)) return Read(entry.Item);
            foreach(var item in entry.Item.Split(Book.DetailSeparators,StringSplitOptions.None)) Read(item);
            return null; // Multiple details cannot supply a quantity for an unkeyed row.
        }

        // One row per paired line. Keep nonposting records (including seals and
        // missing-data notices) with blank accounting cells, never synthetic zeros.
        public static byte[] Export(Book book, int from, int to, Func<string, string> translate, Func<Entry, string> summary)
        {
            if (book == null) throw new ArgumentNullException(nameof(book));
            if (translate == null) throw new ArgumentNullException(nameof(translate));
            if (summary == null) throw new ArgumentNullException(nameof(summary));
            using(var bytes=new MemoryStream())
            {
                using(var writer=new StreamWriter(bytes,new UTF8Encoding(true),4096,true))
                    Journal(new CsvSheet(writer,Array.ConvertAll(Columns,translate.Invoke)),book,from,to,translate,summary);
                return bytes.ToArray();
            }
        }

        internal static void Journal(Sheet sheet,Book book,int from,int to,Func<string,string> translate,
            Func<Entry,string> summary)
        {
            var labels=new Dictionary<string,string>(StringComparer.Ordinal);
            string T(string key)
            {
                if(!labels.TryGetValue(key,out string label)) labels[key]=label=translate(key);
                return label;
            }
            string Flag(bool value)=>T(value?"csvYes":"csvNo");
            var accounts=new string[Enum.GetValues(typeof(A)).Length];
            var kinds=new string[Enum.GetValues(typeof(Kind)).Length];
            var flows=new string[Enum.GetValues(typeof(Flow)).Length];
            string Account(A account)=>accounts[(int)account]??(accounts[(int)account]=T("a"+account));
            string KindName(Kind kind)=>kinds[(int)kind]??(kinds[(int)kind]=T("k"+kind));
            string FlowName(Flow flow)=>flows[(int)flow]??(flows[(int)flow]=T("f"+flow));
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
                    sheet.Integer(day); sheet.Integer(order); sheet.Text(voucher);
                    if(line==null) sheet.Empty(); else sheet.Integer(j+1);
                    sheet.Text(T(closed?"csvClosed":"csvOpen")); sheet.Text(KindName(entry.Kind));
                    sheet.Text(description); sheet.Text(entry.Id);
                    if(line==null) sheet.Empty(4);
                    else
                    {
                        sheet.Text(Account(line.Debit)); sheet.Text(Account(line.Credit));
                        sheet.Amount(line.Amount); sheet.Amount(line.Amount);
                    }
                    sheet.Text(T("csvCredits")); sheet.Text(flow?FlowName(line.Flow):null);
                    sheet.Amount(flow?(decimal?)line.Delta(A.Cash):null);
                    sheet.Amount(cost?(decimal?)line.Delta(A.Cost):null);
                    sheet.Text(key); sheet.Amount(quantity); sheet.Text(entry.Item);
                    sheet.Text(Flag(entry.Estimated)); sheet.Text(Flag(entry.ReviewMissing));
                    if(seal)
                    {
                        sheet.Text(Flag(entry.Impairment)); sheet.Amount(100m*entry.Rate);
                        sheet.Amount(entry.Valuation); sheet.Integer(entry.Model);
                    }
                    else sheet.Empty(4);
                    sheet.Amount(j==0?book.TransferCost(i):null);
                    sheet.Amount(j==0?entry.SaleGross:null);
                    sheet.End();
                }
            }
        }
    }
}
