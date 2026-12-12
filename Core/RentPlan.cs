using System;

namespace ProbablyAccountant
{
    // A live what-if calculation. Quotes never enter the journal or a seal.
    // Rent is collected during trading, before that day's service bill.
    internal sealed class RentPlan
    {
        internal readonly int Day, Days;
        internal readonly decimal Quote, Cash;
        internal readonly decimal? LastBill;
        internal int DueDay=>Day+Days;
        internal decimal AfterRent=>Cash-Quote;
        internal decimal? AtPayment=>Days==0?AfterRent:AfterRent-Days*LastBill;
        internal decimal? AfterNight=>AfterRent-(Days+1)*LastBill;

        RentPlan(Book book,int days,decimal quote,decimal? bill)
        {
            Day=book.Day;
            Days=days;
            Quote=quote;
            Cash=book.Cash;
            LastBill=bill;
        }

        internal static RentPlan Read(Book book,int day,decimal cash,int days,decimal quote)
        {
            if(book==null || day!=book.Day || cash!=book.Cash || quote<=0 || days<0 ||
                days>=Period.Week || day>int.MaxValue-days) return null;
            foreach(var e in book.Entries(day,day))
                if(e.Kind==Kind.RentPayment || e.Kind==Kind.Grace || e.Kind==Kind.Gap ||
                   e.Id.StartsWith("service/",StringComparison.Ordinal)) return null;
            return new RentPlan(book,days,quote,LastNight(book,day-1));
        }

        static decimal? LastNight(Book book,int day)
        {
            if(!book.IsClosed(day)) return null;
            decimal bill=0;
            string prefix="service/"+day+"/";
            // Only actual cash invoices. Costs later assigned to production,
            // purchases, rent and daytime meter payments aren't another bill.
            foreach(var e in book.Entries(day,day))
            {
                if(e.Kind==Kind.Gap || e.Kind==Kind.Adjust || e.Kind==Kind.Reversal &&
                    e.Item.StartsWith(prefix,StringComparison.Ordinal)) return null;
                if(!e.Id.StartsWith(prefix,StringComparison.Ordinal)) continue;
                if(e.Missing || e.Estimated || e.Kind!=Kind.Post && e.Kind!=Kind.Power ||
                    e.Lines.Count!=1) return null;
                var l=e.Lines[0];
                if(l.Debit!=A.Expense || l.Credit!=A.Cash || l.Flow!=Flow.Operating || l.Amount<=0)
                    return null;
                bill+=l.Amount;
            }
            return bill>0?bill:(decimal?)null;
        }
    }
}
