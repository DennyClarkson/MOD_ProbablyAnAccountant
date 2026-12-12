using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace ProbablyAccountant
{
    internal sealed partial class Book
    {
        // The single receivables account also contains vending proceeds. Only
        // source-tagged principal belongs outside the operating DCF forecast.
        internal void OpenGeorgioLoan(decimal remaining)
        {
            if (remaining <= 0) return;
            Record("Georgio.opening/" + Day.ToString(CultureInfo.InvariantCulture), Kind.Opening, "", d =>
                d.Pair(A.Receivable, A.Capital, remaining));
        }

        // RunStats has already added each payment by the time its postfix runs.
        // Its cumulative counter identifies repeated notifications across saves.
        internal void AdvanceGeorgioLoan(int amount, int lent)
        {
            if (amount <= 0) return;
            string id = "Georgio.loan/" + lent.ToString(CultureInfo.InvariantCulture);
            if (lent < amount) { Issue(id); return; }
            Post(id, A.Receivable, A.Cash, amount, Flow.Investing);
        }

        internal void CollectGeorgioLoan(int amount, int lent, int paid)
        {
            if (amount <= 0) return;
            string suffix = "/" + paid.ToString(CultureInfo.InvariantCulture);
            string principalId = "Georgio.principal" + suffix, returnId = "Georgio.return" + suffix;
            if (ids.Contains(principalId) || ids.Contains(returnId)) return;
            if (lent < 0 || paid < amount) { Issue(principalId); return; }
            decimal principal = Math.Min(amount, Math.Max(0, lent - (paid - amount)));
            if (principal > 0)
            {
                // A confirmed repayment can settle an old unlabelled opening
                // balance. Never reclassify an observed vending sale as a loan.
                decimal available = Math.Min(GeorgioPrincipal(Day, true), Math.Max(0, Balance(A.Receivable)));
                decimal matched = Math.Min(principal, available);
                Record(principalId, Kind.Post, "", d =>
                {
                    d.Pair(A.Cash, A.Receivable, matched, Flow.Investing);
                    d.Pair(A.Cash, A.Suspense, principal - matched, Flow.Investing);
                });
            }
            if (amount > principal) Post(returnId, A.Cash, A.Other, amount - principal, Flow.Investing);
        }

        // A vending balance alone can trigger a principal lookup at every close.
        // Keep references in voucher order, including the reset at each gap.
        readonly List<Entry> georgioEntries = new List<Entry>();
        void IndexGeorgio(Entry e)
        {
            if (e.Kind == Kind.Gap ||
                e.Kind == Kind.Opening && e.Lines.Any(l => l.Debit == A.Receivable && l.Credit == A.Capital) ||
                e.Kind == Kind.Post && e.Id.StartsWith("Georgio.", StringComparison.Ordinal) &&
                e.Lines.Any(l => l.Flow == Flow.Investing && (l.Debit == A.Receivable || l.Credit == A.Receivable)))
                georgioEntries.Add(e);
        }

        // Older loans used "#<voucher>" instead of "/<counter>". Generic
        // opening balances are ambiguous and never increase a valuation.
        internal decimal GeorgioPrincipal(int through, bool settleOpening = false)
        {
            decimal principal = 0;
            foreach (var e in georgioEntries)
            {
                if (e.Day > through) break;
                if (e.Kind == Kind.Gap) { principal = 0; continue; }
                if (e.Kind == Kind.Opening)
                {
                    if (!e.Id.StartsWith("Georgio.opening/", StringComparison.Ordinal))
                    {
                        // From model 3 onward a generic import can only be a
                        // till, so it cannot back even a confirmed repayment.
                        if (!settleOpening || !IsClosed(e.Day) || LastClose(e.Day).Seal.Model >= 3) continue;
                    }
                    foreach (var l in e.Lines)
                        if (l.Debit == A.Receivable && l.Credit == A.Capital) principal += l.Amount;
                    continue;
                }
                foreach (var l in e.Lines)
                {
                    if (l.Flow != Flow.Investing) continue;
                    if (l.Debit == A.Receivable && l.Credit == A.Cash &&
                        (e.Id.StartsWith("Georgio.loan/", StringComparison.Ordinal) ||
                        e.Id.StartsWith("Georgio.loan#", StringComparison.Ordinal))) principal += l.Amount;
                    if (l.Debit == A.Cash && l.Credit == A.Receivable &&
                        (e.Id.StartsWith("Georgio.principal/", StringComparison.Ordinal) ||
                        e.Id.StartsWith("Georgio.principal#", StringComparison.Ordinal)))
                        principal = Math.Max(0, principal - l.Amount);
                }
            }
            return principal;
        }
    }
}
