namespace ProbablyAccountant
{
    internal sealed partial class Book
    {
        // Record the repaired body for lookup only. Neither its carrying
        // amount nor its existing allowance changes when serviced.
        internal bool Repair(Part input, Part body)
        {
            if (input?.Account != A.Raw || MaterialTarget(input, body) == null) return false;

            string id = Id(body.Account == A.Equipment ? "repair.reactor" : "repair.extractor");
            Record(id, Kind.Use, Detail(new[] { input }) + " → " + body.Key,
                d => d.Take(input, A.Expense, out _));
            return true;
        }
    }
}
