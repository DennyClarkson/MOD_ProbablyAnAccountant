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
            if (!MultipleDetails(entry.Item))
            {
                int at=entry.Item.LastIndexOf(" ×",StringComparison.Ordinal);
                yield return at<0?entry.Item:entry.Item.Substring(0,at);
                yield break;
            }
            foreach (var part in entry.Item.Split(DetailSeparators, StringSplitOptions.RemoveEmptyEntries))
            {
                int split = part.LastIndexOf(" ×", StringComparison.Ordinal);
                yield return split < 0 ? part : part.Substring(0, split);
            }
        }

        // Order is append-only between RestoreIndex calls. Index just the prefix
        // requested so far. Short intervals and nearby links need no index.
        const int DirectScan = 32;
        VoucherLookup voucherLookup;

        sealed class VoucherLookup
        {
            static int LowerBoundIn(List<int> positions, int index)
            {
                int i = positions.BinarySearch(index);
                return i < 0 ? ~i : i;
            }

            // Most numbered items appear once. A nonnegative value is that
            // voucher position; ~value selects a list for repeated items.
            readonly Dictionary<int, int> byItem = new Dictionary<int, int>();
            readonly List<List<int>> repeated = new List<List<int>>();
            readonly List<int> gaps = new List<int>();
            int next;

            // Store only hashes, never a copy of every detail string. Mentions
            // accepts a prefix ending at any " ×", while DetailKeys strips
            // only the last suffix. Both callers recheck the original keys.
            static int Bucket(string key)
            {
                int split = key.IndexOf(" ×", StringComparison.Ordinal);
                return (split < 0 ? key : key.Substring(0, split)).GetHashCode();
            }
            void Add(string key)
            {
                if (string.IsNullOrEmpty(key)) return;
                int hash = Bucket(key);
                if (!byItem.TryGetValue(hash, out int pos)) byItem.Add(hash, next);
                else if (pos < 0)
                {
                    var list = repeated[~pos];
                    if (list[list.Count - 1] != next) list.Add(next);
                }
                else if (pos != next)
                {
                    byItem[hash] = ~repeated.Count;
                    repeated.Add(new List<int>(2) { pos, next });
                }
            }
            internal void Extend(List<Entry> journal, int until)
            {
                for (; next < until; next++)
                {
                    var e = journal[next];
                    if (e.Kind == Kind.Gap) gaps.Add(next);
                    foreach (var line in e.Lines) Add(line.Item);
                    if (string.IsNullOrEmpty(e.Item)) continue;
                    // Every detail separator has a space on each side.
                    // A single unit like "item/123/water ×1" needs no split.
                    if (e.Item.IndexOf(' ') == e.Item.LastIndexOf(' ')) Add(e.Item);
                    else foreach (var part in e.Item.Split(DetailSeparators, StringSplitOptions.RemoveEmptyEntries))
                        Add(part);
                }
            }
            internal int AfterGap(int until)
            {
                int n = LowerBoundIn(gaps, until);
                return n == 0 ? 0 : gaps[n - 1] + 1;
            }
            internal IEnumerable<int> Candidates(string key, int from, int until, bool reverse)
            {
                if (!byItem.TryGetValue(Bucket(key), out int pos)) yield break;
                if (pos >= 0)
                {
                    if (pos >= from && pos < until) yield return pos;
                    yield break;
                }
                var p = repeated[~pos];
                int lo = LowerBoundIn(p, from), hi = LowerBoundIn(p, until);
                while (lo < hi) yield return reverse ? p[--hi] : p[lo++];
            }
        }

        VoucherLookup Lookup(int until)
        {
            if (voucherLookup == null) voucherLookup = new VoucherLookup();
            voucherLookup.Extend(Journal, until);
            return voucherLookup;
        }

        internal IEnumerable<int> MentionIndices(string key, int from, int until)
        {
            if (string.IsNullOrEmpty(key) || from >= until) yield break;
            var candidates = until - from <= DirectScan ? Enumerable.Range(from, until - from)
                : Lookup(until).Candidates(key, from, until, false);
            foreach (int i in candidates)
                if (Mentions(Journal[i], key)) yield return i;
        }

        internal IEnumerable<int> RelatedBefore(int index, int count)
        {
            var current = Journal[index];
            var keys = new HashSet<string>(DetailKeys(current).Concat(current.Lines.Select(l => l.Item))
                .Where(k => !string.IsNullOrWhiteSpace(k)), StringComparer.Ordinal);
            if (keys.Count == 0 || count <= 0) yield break;
            bool Related(Entry e) => e.Kind != Kind.Issue && e.Kind != Kind.Seal &&
                (e.Lines.Any(l => keys.Contains(l.Item)) || DetailKeys(e).Any(keys.Contains));
            int until = Math.Max(0, index - DirectScan);
            for (int i = index - 1; i >= until; --i)
            {
                var e = Journal[i];
                if (e.Kind == Kind.Gap) yield break;
                if (!Related(e)) continue;
                yield return i;
                if (--count == 0) yield break;
            }
            if (until == 0) yield break;
            var lookup = Lookup(until);
            int from = lookup.AfterGap(until);
            var latest = new SortedSet<int>();
            foreach (var key in keys)
                foreach (int i in lookup.Candidates(key, from, until, true))
                {
                    if (latest.Count == count && i <= latest.Min) break;
                    if (Related(Journal[i])) latest.Add(i);
                    if (latest.Count > count) latest.Remove(latest.Min);
                }
            foreach (int i in latest.Reverse()) yield return i;
        }

        internal IEnumerable<int> PreviousMentions(string key, int index)
        {
            if (index <= DirectScan)
            {
                for (int i = index - 1; i >= 0; --i)
                {
                    if (Journal[i].Kind == Kind.Gap) yield break;
                    if (Mentions(Journal[i], key)) yield return i;
                }
                yield break;
            }
            var lookup = Lookup(index);
            foreach (int i in lookup.Candidates(key, lookup.AfterGap(index), index, true))
                if (Mentions(Journal[i], key)) yield return i;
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
            foreach (int i in PreviousMentions(key, index))
            {
                var receipt = Journal[i];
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
