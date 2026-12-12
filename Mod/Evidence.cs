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
            if(r.Days==0) { Text(T("apWhynoDays")); return; }
            var basis=v.Evidence;
            bool days=basis=="days", inventory=basis=="inv", assets=basis=="assets";
            var accounts=inventory?StockAccounts:assets?Assets:Rights;
            decimal Read(Totals t)=>days?t[A.Cash]:inventory?t.Inventory:assets?t.Assets:t.Equity;
            var points=Reconciliation.Daily(Book,r,Read);
            if(days) Text(T("evidenceDays",r.Days,r.To-r.RecordedFrom+1),TWidth,true);
            else
            {
                if(!r.Observed){ Text(T("partialWarning"));return; }
                decimal average=inventory?r.MeanInventory:assets?r.MeanAssets:r.MeanEquity;
                Row();
                Compact(T("evidenceFor",T(basis),Number(average)),628,true);
                Button(T("basisAccounts"),()=>Focus(accounts),272);
                End();
                Text(T("basisMean"),TWidth);
                if(inventory)
                {
                    Row();
                    Compact(T("apFormulaturnover"),436);
                    Button(T("aCost")+"   "+Number(r.Cost),()=>ProfitJournal(r,"aCost",new[]{A.Cost}),248);
                    Figure(r.Turnover.HasValue?T("apUnittimes",Number(r.Turnover.Value)):"—",210,true);
                    End();
                }
            }
            void Header()
            {
                TableStrip();
                ColumnLabel("date",129);
                ColumnLabel("kSeal",163);
                if(days)
                {
                    ColumnLabel("quality",196);
                    ColumnLabel("cashActivity",196,true);
                    ColumnLabel("cashEnd",198,true);
                }
                else
                {
                    ColumnLabel("begin",196,true);
                    ColumnLabel("end",196,true);
                    ColumnLabel("dailyMean",198,true);
                }
                End();
            }
            void Show(int slot,int index,RecordRow[] slots)
            {
                if(index<0) { ListRow(ref slots[slot],TWidth,null,"",false).Show(); return; }
                var point=points[index];
                int i=point.Index;
                var seal=Book.Journal[i];
                void Voucher()=>Navigate("voucher",x=>x.Selected=i);
                void Open()
                {
                    if(days) { Voucher();return; }
                    Navigate("trial",x=>{
                        x.From=x.To=seal.Day; x.Span=1;
                        x.Focus=accounts.Intersect(Accounts).ToArray();
                    });
                }
                string date=T("day",seal.Day), id=VoucherId(i);
                string hint=date+"    "+id+"\n"+(days?T("basisCloseHint"):T("basisMath",
                    Number(point.Start),Number(point.End),Number(point.Mean)));
                var row=ListRow(ref slots[slot],TWidth,Open,hint,(slot&1)!=0);
                row.Cell(date,129);
                if(!days) row.Target(163,Voucher);
                row.Cell(id+"   ›",163,ink:Paper.Sea,bold:true);
                if(days)
                {
                    row.Cell(seal.Missing || seal.Estimated?Status(seal):T("closedShort"),196,
                        ink:seal.Missing?Paper.Rust:Paper.Secondary);
                    row.Cell(Signed(point.End-point.Start),196,true);
                    row.Cell(N(point.End),198,true,bold:true);
                }
                else
                {
                    row.Cell(Number(point.Start),196,true);
                    row.Cell(Number(point.End),196,true);
                    row.Cell(Number(point.Mean),198,true,bold:true);
                }
                row.Show();
            }
            ListPage(points.Count,Header,Show);
        }
    }
}
