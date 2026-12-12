using System;
using System.Linq;

namespace ProbablyAccountant
{
    internal sealed partial class Book
    {
        // The same cost can be visible at several stages. This is a per-event
        // observation for the exact lot, never a summable cost column.
        internal decimal? TraceCost(int index, string key)
        {
            if (string.IsNullOrEmpty(key) || index < 0 || index >= Journal.Count) return null;
            var e = Journal[index];
            if (e.Missing || !Mentions(e, key)) return null;
            bool Stock(A a) => a == A.Goods || a == A.Raw || a == A.Wip || a == A.Energy
                || a == A.Equipment || a == A.Prepaid;
            bool Exact() => DetailKeys(e).Contains(key);
            bool Voucher(string name) => e.Id.StartsWith(name + "#", StringComparison.Ordinal);
            var lines = e.Lines.Where(l => l.Item == key);
            decimal? Known(decimal amount) => amount > 0 || Exact() ? amount : (decimal?)null;
            switch (e.Kind)
            {
                case Kind.Gift:
                    return e.Lines.Count == 0 && Exact() ? 0m : (decimal?)null;
                case Kind.Opening:
                case Kind.Buy:
                    if (e.Lines.Any(l => l.Item == key && !Stock(l.Debit))) return null;
                    return Known(lines.Sum(l => l.Amount));
                case Kind.Sell:
                    // Equipment disposals use Other and can include unpaid
                    // recycler work under another key. Do not call that COGS.
                    if (lines.Any(l => l.Debit == A.Other || l.Credit == A.Other || l.Credit == A.Equipment))
                        return null;
                    return Known(lines.Where(l => l.Debit == A.Cost && Stock(l.Credit)).Sum(l => l.Amount));
                case Kind.Move:
                    if (e.Id.StartsWith("liquid.move/", StringComparison.Ordinal) && Exact())
                        return e.InternalCost;
                    if (Voucher("wine.water") && e.Item.Split(DetailSeparators, StringSplitOptions.None).Length == 2
                        && Exact()) return TransferCost(index);
                    return null;
                case Kind.Start:
                    if (e.Item.StartsWith(key + " ← ", StringComparison.Ordinal)
                        || Voucher("wine.start") && e.Item.EndsWith(" → " + key, StringComparison.Ordinal))
                        return e.Lines.Where(l => l.Debit == A.Wip).Sum(l => l.Amount)
                            + e.InternalCost.GetValueOrDefault();
                    if (e.InternalCost.HasValue) return null;
                    return Known(lines.Where(l => l.Debit == A.Wip).Sum(l => l.Amount));
                case Kind.Finish:
                    if (e.InternalCost.HasValue) return null;
                    // The job releases its total. Individual products show only
                    // their allocated share. A wine bottle is also its own job.
                    if (e.Item.StartsWith(key + " → ", StringComparison.Ordinal))
                        return e.Lines.Where(l => l.Credit == A.Wip).Sum(l => l.Amount);
                    return Known(lines.Where(l => l.Credit == A.Wip && Stock(l.Debit)).Sum(l => l.Amount));
                case Kind.Use:
                    var issues = lines.Where(l => Stock(l.Credit) && !Stock(l.Debit)).ToList();
                    if (issues.Count > 0) return issues.Sum(l => l.Amount);
                    if (e.Lines.Count == 0 && Exact() && (Voucher("afterhours.abandon") ||
                        Voucher("story.serpico.food") || Voucher("front.clear"))) return 0;
                    return null;
                default:
                    return null;
            }
        }
    }
}
