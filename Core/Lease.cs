using System;
using System.Linq;

namespace ProbablyAccountant
{
    internal sealed partial class Book
    {
        // A renewable shop week. The old arrears are already earned by the landlord.
        // Multiply before rounding to ensure the seventh day's cumulative total is exact.
        static decimal Earned(decimal quote,int days) => Round(Math.Max(0,quote)*days/Period.Week);
        string RentId => "rent/"+Day;
        string GraceId => "rent.grace/"+Day;
        // Only repair a recognisable old import on the current day. A paid
        // instalment with no allocation is unresolved, never a new opening.
        internal void ReviewMortgage(decimal borrowed, decimal down, decimal remaining, bool missingDown, bool missingTerm)
        {
            if (remaining <= 0 || down <= 0) return;
            decimal shop = Balance(A.Shop), debt = -Balance(A.Debt);
            bool fixShop = missingDown && shop == borrowed;
            bool fixDebt = missingTerm && debt == 0;
            if ((!fixShop && !fixDebt) || (!fixShop && shop != borrowed+down) ||
                (!fixDebt && debt != remaining)) return;
            bool opened = false, terms = false;
            for (int i=Journal.Count-1;i>=0;--i)
            {
                var e=Journal[i];
                if (e.Kind==Kind.Gap) break;
                if (e.Id.StartsWith("mortgage.schedule#",StringComparison.Ordinal)) return;
                if (e.Id.StartsWith("mortgage.terms#",StringComparison.Ordinal)) terms=true;
                foreach(var line in e.Lines)
                {
                    if (line.Delta(A.Shop)==0) continue;
                    if (opened || e.Kind!=Kind.Opening || line.Credit!=A.Capital || line.Delta(A.Shop)!=shop) return;
                    opened=true;
                }
            }
            if (!opened || fixDebt && !terms) return;
            Record("mortgage.review/"+Day,Kind.Post,"",d=>{
                if(fixShop) d.Pair(A.Shop,A.Capital,down);
                if(fixDebt) d.Pair(A.Capital,A.Debt,remaining);
            });
        }
        public void LeaseOpening(decimal quote,decimal arrears)
        {
            if(Entries(Day,Day).Any(e=>e.Kind==Kind.Opening &&
                e.Id.StartsWith("opening.rent#",StringComparison.Ordinal))) return;
            decimal due=arrears+Earned(quote,(Day-1)%Period.Week);
            if(due>0) Record(Id("opening.rent"),Kind.Opening,"",d=>{
                d.E.Estimated=(Day-1)%Period.Week!=0;
                d.Pair(A.Capital,A.RentDue,due);
            });
        }
        public void LeaseClose(bool renting,decimal quote,decimal arrears)
        {
            // A grace promise can be followed by a purchase that ends the
            // lease on the same day. Do not defer its release to a new week.
            if(ids.Contains(RentId) || renting && ids.Contains(GraceId)) return;
            decimal due=renting?arrears+Earned(quote,1+(Day-1)%Period.Week):0;
            if(!renting && Balance(A.RentDue)==0) return;
            Record("rent.use/"+Day,Kind.Rent,"",d=>{
                d.E.Estimated=renting && Day%Period.Week!=0;
                d.Pair(A.Rent,A.RentDue,due+Balance(A.RentDue));
            });
        }
        public void RentGrace(decimal carried)
        {
            if(ids.Contains(RentId)) return;
            Record(GraceId,Kind.Grace,"",d=>d.Pair(A.Rent,A.RentDue,carried+Balance(A.RentDue)));
        }
        public void RentPayment(decimal paid) =>
            Record(RentId,Kind.RentPayment,"",d=>{
                if(paid<0) throw new ArgumentException();
                d.Pair(A.Rent,A.RentDue,paid+Balance(A.RentDue));
                d.Pair(A.RentDue,A.Cash,paid,Flow.Operating);
            });
    }
}
