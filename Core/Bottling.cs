using System;
using System.Linq;

namespace ProbablyAccountant
{
    internal sealed partial class Book
    {
        // The start voucher moves the bottle and its water together. Trace
        // back through this batch's fills to the independent bottle receipt.
        // Never cross a gap, an older batch or an unexplained change of basis.
        decimal? BottleBasis(Part bottle)
        {
            string into = " → " + bottle.Key;
            string unit = Detail(new[] { bottle });
            bool foundStart = false, emptied = false;
            decimal released = 0;
            for (int i = Journal.Count - 1; i >= 0; i--)
            {
                var e = Journal[i];
                if (e.Kind == Kind.Gap) break;
                if (e.Kind == Kind.Issue || e.Kind == Kind.Seal) continue;
                bool target = e.Item.EndsWith(into, StringComparison.Ordinal);
                if (!target && !Mentions(e, bottle.Key)) continue;
                if (!foundStart)
                {
                    if (!target || e.Kind != Kind.Start || !e.Id.StartsWith("wine.start#", StringComparison.Ordinal))
                        break;
                    var contents = ContentsCost(bottle.Key, i, out var sinceRevaluation);
                    // Only amounts added after the last revaluation can
                    // safely be deducted in full from the net WIP charge.
                    if (contents.HasValue && (!sinceRevaluation.HasValue || sinceRevaluation == contents))
                    {
                        decimal combined = e.Lines.Where(l => l.Item == bottle.Key && l.Debit == A.Wip &&
                            l.Credit == A.Goods).Sum(l => l.Amount);
                        if (contents.Value >= 0 && contents.Value <= combined) return combined - contents.Value;
                    }
                    foundStart = true;
                    continue;
                }
                if (!emptied && target && e.Kind == Kind.Move && e.Id.StartsWith("wine.water#", StringComparison.Ordinal))
                    continue;
                var lines = e.Lines.Where(l => l.Item == bottle.Key).ToArray();
                decimal change = lines.Sum(l => l.Delta(A.Goods));
                bool discard = e.Kind == Kind.Use && e.Id.StartsWith("wine.discard#", StringComparison.Ordinal);
                bool repair = e.Kind == Kind.Move && e.Id.StartsWith("wine.check#", StringComparison.Ordinal);
                if ((discard || repair) && !emptied && e.Item == unit &&
                    lines.Any(l => l.Debit == A.Goods && l.Credit == A.Wip)) return change;
                if (e.Missing) break;
                // A finished bottle can be emptied and used again. Its net
                // is the prior receipt less the known drink or discard.
                if (!emptied && e.Item == unit && (discard || e.Kind == Kind.Use &&
                    e.Id.StartsWith("personal.drink#", StringComparison.Ordinal)))
                {
                    emptied = true;
                    released = -change;
                    continue;
                }
                if (e.Kind != Kind.Buy && e.Kind != Kind.Opening && e.Kind != Kind.Gift
                    && !(emptied && e.Kind == Kind.Finish)) break;
                if (lines.Length == 0 && (e.Item == unit || e.Item.EndsWith(" → " + unit, StringComparison.Ordinal)))
                    return -released;
                if (lines.Length != 1 || lines[0].Debit != A.Goods) break;
                return change - released;
            }
            return null;
        }

        // A real drain proves a loss. A stale WIP lot with an idle bottle
        // only proves a mismatch, so its unexplained difference is suspense.
        internal bool ReleaseBottle(string id, Part returned, bool discarded, bool finished = false)
        {
            if (ids.Contains(id)) return true;
            if (returned == null || returned.Qty != 1 || returned.Account != A.Goods
                || !returned.Key.StartsWith("item/", StringComparison.Ordinal)
                || !Lots.TryGetValue(returned.Key, out var prior) || prior.Account != A.Wip
                || prior.Type != returned.Type || prior.Qty != 1 || (discarded && finished)) return false;
            decimal? basis = finished ? prior.Net : prior.Shell?.Net ?? BottleBasis(returned);
            if (basis < 0 || basis > prior.Net) basis = null;
            bool unpriced = !basis.HasValue && returned.Weight <= 0;
            decimal kept = basis ?? Math.Min(prior.Net, Math.Max(0, Round(returned.Weight)));
            Record(id, discarded ? Kind.Use : Kind.Move, Detail(new[] { returned }), d =>
            {
                decimal total = d.Take(returned, A.Goods, out _);
                d.E.Estimated |= !basis.HasValue && !unpriced;
                d.E.Missing |= unpriced || finished;
                d.Add(returned, kept);
                d.Pair(discarded && !unpriced ? A.Loss : A.Suspense, A.Goods,
                    total - kept, Flow.None, returned.Key);
                d.E.Missing |= !discarded;
            });
            return true;
        }

        // Physical work in progress keeps the bottle's key. Any sale, return
        // or loss before completion must still find the same single unit.
        internal bool BottleInputs(string id, Part bottle, Part[] inputs, bool start, bool incomplete = false,
            bool emptyBottle = false)
        {
            if (ids.Contains(id)) return true;
            if (bottle == null || inputs == null || bottle.Qty != 1 || bottle.Account != A.Goods
                || !bottle.Key.StartsWith("item/", StringComparison.Ordinal)
                || !Lots.TryGetValue(bottle.Key, out var existing) || existing.Qty != 1
                || existing.Type != bottle.Type || existing.Account != A.Goods
                || inputs.Any(p => p == null || p.Key == bottle.Key || p.Qty <= 0
                    || (p.Account != A.Goods && p.Account != A.Raw))) return false;
            Record(id, start ? Kind.Start : Kind.Move, Detail(inputs) + " → " + bottle.Key, d =>
            {
                d.E.Missing = incomplete;
                decimal additions = 0;
                foreach (var part in inputs)
                    additions += d.Take(part, start ? A.Wip : A.Goods, out _);
                if (start)
                {
                    decimal body = d.Take(bottle, A.Wip, out _);
                    var work = d.Add(new Part(bottle.Key, bottle.Type, 1, 0, A.Wip), body + additions);
                    // A start releases net to WIP. Retain just the shell's
                    // net share in case this batch is drained before finish.
                    var shell = existing.Shell ?? ShellBasis(bottle.Key, 0, 0, out _);
                    if (shell.HasValue)
                        work.Shell = new BottleCost(shell.Value.Net, 0);
                }
                else
                {
                    var lot = d.Get(bottle.Key);
                    if (emptyBottle)
                    {
                        lot.Shell = new BottleCost(lot.Cost, lot.Reserve);
                        EmptyShell(bottle.Key, lot);
                    }
                    lot.Cost += additions;
                    lot.Missing |= d.E.Missing;
                    lot.Estimated |= d.E.Estimated;
                    d.E.Missing = lot.Missing;
                    d.E.Estimated = lot.Estimated;
                }
            });
            return true;
        }
    }
}
