using System;
using System.Collections.Generic;
using System.Linq;

namespace ProbablyAccountant
{
    // Balances carry a debit sign. Closing transfers affect trial balances only.
    internal sealed class Totals
    {
        readonly decimal[] values=new decimal[Enum.GetValues(typeof(A)).Length];
        public decimal this[A a] { get=>values[(int)a]; set=>values[(int)a]=value; }
        public decimal Inventory => this[A.Raw]+this[A.Wip]+this[A.Goods]+this[A.Energy];
        public decimal Current => Inventory+this[A.Cash]+this[A.Receivable]+this[A.Prepaid];
        public decimal Assets => Current+this[A.Equipment]+this[A.Accum]+this[A.Shop];
        public decimal Due => -this[A.Payable]-this[A.RentDue];
        public decimal Liabilities => Due-this[A.Debt];
        public decimal Earnings => -Book.Income.Sum(a=>this[a]);
        public decimal Equity => Earnings-this[A.Capital]-this[A.Draw]-this[A.Retained];
        public decimal Working => Current-this[A.Cash]-Due;
        public void Apply(Line l) { this[l.Debit]+=l.Amount; this[l.Credit]-=l.Amount; }
        public Totals Copy() { var t=new Totals(); Array.Copy(values,t.values,values.Length); return t; }
    }
    internal sealed class Report
    {
        public int From, To, Days, Expected;
        public bool Complete, Verified, Estimated, Gap, Impairment, Missing;
        public decimal MonthlyRate;
        public Totals Opening=new Totals(), Debit=new Totals(), Credit=new Totals(), End, Activity=new Totals();
        public decimal Operating, Investing, Financing, Unknown, Capex, Production, Power, NonCash, WorkingChange;
        public decimal MeanInventory, MeanAssets, MeanEquity;
        public decimal Cash=>End[A.Cash];
        public decimal Debt=>-End[A.Debt];
        public decimal Inventory=>End.Inventory;
        public decimal Assets=>End.Assets;
        public decimal Equity=>End.Equity;
        public decimal Liabilities=>End.Liabilities;
        public decimal Revenue=>-Activity[A.Sales];
        public decimal Cost=>Activity[A.Cost];
        public decimal Gross=>Revenue-Cost;
        public decimal Depreciation=>Activity[A.Depreciation];
        public decimal Expenses=>Activity[A.Expense]+Activity[A.Rent]+Depreciation+Activity[A.Loss];
        public decimal Interest=>Activity[A.Interest];
        public decimal EBIT=>Gross-Expenses;
        public decimal Profit=>Activity.Earnings;
        public decimal Free=>Operating+Interest-Capex;
        public decimal? Turnover=>Verified && MeanInventory>0 && Cost>0?Cost/MeanInventory:(decimal?)null;
        public decimal CashCheck=>Cash-Opening[A.Cash]-Operating-Investing-Financing;
        public decimal PositionCheck=>Assets-Equity-Liabilities;
        public decimal EquityCheck=>Equity-Opening.Equity-Profit+Activity[A.Capital]+Activity[A.Draw];
        public decimal BridgeCheck=>Free-(EBIT+NonCash-WorkingChange-Capex);
        public static Report WeekToDate(Book b) => new Report(b,Period.Start(b.Day,Period.Week),b.Day-1);
        public Report(Book b,int from,int to)
        {
            From=from; To=to; Expected=Math.Max(0,to-from+1);
            // An empty Monday still has a position at the last close.
            int start=Math.Max(from,b.First);
            Gap=from<b.First && Expected>0;
            int i=0;
            while(i<b.Journal.Count)
            {
                var e=b.Journal[i];
                if(e.Day>to || (e.Day>=start && (e.Day!=start || (e.Kind!=Kind.Opening && e.Kind!=Kind.Gap)))) break;
                if(e.Kind==Kind.Gap) { Estimated=false; if(e.Day==start) Gap=true; }
                if(e.Kind==Kind.Opening) Estimated|=e.Estimated;
                if(e.Kind==Kind.Seal) { Impairment=e.Impairment; MonthlyRate=e.Rate; }
                foreach(var l in e.Lines) Opening.Apply(l);
                i++;
            }
            End=Opening.Copy();
            decimal inv=End.Inventory,assets=End.Assets,equity=End.Equity;
            int previous=start-1;
            for(;i<b.Journal.Count;i++)
            {
                var e=b.Journal[i];
                if(e.Day>to) break;
                Missing|=e.Missing || e.Kind==Kind.Issue || e.Kind==Kind.Adjust;
                Estimated|=e.Estimated;
                if(e.Kind==Kind.Gap) Gap=true;
                if(e.Kind==Kind.Seal)
                {
                    if(previous+1!=e.Day) Gap=true;
                    previous=e.Day; Days++;
                    MeanInventory+=(inv+End.Inventory)/2; inv=End.Inventory;
                    MeanAssets+=(assets+End.Assets)/2; assets=End.Assets;
                    MeanEquity+=(equity+End.Equity)/2; equity=End.Equity;
                    Impairment=e.Impairment; MonthlyRate=e.Rate;
                }
                foreach(var l in e.Lines)
                {
                    End.Apply(l);
                    Debit[l.Debit]+=l.Amount;
                    Credit[l.Credit]+=l.Amount;
                    if(e.Kind==Kind.Transfer || e.Kind==Kind.Opening || e.Kind==Kind.Gap) continue;
                    Activity.Apply(l);
                    decimal cash=l.Delta(A.Cash);
                    switch(l.Flow)
                    {
                        case Flow.Operating: Operating+=cash; break;
                        case Flow.Investing:
                            Investing+=cash;
                            if(l.Debit==A.Equipment || l.Debit==A.Shop) Capex-=cash;
                            break;
                        case Flow.Financing: Financing+=cash; break;
                        case Flow.Unclassified: Unknown+=cash; break;
                    }
                    if(l.Debit==A.Wip && !e.Id.StartsWith("barter.",StringComparison.Ordinal)) Production+=l.Amount;
                    if(e.Kind==Kind.Power || l.Credit==A.Energy && (l.Debit==A.Wip || l.Debit==A.Expense)) Power+=l.Amount;
                    // Capitalised depreciation enters inventory, while expensed
                    // depreciation and impairment need a non-cash add-back.
                    if(e.Kind==Kind.Impairment || l.Credit==A.Accum && l.Debit==A.Depreciation)
                        NonCash+=l.Delta(A.Loss)+l.Delta(A.Depreciation);
                    if(l.Flow==Flow.Investing || l.Debit==A.Draw || l.Credit==A.Capital ||
                        l.Credit==A.Accum || e.Kind==Kind.Impairment) continue;
                    WorkingChange+=l.Delta(A.Raw)+l.Delta(A.Goods)+l.Delta(A.Wip)+l.Delta(A.Energy)
                        +l.Delta(A.Prepaid)+l.Delta(A.Receivable)+l.Delta(A.Payable)+l.Delta(A.RentDue);
                }
            }
            if(Days>0) { MeanInventory/=Days; MeanAssets/=Days; MeanEquity/=Days; }
            Complete=Days==Expected && !Gap && to<b.Day && Expected>0;
            Verified=Complete && !Missing && End[A.Suspense]==0 && CashCheck==0 && PositionCheck==0 && EquityCheck==0;
        }
        public IEnumerable<Ratio> Ratios()
        {
            Ratio Metric(string name,decimal num,decimal den,string reason="zero",string unit="pct",bool available=true) =>
                new Ratio { Key=name, Unit=unit, Num=num, Den=den,
                    Reason=Days==0?"noDays":!Verified?"unverified":den<=0||!available?reason:"" };
            yield return Metric("grossMargin",Gross,Revenue,"noRevenue");
            yield return Metric("operatingMargin",EBIT,Revenue,"noRevenue");
            yield return Metric("netMargin",Profit,Revenue,"noRevenue");
            yield return Metric("turnover",Cost,MeanInventory,MeanInventory<=0?"noInventory":"noTurn","times",Cost>0);
            yield return Metric("inventoryDays",Days,Turnover??0,"noTurn","days");
            yield return Metric("assetTurn",Revenue,MeanAssets,"noAssets","times");
            yield return Metric("roa",Profit,MeanAssets,"noAssets");
            yield return Metric("roe",Profit,MeanEquity,"noEquity");
            yield return Metric("currentRatio",End.Current,End.Due,"noPayable","times");
            yield return Metric("quick",Cash+End[A.Receivable],End.Due,"noPayable","times");
            yield return Metric("leverage",Liabilities,Assets,"noAssets");
            yield return Metric("cashProfit",Operating,Profit,"noProfit","times");
        }
    }
    internal sealed class Ratio
    {
        public string Key,Unit,Reason;
        public decimal Num,Den;
        public decimal? Value=>Reason==""?Num/Den:(decimal?)null;
    }
}


