using System;
using System.Linq;

namespace ProbablyAccountant
{
    internal sealed partial class Book
    {
        // Night converters share one settled invoice. Reclassify only the
        // matched slice, never the fixed power service or a second cash leg.
        internal bool AssignConverter(string job, Entry invoice, int row, decimal? amount, bool split)
        {
            if (invoice == null || invoice.Day != Day || invoice.Kind != Kind.Power ||
                invoice.Id != "service/" + Day + "/CURRENT_CONVERTER_SERVICE" ||
                invoice.Lines.Count != 1 || ids.Contains("reverse/" + invoice.Id) ||
                !Entries(Day, Day).Contains(invoice) || string.IsNullOrEmpty(job) ||
                !Lots.TryGetValue(job, out var work) || work.Account != A.Wip) return false;
            var payment = invoice.Lines[0];
            if (payment.Debit != A.Expense || payment.Credit != A.Cash ||
                payment.Flow != Flow.Operating || payment.Amount <= 0) return false;
            if (!amount.HasValue)
            {
                Record(Id("power.unmatched"), Kind.Issue, job, d =>
                    d.Get(job).Missing = d.E.Missing = true);
                return false;
            }
            string prefix = "power.batch/" + invoice.Id + "/";
            string id = prefix + row;
            if (row < 0 || amount <= 0 || ids.Contains(id)) return false;
            decimal used = Entries(Day, Day).Where(e => e.Id.StartsWith(prefix, StringComparison.Ordinal))
                .SelectMany(e => e.Lines).Sum(l => l.Amount);
            if (amount > payment.Amount - used) return false;
            Record(id, Kind.Move, job, d =>
            {
                var lot = d.Get(job);
                lot.Cost += amount.Value;
                lot.Estimated |= d.E.Estimated = split;
                d.Pair(A.Wip, A.Expense, amount.Value, Flow.None, job);
            });
            return true;
        }
    }
}
