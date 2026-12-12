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
            if(ids.Contains(RentId) || ids.Contains(GraceId)) return;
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
