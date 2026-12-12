using System;
using System.Linq;
using static ProbablyAccountant.AnalysisFormat;
using static ProbablyAccountant.L;

namespace ProbablyAccountant
{
    internal static partial class Reader
    {
        static void RatioSource(string metric,bool numerator,A[] accounts)
        {
            if(metric=="cashProfit" && numerator)
            {
                FlowJournal(r,Flow.Operating);
                return;
            }
            string basis=metric=="inventoryDays"?(numerator?"days":"inv"):
                numerator?null:metric=="turnover"?"inv":
                metric=="roa" || metric=="assetTurn"?"assets":metric=="roe"?"owners":null;
            if(basis!=null) { Navigate("evidence",x=>x.Evidence=basis); return; }
            // Trial balances include month-end transfers. Carry the same
            // activity heading as the income statement into ratio drilldowns.
            if(!numerator && (metric=="grossMargin" || metric=="operatingMargin" || metric=="netMargin") ||
                numerator && metric=="assetTurn")
                Focus(accounts,r,"aSales",p=>p.Revenue);
            else if(numerator && metric=="grossMargin") Focus(accounts,r,"gross",p=>p.Gross);
            else if(numerator && metric=="operatingMargin") Focus(accounts,r,"ebit",p=>p.EBIT);
            else if(metric=="netMargin" || metric=="roa" || metric=="roe" || metric=="cashProfit")
                Focus(accounts,r,"net",p=>p.Profit);
            else if(numerator && metric=="turnover") Focus(accounts,r,"aCost",p=>p.Cost);
            else Focus(accounts);
        }

        static void Evidence()
        {
            bool days=v.Evidence=="days", inventory=v.Evidence=="inv";
            var accounts=inventory?StockAccounts:v.Evidence=="assets"?Assets:Rights;
            decimal Read(Totals t)=>inventory?t.Inventory:v.Evidence=="assets"?t.Assets:t.Equity;
            var points=Reconciliation.Daily(Book,r,Read);
            if(days) Text(T("evidenceDays",r.Days,r.Expected),878,true);
            else
            {
                if(r.Days==0 || r.Gap){ Text(T("partialWarning"));return; }
                Row();
                Text(T("evidenceFor",T(v.Evidence),Number(points.Average(x=>x.Mean))),595,true);
                Button(T("trace"),()=>Focus(accounts),268);
                End();
                Text(T("apMean"));
                if(inventory)
                {
                    Row();
                    Text(T("apFormulaturnover"),480);
                    Button(T("aCost")+"   "+Number(r.Cost),()=>Focus(new[]{A.Cost},r,"aCost",p=>p.Cost),253);
                    Figure(r.Turnover.HasValue?T("apUnittimes",Number(r.Turnover.Value)):"—",127,true);
                    End();
                }
            }
            Row();
            Text(T("date"),130,true);
            Text(T("kSeal"),162,true);
            if(!days)
            {
                RightLabel(T("begin"),190,true);RightLabel(T("end"),190,true);
                RightLabel(T("dailyMean"),190,true);
            }
            else Text(T("quality"),350,true);
            End();
            Rule(886,1);
            int stripe=0;
            foreach(var p in Paginate(points))
            {
                int i=p.Index;
                var seal=Book.Journal[i];
                Row();
                if((stripe++&1)!=0) Shade(false);
                Text(T("day",seal.Day),130);
                Button(VoucherId(i),()=>Navigate("voucher",x=>x.Selected=i),162);
                if(days) Text(Status(seal),550);
                else
                {
                    void DailyBalances()=>Navigate("trial",x=>{
                        x.From=x.To=seal.Day;x.Span=1;x.Focus=accounts.Intersect(Accounts).ToArray();
                    });
                    Amount(p.Start,DailyBalances,190);Amount(p.End,DailyBalances,190);
                    Figure(Number(p.Mean),190,true);
                }
                End();
            }
        }
    }
}
