using System;
using System.Collections.Generic;

namespace ProbablyAccountant
{
    // A read-only bridge between the working ledger and the last sealed
    // position. Never use today's quote to reconstruct an earlier lease.
    internal sealed class ShopTrace
    {
        internal sealed class Movement
        {
            internal readonly int Index;
            internal readonly decimal Expense, Paid, Due, Outlay, Principal, Interest, Funding, Adjustment;
            internal Movement(int index,decimal due,decimal change,decimal expense=0,decimal paid=0,
                decimal outlay=0,decimal principal=0,decimal interest=0,decimal funding=0)
            {
                Index=index; Due=due; Expense=expense; Paid=paid;
                Adjustment=change-expense+paid;
                Outlay=outlay; Principal=principal; Interest=interest; Funding=funding;
            }
        }

        internal readonly List<Movement> Rows=new List<Movement>();
        internal readonly decimal Opening,Due,Adjustment,Expense,Paid,Property,Debt,Outlay,Principal,Interest,Funding;
        internal readonly bool Gap,Uncertain,PaidToday,GraceToday;
        internal decimal TotalCash=>Paid+Outlay+Principal+Interest;

        internal static bool Relevant(Entry e)
        {
            if(e.Kind==Kind.Transfer || e.Kind==Kind.Seal || e.Kind==Kind.Gap) return false;
            if(e.Kind==Kind.Rent || e.Kind==Kind.RentPayment || e.Kind==Kind.Grace ||
                e.Id.StartsWith("mortgage.",StringComparison.Ordinal)) return true;
            foreach(var line in e.Lines)
                if(line.Delta(A.RentDue)!=0 || line.Delta(A.Shop)!=0 || line.Delta(A.Debt)!=0 ||
                    line.Delta(A.Rent)!=0 || line.Delta(A.Interest)!=0) return true;
            return false;
        }

        // A voucher view stops at that voucher, including on the day the
        // player pays rent and buys the property in two separate operations.
        internal ShopTrace(Book book,int from,int to,int until=int.MaxValue)
        {
            if(from<1 || to<from || to>book.Day) throw new ArgumentOutOfRangeException(nameof(from));
            var prior=book.LastClose(from-1);
            Opening=Due=-(prior?.End[A.RentDue]??0);
            Property=prior?.End[A.Shop]??0;
            Debt=-(prior?.End[A.Debt]??0);
            Gap=from<book.First || book.HasCloseGap(from,Math.Min(to,book.Day-1));
            int limit=Math.Min(book.Journal.Count,until);
            for(int i=prior?.Next??0;i<limit;i++)
            {
                var e=book.Journal[i];
                if(e.Day>to) break;
                if(e.Day<from || e.Day!=book.Day && !book.IsClosed(e.Day)) continue;
                if(e.Kind==Kind.Gap)
                {
                    // A gap reverses the unsealed tail too. Reset from the
                    // last real balance, without inventing a payment.
                    Gap=true;
                    if(Due!=0 || Property!=0 || Debt!=0) Rows.Add(new Movement(i,0,-Due));
                    Adjustment-=Due;
                    Due=Property=Debt=0;
                    continue;
                }
                if(!Relevant(e)) continue;
                Uncertain|=e.Missing || e.Kind==Kind.Issue;
                PaidToday|=e.Day==book.Day && e.Kind==Kind.RentPayment;
                GraceToday|=e.Day==book.Day && e.Kind==Kind.Grace;
                decimal delta=0,charge=0,rent=0,capital=0,repaid=0,fee=0,loan=0;
                foreach(var l in e.Lines)
                {
                    delta-=l.Delta(A.RentDue);
                    Property+=l.Delta(A.Shop);
                    Debt-=l.Delta(A.Debt);
                    if(!Report.ActivityEntry(e)) continue;
                    charge+=l.Delta(A.Rent);
                    decimal cash=-l.Delta(A.Cash);
                    if(l.Delta(A.RentDue)!=0 || l.Delta(A.Rent)!=0) rent+=cash;
                    else if(l.Delta(A.Shop)!=0)
                    {
                        capital+=cash;
                        if(l.Delta(A.Debt)!=0) loan-=l.Delta(A.Debt);
                    }
                    else if(l.Delta(A.Debt)!=0) repaid+=cash;
                    else if(l.Delta(A.Interest)!=0) fee+=cash;
                }
                Due+=delta;
                var move=new Movement(i,Due,delta,charge,rent,capital,repaid,fee,loan);
                Rows.Add(move);
                Expense+=charge; Paid+=rent; Adjustment+=move.Adjustment;
                Outlay+=capital; Funding+=loan; Principal+=repaid; Interest+=fee;
            }
        }
    }
}
