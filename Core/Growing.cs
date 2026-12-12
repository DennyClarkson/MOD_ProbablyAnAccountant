using System;

namespace ProbablyAccountant
{
    internal sealed partial class Book
    {
        // The container stays in stock, even at zero volume. Carry the game's
        // progress as the WIP quantity so a stale batch cannot silently resume.
        internal void GrowInput(string job, int progress, Part seed, string water, decimal fraction, bool partial)
        {
            string detail = (seed == null ? "" : Detail(new[] { seed })) +
                (water == null ? "" : (seed == null ? "" : " · ") + water);
            Record(Id("harvest.start"), Kind.Start, job + (detail == "" ? "" : " ← " + detail), d =>
            {
                d.E.Missing = partial;
                decimal net = seed == null ? 0 : d.Take(seed, A.Wip, out _);
                if (water != null)
                {
                    var bottle = d.Get(water);
                    if (bottle == null || bottle.Qty != 1 || (bottle.Account != A.Goods && bottle.Account != A.Raw)
                        || fraction <= 0 || fraction > 1)
                        d.E.Missing = true;
                    else
                    {
                        decimal cost = Math.Min(bottle.Cost, Round(bottle.Cost * fraction));
                        decimal reserve = Math.Max(cost - bottle.Net,
                            Math.Min(Math.Min(bottle.Reserve, cost), Round(bottle.Reserve * fraction)));
                        bottle.Cost -= cost;
                        bottle.Reserve -= reserve;
                        bottle.Estimated = d.E.Estimated = true;
                        d.E.Missing |= bottle.Missing;
                        net += cost - reserve;
                        d.Pair(A.Wip, bottle.Account, cost - reserve, Flow.None, water);
                    }
                }
                var work = d.Get(job);
                if (work == null) d.Add(new Part(job, job, progress, 1, A.Wip), net);
                else
                {
                    if (progress <= 0 || work.Account != A.Wip) throw new ArgumentException("Invalid growing batch");
                    work.Qty = progress;
                    work.Cost += net;
                    work.Estimated |= d.E.Estimated;
                    work.Missing |= d.E.Missing;
                }
            });
        }
    }
}
