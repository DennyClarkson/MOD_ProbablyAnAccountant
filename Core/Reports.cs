using System;
using System.Collections.Generic;
using System.Linq;

namespace ProbablyAccountant
{
    // Balances carry a debit sign. Closing transfers affect trial balances only.
    internal sealed class Totals
    {
        static readonly int Count=Enum.GetValues(typeof(A)).Length;
        readonly decimal[] values;
        internal Totals() { values=new decimal[Count]; }
        internal Totals(decimal[] balances) { values=(decimal[])balances.Clone(); }
        public decimal this[A a] { get=>values[(int)a]; set=>values[(int)a]=value; }
        public decimal Inventory => this[A.Raw]+this[A.Wip]+this[A.Goods]+this[A.Energy];
        public decimal Current => Inventory+this[A.Cash]+this[A.Receivable]+this[A.Prepaid];
        public decimal Assets => Current+this[A.Equipment]+this[A.Accum]+this[A.Shop];
        public decimal Due => -this[A.Payable]-this[A.RentDue];
        public decimal Liabilities => Due-this[A.Debt];
        public decimal Earnings
        {
            get
            {
                decimal total=0;
                foreach(var a in Book.Income) total+=this[a];
                return -total;
            }
        }
        public decimal Equity => Earnings-this[A.Capital]-this[A.Draw]-this[A.Retained];
        public decimal Working => Current-this[A.Cash]-Due;
        public void Apply(Line l) { this[l.Debit]+=l.Amount; this[l.Credit]-=l.Amount; }
        public Totals Copy() => new Totals(values);
    }
    internal sealed class Report
    {
        public int From, To, Days, Expected;
        public readonly int FirstPosting, AfterPostings, RecordedFrom;
        // A first calendar week can begin before installation. Its observed
        // days support averages and balance checks, but never count as a
        // full sample for period comparisons or a valuation.
        internal bool StartsLate=>RecordedFrom>From && RecordedFrom<=To;
        internal readonly bool Observed, Balanced;
        public bool Complete, Verified, Estimated, Gap, Impairment, Missing;
        internal readonly bool LegacyRecipePower;
        public decimal MonthlyRate;
        public Totals Opening, Debit=new Totals(), Credit=new Totals(), End, Activity=new Totals();
        internal CashMovements Moves;
        public decimal Operating=>Moves.Operating.Net;
        public decimal Investing=>Moves.Investing.Net;
        public decimal Financing=>Moves.Financing.Net;
        public decimal Unknown=>Moves.Unknown.Net;
        public decimal Capex, Production, Power, NonCash, WorkingChange;
        public decimal OperatingOther;
        // Changes between a sealed balance and a replacement opening are
        // neither observed cash flows nor income or owner contributions.
        public decimal GapCash, GapEquity;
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
        // A stock provenance warning does not erase observed revenue, cash
        // or the recorded cost total. Never turn a completely missing cost
        // into a reported 100% margin. Valuation still needs verified weeks.
        internal bool Provisional=>Observed && (!Balanced || BridgeCheck!=0);
        internal int UncostedSales, PartiallyCostedSales;
        // Unclassified noncash changes to working stock explain a difference
        // between profit and cash. Do not book them again as revenue or cost.
        internal decimal StockDifference;
        internal decimal CountedBalance, CountedEquipment, CorrectedOpening;
        internal decimal OtherDifference=>-End[A.Suspense]-CountedBalance;
        internal decimal RemainingPosition=>PositionCheck-CountedBalance;
        internal decimal RemainingBridge=>BridgeCheck-StockDifference;
        bool NoCost=>UncostedSales>0 && Cost==0;
        internal bool MarginsAvailable=>Observed && Revenue>0 && !NoCost;
        public decimal? Turnover=>Observed && MeanInventory>0 && Cost>0?Ratio.Divide(Cost,MeanInventory):null;
        public decimal CashCheck=>Cash-Opening[A.Cash]-GapCash-Operating-Investing-Financing;
        public decimal PositionCheck=>Assets-Equity-Liabilities;
        public decimal EquityCheck=>Equity-Opening.Equity-GapEquity-Profit+Activity[A.Capital]+Activity[A.Draw];
        public decimal BridgeCheck=>Free-(EBIT+OperatingOther+NonCash-WorkingChange-Capex);
        internal static bool ActivityEntry(Entry e) =>
            e.Kind!=Kind.Transfer && e.Kind!=Kind.Opening && e.Kind!=Kind.Gap;
        internal static bool InFlow(Book book,Entry e,Flow flow,bool includeToday=false)
        {
            if(!ActivityEntry(e) || !(includeToday && e.Day==book.Day || book.IsClosed(e.Day))) return false;
            if(flow==Flow.None) return NonCashEvent(e);
            foreach(var line in e.Lines) if(line.Flow==flow) return true;
            return false;
        }
        // A sale includes a cost line without cash. It is still a cash sale.
        // Include zero-price deliveries and other operational quantity-only
        // records, even when no debit or credit was required.
        static bool NonCashEvent(Entry e)
        {
            if(e.Kind==Kind.Seal || e.Kind==Kind.Policy || e.Kind==Kind.Issue) return false;
            foreach(var l in e.Lines)
                if(l.Debit==A.Cash || l.Credit==A.Cash) return false;
            return true;
        }
        // Opening lines on the first observed day can be intermixed with
        // import warnings. Never include activity later on that same day.
        internal int OpeningLimit(Book book) => Math.Min(FirstPosting,book.Journal.Count);
        // Gap clears the entire previous book. Its replacement opening may
        // contain import warnings between assets, just like the first day.
        internal static Totals RestartOpening(Book book,int gap,int limit)
        {
            var opening=new Totals();
            for(int i=gap+1;i<limit;i++)
            {
                var e=book.Journal[i];
                if(e.Day!=book.Journal[gap].Day || (e.Kind!=Kind.Opening && e.Kind!=Kind.Issue)) break;
                foreach(var line in e.Lines) opening.Apply(line);
            }
            return opening;
        }
        static bool PowerCost(Entry e,Line l)
        {
            if(e.Kind==Kind.Power) return true;
            if(l.Credit!=A.Energy || l.Debit!=A.Wip && l.Debit!=A.Expense) return false;
            // The battery may itself be an ingredient or a payment. These
            // vouchers release its contents, while actual machine draws have
            // separate meter vouchers. Keep the full basis in WIP or expense.
            return !e.Id.StartsWith("permit.delivery#",StringComparison.Ordinal) &&
                !e.Id.StartsWith(Book.RecipeMaterials,StringComparison.Ordinal) &&
                !e.Id.StartsWith("print.start#",StringComparison.Ordinal) &&
                !e.Id.StartsWith("dismantle.start#",StringComparison.Ordinal) &&
                !e.Id.StartsWith("recycle.start#",StringComparison.Ordinal) &&
                !e.Id.StartsWith("deconstruct.start#",StringComparison.Ordinal);
        }
        static bool WorkingAccount(A a) => a==A.Raw || a==A.Goods || a==A.Energy || a==A.Wip ||
            a==A.Prepaid || a==A.Receivable || a==A.Payable || a==A.RentDue;
        public static Report WeekToDate(Book b) => new Report(b,Period.Start(b.Day,Period.Week),b.Day-1);
        public Report(Book b,int from,int to) : this(b,from,to,Dcf.CurrentModel) { }
        internal Report(Book b,int from,int to,int model)
        {
            From=from; To=to; Expected=Math.Max(0,to-from+1);
            // An empty Monday still has a position at the last close.
            int start=RecordedFrom=Math.Max(from,b.First);
            var prior=b.LastClose(Math.Min(to,start-1));
            int i=prior?.Next??0,limit=b.LastClose(to)?.Next??0;
            // A period may begin inside a disabled interval. Skip abandoned
            // working days (including earlier restarts that never closed) when
            // the first observed day supplies a complete replacement opening.
            int first=i;
            while(first<limit && !b.IsClosed(b.Journal[first].Day))
                first=b.FirstIndex(b.Journal[first].Day+1);
            int current=first<limit?b.Journal[first].Day:0;
            if(first<limit && b.Journal[first].Kind==Kind.Gap)
            {
                i=first;
                start=current;
            }
            CountedBalance=b.LastClose(to)?.CountedBalance??0;
            Opening=prior?.End.Copy()??new Totals();
            Impairment=prior?.Seal.Impairment??false;
            MonthlyRate=prior?.Seal.Rate??0;
            Estimated=prior?.OpeningEstimate??false;
            while(i<limit)
            {
                var e=b.Journal[i];
                if(e.Day>=start)
                {
                    // Import warnings can occur between opening assets. Preserve
                    // the warning without converting later imports to activity.
                    if(e.Day!=start || (e.Kind!=Kind.Opening && e.Kind!=Kind.Gap && e.Kind!=Kind.Issue)) break;
                    Missing|=e.Missing || e.Kind==Kind.Issue;
                }
                if(e.Kind==Kind.Gap)
                {
                    // The reversal belongs to the working ledger. Its base can
                    // include abandoned activity that this report never read.
                    Opening=new Totals();
                    Estimated=false;
                    if(e.Day==start) Gap=true;
                }
                else
                {
                    if(e.Kind==Kind.Opening) Estimated|=e.Estimated;
                    foreach(var l in e.Lines) Opening.Apply(l);
                }
                i++;
            }
            FirstPosting=i; AfterPostings=limit;
            End=Opening.Copy();
            decimal inv=End.Inventory,assets=End.Assets,equity=End.Equity;
            decimal lastCash=End[A.Cash];
            int previous=start-1;
            bool closed=true; // current is the first observed close above
            for(;i<limit;i++)
            {
                var e=b.Journal[i];
                if(current!=e.Day) { current=e.Day; closed=b.IsClosed(current); }
                if(closed)
                {
                    Missing|=e.Missing || e.Kind==Kind.Issue || e.Kind==Kind.Adjust;
                    Estimated|=e.Estimated;
                    if(e.ProvisionalSale)
                    {
                        if(e.HasSaleCost) PartiallyCostedSales++;
                        else UncostedSales++;
                    }
                }
                if(closed && e.Kind==Kind.Gap)
                {
                    Gap=true;
                    var restart=RestartOpening(b,i,limit);
                    // Compare with the last real close, not the provisional
                    // working balance reversed by the gap voucher.
                    GapCash+=restart[A.Cash]-lastCash;
                    GapEquity+=restart.Equity-equity;
                    inv=restart.Inventory; assets=restart.Assets; equity=restart.Equity;
                }
                if(e.Kind==Kind.Seal)
                {
                    if(previous+1!=e.Day) Gap=true;
                    previous=e.Day; Days++; lastCash=End[A.Cash];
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
                    // A gap reverses the entire working book, including a possible
                    // open tail. Keep both halves for trial balance only.
                    if(!closed || !ActivityEntry(e)) continue;
                    Activity.Apply(l);
                    if(l.Flow==Flow.None && (l.Credit==A.Suspense || l.Debit==A.Suspense))
                    {
                        var other=l.Credit==A.Suspense?l.Debit:l.Credit;
                        if(StockEvidence.IsStock(other)) StockDifference-=l.Delta(A.Suspense);
                        if(other==A.Equipment) CountedEquipment-=l.Delta(A.Suspense);
                        if(StockEvidence.OpeningCorrection(e,l)) CorrectedOpening+=l.Amount;
                    }
                    decimal cash=l.Delta(A.Cash);
                    Moves.Add(l.Flow,cash);
                    if(l.Flow==Flow.Investing && (l.Debit==A.Equipment || l.Debit==A.Shop ||
                        model>=2 && e.Kind==Kind.Reversal && (l.Credit==A.Equipment || l.Credit==A.Shop)))
                        Capex-=cash;
                    // Prize receipts and rewards may be operating cash but are
                    // excluded from EBIT. Ticket cost is an operating use of
                    // inventory. Loan interest received and equipment disposal
                    // gains have investing cash legs and must stay outside.
                    if(model>=3 && (l.Debit==A.Other || l.Credit==A.Other) &&
                        (l.Flow==Flow.Operating || l.Flow==Flow.None &&
                        (WorkingAccount(l.Debit) || WorkingAccount(l.Credit))))
                        OperatingOther-=l.Delta(A.Other);
                    if(!e.Id.StartsWith("barter.",StringComparison.Ordinal))
                    {
                        if(l.Debit==A.Wip) Production+=l.Amount;
                        if(PowerCost(e,l))
                        {
                            Power+=l.Amount;
                            // Older recipes mixed metered draws and unused
                            // charge. Preserve their totals without guessing.
                            if(e.Kind==Kind.Start && e.Id.StartsWith("recipe.start#",StringComparison.Ordinal) &&
                                (string.IsNullOrEmpty(l.Item) || !l.Item.StartsWith("power/",StringComparison.Ordinal) ||
                                Book.Mentions(e,l.Item.Substring(6))))
                                LegacyRecipePower=true;
                        }
                    }
                    // Capitalised depreciation enters inventory, while expensed
                    // depreciation and impairment need a non-cash add-back.
                    if(e.Kind==Kind.Impairment || l.Credit==A.Accum && l.Debit==A.Depreciation)
                        NonCash+=l.Delta(A.Loss)+l.Delta(A.Depreciation);
                    if(model>=2 && (l.Debit==A.Equipment || l.Credit==A.Equipment) && cash==0)
                    {
                        // Parts capitalised into a machine (or dismantled back to
                        // stock) do not release operating cash. A destroyed machine
                        // reduces EBIT through a non-cash loss.
                        NonCash+=l.Delta(A.Loss);
                        // Equipment surrendered as payment can be expensed
                        // directly. A disposal through Other stays investing.
                        if(model>=4) NonCash+=l.Delta(A.Cost)+l.Delta(A.Expense);
                        if(l.Debit==A.Raw || l.Debit==A.Goods || l.Debit==A.Energy || l.Debit==A.Wip ||
                            l.Credit==A.Raw || l.Credit==A.Goods || l.Credit==A.Energy || l.Credit==A.Wip) continue;
                    }
                    if(l.Flow==Flow.Investing || l.Debit==A.Draw || l.Credit==A.Capital ||
                        l.Credit==A.Accum || e.Kind==Kind.Impairment) continue;
                    WorkingChange+=l.Delta(A.Raw)+l.Delta(A.Goods)+l.Delta(A.Wip)+l.Delta(A.Energy)
                        +l.Delta(A.Prepaid)+l.Delta(A.Receivable)+l.Delta(A.Payable)+l.Delta(A.RentDue);
                }
            }
            if(Days>0) { MeanInventory/=Days; MeanAssets/=Days; MeanEquity/=Days; }
            if(Days<to-RecordedFrom+1 || (Expected==0 && to>=b.First && prior?.Seal.Day!=to)) Gap=true;
            Observed=Days>0 && !Gap && to<b.Day;
            Complete=Observed && Days==Expected;
            Balanced=Observed && !Missing && End[A.Suspense]==0 && CashCheck==0 && PositionCheck==0 && EquityCheck==0;
            Verified=Complete && Balanced;
        }
        public IEnumerable<Ratio> Ratios()
        {
            Ratio Metric(string name,decimal num,decimal den,string reason="zero",string unit="pct",bool available=true,bool earnings=false) =>
                new Ratio(name,unit,num,den,
                    Days==0?"noDays":!Observed?"unverified":earnings && NoCost?"missingCost":den<=0||!available?reason:"");
            yield return Metric("grossMargin",Gross,Revenue,"noRevenue",earnings:true);
            yield return Metric("operatingMargin",EBIT,Revenue,"noRevenue",earnings:true);
            yield return Metric("netMargin",Profit,Revenue,"noRevenue",earnings:true);
            yield return Metric("turnover",Cost,MeanInventory,MeanInventory<=0?"noInventory":"noTurn","times",Cost>0);
            yield return Metric("inventoryDays",Days,Turnover??0,"noTurn","days");
            yield return Metric("assetTurn",Revenue,MeanAssets,"noAssets","times");
            yield return Metric("roa",Profit,MeanAssets,"noAssets",earnings:true);
            yield return Metric("roe",Profit,MeanEquity,"noEquity",earnings:true);
            yield return Metric("currentRatio",End.Current,End.Due,"noPayable","times");
            yield return Metric("quick",Cash+End[A.Receivable],End.Due,"noPayable","times");
            yield return Metric("leverage",Liabilities,Assets,"noAssets");
            yield return Metric("cashProfit",Operating,Profit,"noProfit","times",earnings:true);
        }
    }
    internal sealed class Ratio
    {
        public readonly string Key,Unit,Reason;
        public readonly decimal Num,Den;
        public readonly decimal? Value;

        // A tiny, positive cost allocation can put a quotient beyond decimal
        // precision. Keep the source amounts, never print a false zero.
        internal static decimal? Divide(decimal num,decimal den)
        {
            try
            {
                decimal value=num/den;
                return value==0 && num!=0?(decimal?)null:value;
            }
            catch(OverflowException) { return null; }
        }
        internal Ratio(string key,string unit,decimal num,decimal den,string reason)
        {
            Key=key; Unit=unit; Num=num; Den=den; Reason=reason;
            if(reason!="") return;
            Value=Divide(num,den);
            if(!Value.HasValue || unit=="pct" && Math.Abs(Value.Value)>decimal.MaxValue/100m)
            {
                Value=null;
                Reason="range";
            }
        }
    }
}
