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
            for(int sheet=0;sheet<StatementLayout.Sheets.Length;sheet++)
            {
                string name=StatementLayout.Titles[sheet];
                bool position=positionOnly && name=="position";
                foreach(var line in StatementLayout.Sheets[sheet])
                {
                    decimal? now=current.Days>0 || position?line.Read(current):null;
                    decimal? before=prior==null?null:line.Read(prior);
                    row(T(name),T(line.Key),now,before,comparison==Comparison.Ready || comparison==Comparison.Unverified?
                        ChartPage.Difference(now,before):null,CompareStatus(),
                        position?PositionStatus():Quality(current),prior==null?null:Quality(prior));
                }
            }
        }

        void History(Row row)
        {
            var index=new PeriodIndex(Math.Max(from,book.First),cutoff);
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
            string why=Dcf.Status(book.First,cutoff,seal,d);
            Add("csvValue",seal?.Valuation,T("csvCredits"),why==null?null:T(why));
            if(why=="dcfHistory") Add("xFirstCheck",Dcf.EarliestClose(book.First));
            if(d==null) return;
            if(d.BlockFrom>0)
            {
                Add("xCheckFrom",d.BlockFrom);
                Add("xCheckTo",d.BlockTo);
            }
            void WeeklyActuals(bool priced)
            {
                foreach(var w in d.ActualWeeks(book))
                {
                    string note=T("actualWeeks")+" / "+Quality(w)+(w.Estimated?" / "+T("estimated"):"");
                    void Actual(string name,decimal amount)=>row(w.To,T(name),w.Complete?(decimal?)amount:null,
                        T("csvCredits"),note);
                    Actual(priced?"xObservedSales":"aSales",w.Revenue);
                    Actual(priced?"xObservedFCF":"fcff",w.Free);
                }
            }
            if(!d.Equity.HasValue)
            {
                if(d.From>0 && d.From<=d.To && d.To<book.Day)
                {
                    Add("xSampleStart",d.From);
                    Add("xSampleEnd",d.To);
                    WeeklyActuals(false);
                    if(d.Weeks>0)
                    {
                        Add("xWeeks",d.Weeks);
                        Money("xSampleSales",d.Sales);
                        Money("xSampleFree",d.Free);
                        if(d.Explanation=="dcfInvestLow")
                        {
                            Money("ebit",d.EBIT);
                            Money("xNetInvestment",d.NetInvestment);
                        }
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
            WeeklyActuals(true);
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
                    if(period.To<book.First) return;
                    var p=period.Read(book);
                    var seal=p!=null && p.Observed?book.LastClose(period.To)?.Seal:null;
                    int start=Math.Max(book.First,period.From);
                    string quality=seal==null?T("chartMissing"):Quality(p);
                    if(weekly && period.To-start+1<Period.Week && seal!=null)
                        quality=T("shortWeek")+" · "+quality;
                    if(seal==null) p=null;
                    row(T(weekly?"tPerWeek":"tPerDay"),T(earlier?"prior":"current"),start,period.To,
                        quality,p==null?null:Flag(p.Estimated),
                        p?.Revenue,p?.Gross,p?.Profit,p?.Cash,p?.Operating,p?.Free,p?.Inventory,p?.Turnover,
                        p?.Assets,p?.Liabilities,p?.Equity,p?.Production,p?.Power,
                        p?.MarginsAvailable==true?100*p.Gross/p.Revenue:(decimal?)null,
                        p?.MarginsAvailable==true?100*p.Profit/p.Revenue:(decimal?)null,
                        seal?.Valuation,seal?.Model,100*seal?.Rate,p==null?null:Flag(p.LegacyRecipePower));
                }
                int recorded=Math.Max(from,book.First);
                for(int first=recorded;first<=cutoff;)
                {
                    var page=new ChartPage(recorded,cutoff,weekly,first);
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
