using System;

namespace ProbablyAccountant
{
    // A quote is a what-if scenario, not evidence for a journal line. Capture
    // one set of values for the header, detail, tooltip and CSV description.
    internal sealed class NightBudget
    {
        internal readonly int Day;
        internal readonly decimal Cash;
        internal readonly decimal? LastBill, Quote;
        internal readonly bool NoServicePayment;
        internal readonly int Settlement;
        internal bool Settled=>Settlement>=0;
        internal decimal? Rate=>Quote??LastBill;
        internal decimal? AfterServices=>Cash-Rate;

        NightBudget(Book book,int settlement,decimal? quote)
        {
            Day=book.Day;
            Cash=book.Cash;
            var previous=LastNight(book,Day-1);
            // A closed night with no service payment does not establish
            // tonight's price. Only a live selection can quote zero.
            NoServicePayment=previous==0;
            LastBill=NoServicePayment?null:previous;
            Quote=quote;
            Settlement=settlement;
        }

        internal static NightBudget Read(Book book,int day,decimal cash,decimal? quote=null)
        {
            if(book==null || day!=book.Day || cash!=book.Cash || quote<0 || quote>int.MaxValue) return null;
            int settlement=-1;
            for(int i=book.FirstIndex(day);i<book.Journal.Count;i++)
            {
                var e=book.Journal[i];
                if(e.Day!=day) break;
                if(e.Kind==Kind.Gap || e.Id.StartsWith("service/",StringComparison.Ordinal)) return null;
                if(e.Kind==Kind.RentPayment || e.Kind==Kind.Grace) settlement=i;
            }
            return new NightBudget(book,settlement,quote);
        }

        internal RentPlan Rent(int days,decimal rent)
        {
            if(Settled || rent<=0 || days<0 || days>=Period.Week || Day>int.MaxValue-days) return null;
            return new RentPlan(this,days,rent);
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
            return bill;
        }
    }

    // Rent is collected during trading, before the service bill that night.
    // Use the same basket for each projected night and label the assumption.
    internal sealed class RentPlan
    {
        internal readonly NightBudget Night;
        internal readonly int Days;
        internal readonly decimal Quote;
        internal int Day=>Night.Day;
        internal decimal Cash=>Night.Cash;
        internal int DueDay=>Day+Days;
        internal decimal AfterRent=>Cash-Quote;
        internal decimal Covered=>Cash<=0?0:Cash>=Quote?1:Cash/Quote;
        // Only a payment due today can precede tonight's service charge.
        // Later visits belong to the multi-night estimate, never to today's cash.
        internal decimal? Tonight=>Days==0?AfterNight:Night.AfterServices;
        internal decimal? AtPayment=>Days==0?AfterRent:AfterRent-Days*Night.Rate;
        internal decimal? AfterNight=>AfterRent-(Days+1)*Night.Rate;

        internal RentPlan(NightBudget night,int days,decimal quote)
        {
            Night=night;
            Days=days;
            Quote=quote;
        }
    }
}
