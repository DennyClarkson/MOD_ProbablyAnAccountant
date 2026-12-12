using System;
using System.Collections.Generic;
using System.Linq;

namespace ProbablyAccountant
{
    internal sealed partial class Book
    {
        // Show previous events for the same exact keys. These are supporting
        // records, not a claim that one receipt prices an entire cost pool.
        internal static IEnumerable<string> DetailKeys(Entry entry)
        {
            if (string.IsNullOrEmpty(entry.Item)) yield break;
            foreach (var part in entry.Item.Split(DetailSeparators, StringSplitOptions.RemoveEmptyEntries))
            {
                int split = part.LastIndexOf(" ×", StringComparison.Ordinal);
                yield return split < 0 ? part : part.Substring(0, split);
            }
        }

        internal IEnumerable<int> RelatedBefore(int index, int count)
        {
            var current = Journal[index];
            var keys = new HashSet<string>(DetailKeys(current).Concat(current.Lines.Select(l => l.Item))
                .Where(k => !string.IsNullOrWhiteSpace(k)), StringComparer.Ordinal);
            if (keys.Count == 0) yield break;
            for (int i = index - 1; i >= 0 && count > 0; --i)
            {
                var e = Journal[i];
                if (e.Kind == Kind.Gap) yield break;
                if (e.Kind == Kind.Issue || e.Kind == Kind.Seal) continue;
                if (!e.Lines.Any(l => keys.Contains(l.Item)) && !DetailKeys(e).Any(keys.Contains)) continue;
                yield return i;
                count--;
            }
        }

        // Old fills have no memo amount. Only an intact, individually
        // numbered unit with a unique, explicit receipt can be reconstructed.
        // Never consult current lots, later sales or today's item prices.
        internal decimal? TransferCost(int index)
        {
            var e = Journal[index];
            if (!e.CanTransfer) return null;
            if (e.InternalCost.HasValue) return e.InternalCost;
            if (e.Kind != Kind.Move || e.Missing || e.Lines.Count != 0 ||
                !e.Id.StartsWith("wine.water#", StringComparison.Ordinal) || string.IsNullOrEmpty(e.Item)) return null;
            var parts = e.Item.Split(DetailSeparators, StringSplitOptions.None);
            if (parts.Length != 2 || !parts[0].EndsWith(" ×1", StringComparison.Ordinal) ||
                !parts[0].StartsWith("item/", StringComparison.Ordinal) ||
                !parts[1].StartsWith("item/", StringComparison.Ordinal) ||
                e.Item != parts[0] + " → " + parts[1]) return null;
            string key = parts[0].Substring(0, parts[0].Length - 3);
            if (key == parts[1]) return null;
            decimal? value = null;
            for (int i = index - 1; i >= 0; --i)
            {
                var receipt = Journal[i];
                if (receipt.Kind == Kind.Gap) break;
                if (!Mentions(receipt, key)) continue;
                if (value.HasValue || receipt.Missing || string.IsNullOrEmpty(receipt.Item)) return null;
                var details = receipt.Item.Split(DetailSeparators, StringSplitOptions.None);
                if (!details.Contains(parts[0]) || DetailKeys(receipt).Count(k => k == key) != 1) return null;
                var lines = receipt.Lines.Where(l => l.Item == key).ToArray();
                if (receipt.Kind == Kind.Gift && lines.Length == 0) value = 0;
                else if ((receipt.Kind == Kind.Buy || receipt.Kind == Kind.Opening) &&
                    lines.Length == 1 && lines[0].Debit == A.Goods &&
                    lines[0].Credit == (receipt.Kind == Kind.Buy ? A.Cash : A.Capital))
                    value = lines[0].Amount;
                else return null;
            }
            return value;
        }
    }
}
