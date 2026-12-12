using System;

namespace ProbablyAccountant
{
    internal sealed partial class ReportExport
    {
        void Statements(Row row)
        {
            // On a fresh week the reader can still show the last sealed
            // position. Do not present zero activity for an empty interval.
            bool positionOnly=PositionOnly;
            void Value(string sheet,string key,Func<Report,decimal> amount)
            {
                decimal? now=current.Days>0 || positionOnly && sheet=="position"?amount(current):null;
                decimal? before=prior==null?null:amount(prior);
                row(T(sheet),T(key),now,before,comparison==Comparison.Ready || comparison==Comparison.Unverified?
                    ChartPage.Difference(now,before):null,CompareStatus(),
                    positionOnly && sheet=="position"?PositionStatus():Quality(current),prior==null?null:Quality(prior));
            }
            Value("profit","aSales",p=>p.Revenue);
            Value("profit","aCost",p=>p.Cost);
            Value("profit","gross",p=>p.Gross);
            foreach(var a in new[]{A.Expense,A.Rent,A.Depreciation,A.Loss})
                Value("profit","a"+a,p=>p.Activity[a]);
            Value("profit","expenses",p=>p.Expenses);
            Value("profit","ebit",p=>p.EBIT);
            Value("profit","aInterest",p=>p.Interest);
            Value("profit","aOther",p=>-p.Activity[A.Other]);
            Value("profit","net",p=>p.Profit);

            foreach(var a in new[]{A.Cash,A.Receivable,A.Prepaid,A.Raw,A.Wip,A.Goods,A.Energy})
                Value("position","a"+a,p=>p.End[a]);
            Value("position","inv",p=>p.Inventory);
            Value("position","xCurrentAssets",p=>p.End.Current);
            foreach(var a in new[]{A.Equipment,A.Shop,A.Accum}) Value("position","a"+a,p=>p.End[a]);
            Value("position","fixed",p=>p.End[A.Equipment]+p.End[A.Accum]);
            Value("position","assets",p=>p.Assets);
            Value("position","aPayable",p=>-p.End[A.Payable]);
            Value("position","aRentDue",p=>-p.End[A.RentDue]);
            Value("position","xCurrentDue",p=>p.End.Due);
            Value("position","aDebt",p=>p.Debt);
            Value("position","liabilities",p=>p.Liabilities);
            foreach(var a in new[]{A.Capital,A.Draw,A.Retained}) Value("position","a"+a,p=>-p.End[a]);
            Value("position","unclosed",p=>p.End.Earnings);
            Value("position","owners",p=>p.Equity);
            Value("position","xUnassigned",p=>-p.End[A.Suspense]);
            Value("position","positionCheck",p=>p.PositionCheck);

            Value("flow","cashOpen",p=>p.Opening[A.Cash]);
            Value("flow","opIn",p=>p.Moves.Operating.Received);
            Value("flow","opOut",p=>-p.Moves.Operating.Paid);
            Value("flow","fOperating",p=>p.Operating);
            Value("flow","invIn",p=>p.Moves.Investing.Received);
            Value("flow","invOut",p=>-p.Moves.Investing.Paid);
            Value("flow","fInvesting",p=>p.Investing);
            Value("flow","finIn",p=>p.Moves.Financing.Received);
            Value("flow","finOut",p=>-p.Moves.Financing.Paid);
            Value("flow","fFinancing",p=>p.Financing);
            Value("flow","fUnclassified",p=>p.Unknown);
            Value("flow","restartCash",p=>p.GapCash);
            Value("flow","change",p=>p.Cash-p.Opening[A.Cash]);
            Value("flow","cashEnd",p=>p.Cash);
            Value("flow","discrepancy",p=>p.CashCheck);

            Value("equity","restartEquity",p=>p.GapEquity);
            Value("equity","equityCheck",p=>p.EquityCheck);
            Value("equity","ebit",p=>p.EBIT);
            Value("equity","operatingOther",p=>p.OperatingOther);
            Value("equity","noncash",p=>p.NonCash);
            Value("equity","working",p=>-p.WorkingChange);
            Value("equity","xStockDifference",p=>p.StockDifference);
            Value("equity","paidInterest",p=>-p.Interest);
            Value("equity","fOperating",p=>p.Operating);
            Value("equity","addInterest",p=>p.Interest);
            Value("equity","capex",p=>-p.Capex);
            Value("equity","fcff",p=>p.Free);
            Value("equity","bridge",p=>p.BridgeCheck);
            Value("equity","xRemainingBridge",p=>p.BridgeCheck-p.StockDifference);
        }

        void History(Row row)
        {
            var index=new PeriodIndex(from,cutoff);
            for(int i=index.Count-1;i>=0;i--)
            {
                var period=index[i];
                var p=new Report(book,Math.Max(from,period.From),period.To);
                decimal? Read(decimal value)=>p.Days==0?null:(decimal?)value;
                row(T(period.Span==Period.Month?"tPerMonth":"tPerWeek"),Period.Number(period.From,period.Span),
                    p.From,p.To,p.Days,p.Expected,Quality(p),Flag(p.Estimated),Read(p.Revenue),Read(p.Gross),
                    Read(p.Profit),Read(p.Operating),Read(p.Free),Read(p.Cash),Read(p.Assets),Read(p.Liabilities),Read(p.Equity));
            }
        }

        void Ratios(Row row)
        {
            foreach(var p in Periods())
            foreach(var ratio in p.Ratios())
            {
                bool pct=ratio.Unit=="pct";
                row(Side(p),p.Expected>0?(int?)p.From:null,p.Expected>0?(int?)p.To:null,Quality(p),T("apName"+ratio.Key),T("apFormula"+ratio.Key),
                    p.Days>0?(decimal?)ratio.Num:null,p.Days==0 || ratio.Key=="inventoryDays" && !p.Turnover.HasValue?
                        null:(decimal?)ratio.Den,pct?100*ratio.Value:ratio.Value,
                    pct?"%":T(ratio.Unit=="days"?"xDays":"xTimes"),
                    ratio.Reason==""?null:T("apWhy"+ratio.Reason),T("apAbout"+ratio.Key));
            }
        }

        void Evidence(Row row)
        {
            foreach(var p in Periods())
            {
                void Daily(string metric,Func<Totals,decimal> read)
                {
                    foreach(var point in Reconciliation.Daily(book,p,read))
                    {
                        var e=book.Journal[point.Index];
                        row(Side(p),e.Day,Voucher(point.Index),T(metric),point.Start,point.End,point.Mean,
                            Flag(e.Estimated),Flag(e.Missing));
                    }
                }
                Daily("inv",t=>t.Inventory);
                Daily("assets",t=>t.Assets);
                Daily("owners",t=>t.Equity);
            }
        }

        void Valuation(Row row,Entry seal,Dcf d)
        {
            void Add(string key,object value,string unit=null,string reason=null)=>
                row(cutoff>0?(int?)cutoff:null,T(key),value,unit,reason);
            void Money(string key,decimal amount)=>Add(key,amount,T("csvCredits"));
            void Rate(string key,decimal amount)=>Add(key,amount*100,"%");
            if(seal!=null)
            {
                Add("csvModel",seal.Model);
                Rate("rate",seal.Rate);
            }
            string why=seal==null?cutoff<book.First?"dcfHistory":"dcfGap":
                d==null?"apDifferentModel":d.Equity.HasValue?null:d.Reason;
            Add("csvValue",seal?.Valuation,T("csvCredits"),why==null?null:T(why));
            if(d==null) return;
            if(!d.Equity.HasValue)
            {
                if(d.From>0 && d.From<=d.To && d.To<book.Day)
                {
                    Add("xSampleStart",d.From);
                    Add("xSampleEnd",d.To);
                    for(int day=d.From;day<=d.To-Period.Week+1;day+=Period.Week)
                    {
                        var w=new Report(book,day,day+Period.Week-1);
                        foreach(string key in new[]{"aSales","fcff"})
                            row(w.To,T(key),w.Complete?(decimal?)(key=="aSales"?w.Revenue:w.Free):null,
                                T("csvCredits"),T("actualWeeks")+" / "+Quality(w));
                    }
                }
                return;
            }
            Add("xSampleStart",d.From);
            Add("xSampleEnd",d.To);
            Add("xWeeks",d.Weeks);
            Add("xSampleEstimate",Flag(d.SampleEstimated));
            if(cutoff>d.To) Add("xPartialEstimate",Flag(d.PartialEstimated));
            Rate("xWeeklyRate",d.WeeklyRate);
            Money("aSales",d.Sales);
            Money("xMeanSales",d.WeeklySales);
            Money("xFirstSales",d.FirstSales);
            Money("xLastSales",d.LastSales);
            Rate("xRawGrowth",d.RawGrowth);
            Money("ebit",d.EBIT);
            Money("fcff",d.Free);
            Money("xCapex",d.Capex);
            if(seal.Model>=4) Money("xOutsideRefunds",d.OutsideRefunds);
            Money("xWorkingChange",d.WorkingChange);
            Money("noncash",d.NonCash);
            Money("xNetInvestment",d.NetInvestment);
            Money("xPayments",d.Payments);
            Money("xReserve",d.Reserve);
            Money("cashEnd",d.Cash);
            Money("xExcess",d.ExcessCash);
            Money("xNonOperating",d.NonOperating);
            Money("aDebt",d.Debt);
            Money("xLowRate",d.SensitivityDown);
            Money("xHighRate",d.SensitivityUp);
        }
        void Scenarios(Row row,Dcf d)
        {
            if(d==null || !d.Equity.HasValue) return;
            for(int i=0;i<d.Cases.Length;i++)
            {
                var c=d.Cases[i];
                row(cutoff,T("apScenario"+i),c.Growth*100,c.Margin*100,c.Reinvestment*100,
                    c.ForecastPV,c.TerminalPV,c.TerminalShare*100,c.Enterprise,d.ExcessCash,d.NonOperating,d.Debt,c.Equity);
            }
        }
        void Forecast(Row row,Dcf d)
        {
            if(d==null || !d.Equity.HasValue) return;
            for(int i=0;i<d.Cases.Length;i++)
            for(int w=0;w<d.Cases[i].Forecast.Length;w++)
                row(cutoff,T("apScenario"+i),w+1,d.Cases[i].Forecast[w]);
        }

        void Charts(Row row)
        {
            // Chart comparisons shift the actual columns, even if the
            // statement comparison is set to a full previous period.
            foreach(bool weekly in new[]{false,true})
            {
                void Point(ChartPeriod period,bool earlier)
                {
                    if(earlier && period.To<book.First) return;
                    var p=period.Read(book);
                    var seal=p!=null && p.Complete?book.LastClose(period.To)?.Seal:null;
                    if(seal==null) p=null;
                    row(T(weekly?"tPerWeek":"tPerDay"),T(earlier?"prior":"current"),Math.Max(1,period.From),period.To,
                        p==null?T("chartMissing"):Quality(p),p==null?null:Flag(p.Estimated),
                        p?.Revenue,p?.Gross,p?.Profit,p?.Cash,p?.Operating,p?.Free,p?.Inventory,p?.Turnover,
                        p?.Assets,p?.Liabilities,p?.Equity,p?.Production,p?.Power,
                        p?.MarginsAvailable==true?100*p.Gross/p.Revenue:(decimal?)null,
                        p?.MarginsAvailable==true?100*p.Profit/p.Revenue:(decimal?)null,
                        seal?.Valuation,seal?.Model,100*seal?.Rate,p==null?null:Flag(p.LegacyRecipePower));
                }
                for(int first=from;first<=cutoff;)
                {
                    var page=new ChartPage(from,cutoff,weekly,first);
                    foreach(var column in page.Columns)
                    {
                        Point(column,false);
                        Point(column.Earlier(shift),true);
                    }
                    first=page.Last+1;
                }
            }
        }
    }
}
