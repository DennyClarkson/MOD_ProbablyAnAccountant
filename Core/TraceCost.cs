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
            if (!Mentions(e, key)) return null;
            if (StockEvidence.Classified(e) && !StockEvidence.Extra(e))
                return e.Lines.Count == 0 ? 0m : e.Lines[0].Amount;
            if (e.Missing) return null;
            if(e.Kind==Kind.Opening || e.Kind==Kind.Buy || e.Kind==Kind.Sell)
            {
                decimal cost=0;
                foreach(var line in e.Lines)
                {
                    if(line.Item!=key) continue;
                    if(e.Kind!=Kind.Sell)
                    {
                        if(!Stock(line.Debit)) return null;
                        cost+=line.Amount;
                    }
                    else
                    {
                        // Equipment disposals and extras are not COGS.
                        if(line.Debit==A.Other || line.Credit==A.Other || line.Credit==A.Equipment) return null;
                        if(line.Debit==A.Cost && Stock(line.Credit)) cost+=line.Amount;
                    }
                }
                return cost>0 || DetailKeys(e).Contains(key)?cost:(decimal?)null;
            }
            return OtherTrace(index,key,e);
        }

        static bool Stock(A a) => a == A.Goods || a == A.Raw || a == A.Wip || a == A.Energy
            || a == A.Equipment || a == A.Prepaid;
        decimal? OtherTrace(int index,string key,Entry e)
        {
            bool Exact() => DetailKeys(e).Contains(key);
            bool Voucher(string name) => e.Id.StartsWith(name + "#", StringComparison.Ordinal);
            var lines = e.Lines.Where(l => l.Item == key);
            decimal? Known(decimal amount) => amount > 0 || Exact() ? amount : (decimal?)null;
            switch (e.Kind)
            {
                case Kind.Gift:
                    return e.Lines.Count == 0 && Exact() ? 0m : (decimal?)null;
                case Kind.Post:
                    if (Voucher("commissary.open") && key == CommissaryKey && Exact() && e.Lines.Count == 1 &&
                        lines.Any(l => l.Debit == A.Prepaid && l.Credit == A.Capital && l.Flow == Flow.None))
                        return e.Lines[0].Amount;
                    return null;
                case Kind.Move:
                    // One stamp becomes points, or points become one item.
                    // Only the surrendered side is named on the posting line.
                    if (Voucher("commissary.redeem") || Voucher("commissary.buy"))
                    {
                        var sides = DetailKeys(e).ToArray();
                        bool redeem = Voucher("commissary.redeem");
                        if (e.InternalCost.HasValue || sides.Length != 2 || !sides.Contains(key) ||
                            sides[redeem ? 1 : 0] != CommissaryKey || sides[0] == sides[1] ||
                            e.Item.Split(DetailSeparators, StringSplitOptions.None).Length != 2 ||
                            !e.Item.Contains(" → ")) return null;
                        if (e.Lines.Count == 0) return 0m;
                        var line = e.Lines[0];
                        if (e.Lines.Count != 1 || line.Item != sides[0] || line.Flow != Flow.None ||
                            line.Debit != (redeem ? A.Prepaid : A.Goods) ||
                            line.Credit != (redeem ? A.Goods : A.Prepaid)) return null;
                        return line.Amount;
                    }
                    // One material improves one existing body. The same net
                    // addition appears under both keys, including a free part.
                    if ((Voucher("upgrade") || Voucher("upgrade.item")) && Exact() &&
                        e.Item.Split(DetailSeparators, StringSplitOptions.None).Length == 2)
                        return e.InternalCost ?? e.Lines.Where(l => l.Debit == A.Goods || l.Debit == A.Equipment)
                            .Sum(l => l.Amount);
                    if ((e.Id.StartsWith("liquid.move/", StringComparison.Ordinal) ||
                        Voucher("liquid.tap/fill") || Voucher("liquid.tap/mix")) && Exact())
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
                    if ((Voucher("repair.extractor") || Voucher("repair.reactor")) && Exact())
                        return e.Lines.Where(l => l.Debit == A.Expense && l.Credit == A.Raw).Sum(l => l.Amount);
                    var issues = lines.Where(l => Stock(l.Credit) && !Stock(l.Debit)).ToList();
                    if (issues.Count > 0) return issues.Sum(l => l.Amount);
                    // A paid shell can be the sole WIP-to-goods line when
                    // the discarded water and ingredients were all free.
                    if (Voucher("wine.discard") && Exact() && e.Lines.Count == 1
                        && lines.Any(l => l.Debit == A.Goods && l.Credit == A.Wip)) return 0;
                    if (e.Lines.Count == 0 && Exact() && (e.ZeroExit || Voucher("liquid.drain") ||
                        Voucher("fountain.cost") || Voucher("wine.discard") || Voucher("personal.drink"))) return 0;
                    return null;
                default:
                    return null;
            }
        }
    }
}
