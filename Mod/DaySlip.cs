using System;
using static ProbablyAccountant.L;

namespace ProbablyAccountant
{
    internal static partial class Reader
    {
        // A daily seal is a snapshot, never another amount to post. Start
        // from its own recorded opening, including on a restart. Ignore the
        // parent journal's date range and never consult the live inventory.
        static void DaySlip(Entry seal,int index)
        {
            int day=seal.Day;
            if(Book.LastClose(day)?.Next!=index+1) {Text(T("partialWarning"),TWidth,true);return;}
            var period=new Report(Book,day,day);
            void Results()=>Jump(day,1,"overview");
            void Why()=>Navigate("overview",x=>{ x.From=x.To=day; x.Span=1; x.Explain=true; });
            MoneyStrip(new ShopSummary(Book,day,day,period),Results,day);
            Row();
            Compact(T(period.Gap?"slipRestart":period.Provisional?"shopUncertain":
                period.Estimated?"slipEstimate":"daySlipHelp"),648);
            AuditLink(period,1,252);
            End();
            TableStrip();
            ColumnLabel("slipBalance",276);
            ColumnLabel("begin",202,true);
            ColumnLabel("slipNet",202,true);
            ColumnLabel("end",208,true);
            End();
            void Change(string title,decimal start,decimal end,Action open,bool stripe=false)
            {
                string label=T(title);
                string hint=label+"   "+N(start)+"   →   "+N(end)+"\n"+T("slipOpen");
                var line=OpenRow(TWidth,42,open,hint,stripe);
                line.Cell(label+"   ›",276,ink:Paper.Sea,bold:true);
                line.Cell(N(start),202,true);
                line.Cell(Signed(end-start),202,true);
                line.Cell(N(end),208,true,bold:true);
                line.Show();
            }
            Change("aCash",period.Opening[A.Cash],period.Cash,()=>TraceDay(day,A.Cash));
            Change("inv",period.Opening.Inventory,period.Inventory,()=>Focus(StockAccounts,period,stride:1),true);
            Change("aRentDue",-period.Opening[A.RentDue],-period.End[A.RentDue],()=>TraceDay(day,A.RentDue));
            if(period.Opening[A.Debt]!=0 || period.Debt!=0)
                Change("aDebt",-period.Opening[A.Debt],period.Debt,()=>TraceDay(day,A.Debt),true);
            Rule(TWidth,1);
            Row();
            Button(T("slipT"),()=>Jump(day,1,"tDaily",true),220);
            Button(T("overview"),Results,220);
            Button(T("howCash"),Why,228);
            Button(T("statements"),()=>Jump(day,1,"statements"),220);
            End();
            if(index>0 && Book.Journal[index-1].Kind==Kind.Transfer && Book.Journal[index-1].Day==day)
            {
                Row();
                Text(T("slipMonth"),624);
                Button(T("kTransfer")+"  "+VoucherId(index-1),()=>Navigate("voucher",x=>x.Selected=index-1),276);
                End();
            }
            string value=seal.Valuation.HasValue?T("slipPlan")+"   "+N(seal.Valuation.Value):T("slipNoQuote");
            Row();
            Compact(T("slipPolicy",T(seal.Impairment?"on":"off"),T("apUnitpct",AnalysisFormat.Number(seal.Rate*100))),545);
            Button(value+"   ›",()=>Jump(day,1,"valuation"),355);
            End();
        }
    }
}
