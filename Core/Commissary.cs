using System.Linq;

namespace ProbablyAccountant
{
    internal sealed partial class Book
    {
        // Qty is spendable points. Only the net cost of surrendered stamps
        // goes into the prepaid balance. A free stamp can add points at zero.
        internal const string CommissaryKey = "prepaid/commissary";
        internal static Part CommissaryPoints(decimal qty) =>
            new Part(CommissaryKey, "food_stamp", qty, 0, A.Prepaid);

        internal decimal CommissaryBalance =>
            Lots.TryGetValue(CommissaryKey, out var lot) ? lot.Qty : 0;

        internal void OpenCommissary(int points, bool resume)
        {
            if (points > 0 && !Lots.ContainsKey(CommissaryKey) && Balance(A.Prepaid) == 0 &&
                (!resume || !Journal.Any(e => Mentions(e, CommissaryKey))))
            {
                // First coverage of a pre-existing balance. On upgrade admit
                // capital today without changing a previous close or opening.
                Receive(Id("commissary.open"), resume ? Kind.Post : Kind.Opening,
                    CommissaryPoints(points), points * 0.75m, true);
                return;
            }
            ReviewCommissary(points);
        }

        internal void ReviewCommissary(int points)
        {
            if (points < 0)
            {
                Issue("commissary.mismatch/" + Day, CommissaryKey);
                return;
            }
            decimal delta = points - CommissaryBalance;
            if (delta > 0)
                Adjust(Id("commissary.in"), CommissaryPoints(delta), null);
            else if (delta < 0)
            {
                var debit = CommissaryPoints(-delta);
                Record(Id("commissary.out"), Kind.Adjust, Detail(new[] { debit }), d =>
                {
                    d.E.Missing = true; // Even a free credit can go missing.
                    d.Take(debit, A.Suspense, out _);
                });
            }
        }
    }
}
