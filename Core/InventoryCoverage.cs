using System;
using System.Collections.Generic;
using System.Linq;

namespace ProbablyAccountant
{
    internal sealed partial class Book
    {
        // A newly visible storage location can reveal pre-existing capital.
        // Keep adjustments on the load day, never change old lots or seals.
        internal void AdmitStock(Part part, decimal value, bool estimate)
        {
            if (part.Qty != 1 || value <= 0 || !part.Key.StartsWith("item/", StringComparison.Ordinal)
                || Lots.ContainsKey(part.Key) || Journal.Any(e => Mentions(e, part.Key))) return;
            Receive("stock.coverage/" + part.Key, Kind.Post, part, value, estimate);
        }

        internal static readonly string[] DetailSeparators = { " · ", " ← ", " → " };
        internal static bool Mentions(Entry e, string key)
        {
            if (string.IsNullOrEmpty(key)) return false;
            foreach (var line in e.Lines) if (line.Item == key) return true;
            // Zero-cost gifts and disposals can have a detail but no money lines.
            if (string.IsNullOrEmpty(e.Item)) return false;
            int start=e.Item.IndexOf(key,StringComparison.Ordinal);
            if(start<0) return false;
            if(start==0 && (e.Item.Length==key.Length || e.Item.Length>=key.Length+2 &&
                e.Item[key.Length]==' ' && e.Item[key.Length+1]=='×') &&
                !MultipleDetails(key)) return true;
            return e.Item.Split(DetailSeparators, StringSplitOptions.None)
                .Any(p => p == key || p.StartsWith(key + " ×", StringComparison.Ordinal));
        }

        internal static bool MultipleDetails(string value)
        {
            foreach(string separator in DetailSeparators)
                if(value.IndexOf(separator,StringComparison.Ordinal)>=0) return true;
            return false;
        }

        // Only an intact set can identify the starter tapes with enough
        // confidence. A discrepancy on any one item leaves the whole set alone.
        internal void CorrectOpeningSet(Part[] items, int auditDay)
        {
            if (items.Length == 0 || items.Select(p => p.Key).Distinct().Count() != items.Length
                || auditDay != Day - 1 || LastClose(auditDay)?.Seal.Model != 2
                || LastClose(auditDay - 1)?.Seal.Model != 1) return;
            var receipts = new List<Line>();
            foreach (var p in items)
            {
                if (p.Account != A.Goods || p.Qty != 1 || !Lots.TryGetValue(p.Key, out var lot)
                    || lot.Qty != 1 || lot.Account != A.Goods || lot.Type != p.Type || !lot.Estimated
                    || lot.Missing || lot.Reserve != 0 || lot.Cost <= 0 || lot.Cost != Round(p.Weight)) return;
                var refs = Journal.Where(e => Mentions(e, p.Key)).Take(2).ToArray();
                if (refs.Length != 1) return;
                var e = refs[0];
                if (e.Day != auditDay || e.Kind != Kind.Base || !e.Id.StartsWith("inventory.in#", StringComparison.Ordinal)
                    || !e.Estimated || !e.Missing || e.Lines.Count != 1 || e.Item != Detail(new[] { p })) return;
                var line = e.Lines[0];
                if (line.Debit != A.Goods || line.Credit != A.Suspense || line.Flow != Flow.None
                    || line.Item != p.Key || line.Amount != lot.Cost) return;
                receipts.Add(line);
            }
            // One atomic voucher for the confirmed group. It carries no new
            // stock or cash and cannot clear an unrelated suspense posting.
            Record("stock.correction/" + auditDay, Kind.Post, Detail(items), d => {
                foreach (var line in receipts)
                    d.Pair(A.Suspense, A.Capital, line.Amount, Flow.None, line.Item);
                d.E.Estimated = true;
                d.E.Missing = false;
            });
        }
    }
}
