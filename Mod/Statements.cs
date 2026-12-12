using System;
using System.Collections.Generic;
using System.Linq;
using static ProbablyAccountant.L;

namespace ProbablyAccountant
{
    internal static partial class Reader
    {
        static readonly A[] StockAccounts={A.Raw,A.Wip,A.Goods,A.Energy};
        static readonly A[] Assets=StockAccounts.Concat(new[]{A.Cash,A.Receivable,A.Prepaid,A.Equipment,A.Accum,A.Shop}).ToArray();
        static readonly A[] Rights=ProbablyAccountant.Book.Income.Concat(new[]{A.Capital,A.Draw,A.Retained}).ToArray();
        static readonly A[] Operations={A.Sales,A.Cost,A.Expense,A.Rent,A.Depreciation,A.Loss};
        static void Focus(A[] accounts,Report forPeriod=null,string key=null,Func<Report,decimal> read=null,int stride=0)
        {
            var span=forPeriod??r;
            Navigate("trial",x=>{
                x.Focus=accounts.Intersect(Accounts).ToArray();x.From=span.From;x.To=span.To;
                x.Metric=key; x.ReadMetric=read;
                if(stride>0) x.Span=stride;
            });
        }
        static void MetricHeading()
        {
            if(v.Focus==null || v.Metric==null || v.ReadMetric==null || r.Days==0) return;
            string label=T(v.Metric);
            string Signed(decimal z)=>z<0?"("+N(z)+")":N(z);
            switch(v.Metric)
            {
                case "gross": label+="   =   "+T("aSales")+" "+Signed(r.Revenue)+"  −  "+T("aCost")+" "+Signed(r.Cost);break;
                case "ebit": label+="   =   "+T("gross")+" "+Signed(r.Gross)+"  −  "+T("expenses")+" "+Signed(r.Expenses);break;
                case "net": label+="   =   "+T("ebit")+" "+Signed(r.EBIT)+"  −  "+T("aInterest")+" "+
                    Signed(r.Interest)+"  +  "+T("aOther")+" "+Signed(-r.Activity[A.Other]);break;
            }
            Row();Shade(true);
            Text(label,706,true);
            Figure(N(v.ReadMetric(r)),168,true);
            End();
            if(v.Metric=="gross" || v.Metric=="net" || v.Metric=="ebit" || v.Metric=="aSales" ||
               v.Metric=="aCost" || v.Metric=="expenses" || v.Metric=="aOther")
                Text(T("traceActivity"),895);
        }
        static void TotalT()
        {
            int from=r.From, to=r.To, span=v.Span;
            Navigate("tDaily",x=>{
                x.From=from; x.To=to; x.Span=span; x.SealedOnly=true;
                x.Matched=x.Full?0:to-from+1;
            });
        }
        static void Ledger()
        {
            MetricHeading();
            Row();
            Compact(T("trialNote"),684);
            Button(T("tGeneral"),TotalT,211,enabled:r.To>=r.From);
            End();
            Row(); Text(T("subject"),274,true);
            foreach(string k in new[]{"begin","debit","credit","end","prior"}) RightLabel(T(k),123,true);
            End();
            var keys=v.Focus??Accounts;
            foreach(var a in keys)
            {
                Row();
                Link(T("a"+a),()=>Navigate("account",x=>x.Focus=new[]{a}),274);
                Figure(N(r.Opening[a]),123); Figure(N(r.Debit[a]),123); Figure(N(r.Credit[a]),123);
                Figure(N(r.End[a]),123,true); Figure(prior==null?"—":N(prior.End[a]),123); End();
            }
            // The paper theme in 1.0.1.5 has no separator prefab.
            Rule(919,2);
            Row(); Text(T(v.Focus==null?"total":"subtotal"),274,true);
            foreach(var totals in new[]{r.Opening,r.Debit,r.Credit,r.End}) Figure(N(keys.Sum(a=>totals[a])),123,true);
            End();
            if(v.Focus!=null)
            {
                Row();
                Button(T("all"),()=>{v.Focus=null;Render();},174);
                if(v.Focus.Any(a=>a==A.Rent || a==A.RentDue || a==A.Debt || a==A.Shop || a==A.Interest))
                    Button(T("premises"),()=>OpenShop(r.To,v.Span==Period.Month?Period.Month:Period.Week),240);
                End();
            }
        }
        static void Account()
        {
            A a=v.Focus[0];
            Row();
            Compact(T("a"+a),350,true);
            Button(T("tGeneral"),TotalT,242,enabled:r.To>=r.From);
            int limit=r.OpeningLimit(Book);
            if(limit>0) Button(T("periodStart"),()=>Navigate("journal",x=>{
                x.From=Book.First; x.To=Book.Journal[limit-1].Day;
                x.Account=Array.IndexOf(Accounts,a)+1;x.Span=x.To-x.From+1;
                x.Until=limit; x.SealedOnly=true;
            }),274);
            End();
            Row();
            foreach(string k in new[]{"begin","debit","credit","end","prior"}) RightLabel(T(k),176,true);
            End();
            Row();
            foreach(var t in new[]{r.Opening,r.Debit,r.Credit,r.End,prior?.End}) Figure(t==null?"—":N(t[a]),176);
            End();
            var refs=new List<PairedLedger.Posting>();
            for(int i=r.FirstPosting;i<r.AfterPostings;i++)
            {
                var e=Book.Journal[i];
                if(e.Day>r.To || e.Day<r.From) continue;
                foreach(var l in e.Lines) if(l.Debit==a || l.Credit==a) refs.Add(new PairedLedger.Posting(i,l,a));
            }
            var display=PageIndices(refs.Count,6);
            ui.BeginColumn(TGap,UnityEngine.TextAnchor.UpperLeft);
            THeader(a);
            foreach(int i in display) TPosting(refs[i],true,(i&1)!=0);
            Rule(TWidth,1);
            End();
            Compact(T("tAccountNote"),TWidth);
        }
        static int row;
        static Comparison comparison;
        static void Shade(bool total)
        {
            var bg=ui.CurrentContainer.gameObject.AddComponent<UnityEngine.UI.Image>();
            bg.raycastTarget=false;
            bg.color=total?new UnityEngine.Color32(55,103,83,43):new UnityEngine.Color32(125,80,38,19);
        }
        static void Heading(string key)
        {
            row=0;
            comparison=Navigation.Compare(r,prior);
            if(comparison==Comparison.Incomplete)
                Text(T(r.Complete?"comparePriorGap":prior.Complete?"compareThisGap":"compareGap"),897,true);
            else if(comparison==Comparison.Unequal || comparison==Comparison.Unverified)
                Text(T(comparison==Comparison.Unequal?"compareLength":"compareCheck"),897,true);
            Row(); Text(T(key),prior==null?698:370,true); RightLabel(T("current"),160,true);
            if(prior!=null) { RightLabel(T("prior"),160,true);RightLabel(T("diff"),160,true); }
            End();
        }
        static void Value(string key,Func<Report,decimal> get,A[] accounts,Flow? flow=null,ActivityFilter filter=ActivityFilter.All)
        {
            void Detail(Report p)
            {
                if(flow.HasValue) FlowJournal(p,flow.Value,filter:filter);
                else Focus(accounts,p,key,get);
            }
            Row();
            bool total=key=="net" || key=="ebit" || key=="gross" || key=="assets" || key=="owners" || key=="cashEnd" || key=="fcff" || key=="liabilities" || key=="expenses" || key=="inv" ||
                key=="fOperating" || key=="fInvesting" || key=="fFinancing";
            if((row++&1)!=0 || total) Shade(total);
            Text(T(key),prior==null?698:370,total);
            if(total) ui.Last.text.fontStyle=TMPro.FontStyles.Bold;
            Amount(get(r),()=>Detail(r),160);
            if(prior!=null)
            {
                Amount(get(prior),()=>Detail(prior),160);
                Figure(comparison==Comparison.Ready || comparison==Comparison.Unverified?N(get(r)-get(prior)):"—",160);
            }
            End();
        }
        static void Statements()
        {
            if(r.Days==0 && (r.Gap || r.To<Book.First || r.Expected>0)) { Text(T("none")); return; }
            if(r.Days>0)
            {
                Row(); Shade(true);
                Compact(T("autoSummary",N(r.Revenue),N(r.Profit),N(r.Cash)),630,true);
                Compact(T(r.Gap?"coverageGap":r.Provisional?"provisional":r.Estimated?"estimated":"verified"),255,true);
                End();
                if(r.Provisional)
                {
                    Compact(T("autoFigures",N(r.CashCheck),N(-r.End[A.Suspense])),890);
                    if(r.UncostedSales>0) Compact(T("autoSales",r.UncostedSales),890,true);
                }
                Row();
                string[] sheets={"shortProfit","shortPosition","shortFlow","shortBridge"};
                for(int i=0;i<sheets.Length;i++)
                {
                    int page=i;
                    Button(T(sheets[i]),()=>{v.Sheet=page;Refresh();},221,i==v.Sheet,height:38);
                }
                End();
            }
            else
            {
                Row(); Shade(true);
                Compact(T("closedPositionAt")+" "+r.To,622,true);
                Button(T("tToday"),()=>Jump(Book.Day,1,"tDaily"),260);
                End();
            }
            int sheet=r.Days==0?1:v.Sheet;
            if(sheet==0)
            {
                Heading("profit");
                Value("aSales",p=>p.Revenue,new[]{A.Sales});
                Value("aCost",p=>p.Cost,new[]{A.Cost});
                Value("gross",p=>p.Gross,new[]{A.Sales,A.Cost});
                foreach(var a in new[]{A.Expense,A.Rent,A.Depreciation,A.Loss}.Intersect(Accounts))
                    Value("a"+a,p=>p.Activity[a],new[]{a});
                Value("expenses",p=>p.Expenses,new[]{A.Expense,A.Rent,A.Depreciation,A.Loss});
                Value("ebit",p=>p.EBIT,Operations);
                Value("aInterest",p=>p.Interest,new[]{A.Interest});
                Value("aOther",p=>-p.Activity[A.Other],new[]{A.Other});
                Value("net",p=>p.Profit,ProbablyAccountant.Book.Income);
            }
            if(sheet==1)
            {
                Heading("position");
                foreach(var a in new[]{A.Cash,A.Receivable,A.Prepaid,A.Raw,A.Wip,A.Goods,A.Energy})
                    Value("a"+a,p=>p.End[a],new[]{a});
                Value("inv",p=>p.Inventory,StockAccounts);
                Value("aEquipment",p=>p.End[A.Equipment],new[]{A.Equipment});
                Value("aShop",p=>p.End[A.Shop],new[]{A.Shop});
                if(legacy) {
                    Value("aAccum",p=>p.End[A.Accum],new[]{A.Accum});
                    Value("fixed",p=>p.End[A.Equipment]+p.End[A.Accum],new[]{A.Equipment,A.Accum});
            }
            Value("assets",p=>p.Assets,Assets);
            Value("aPayable",p=>-p.End[A.Payable],new[]{A.Payable});
            Value("aRentDue",p=>-p.End[A.RentDue],new[]{A.RentDue});
            Value("aDebt",p=>p.Debt,new[]{A.Debt});
            Value("liabilities",p=>p.Liabilities,new[]{A.Payable,A.RentDue,A.Debt});
            foreach(var a in new[]{A.Capital,A.Draw,A.Retained}) Value("a"+a,p=>-p.End[a],new[]{a});
            Value("unclosed",p=>p.End.Earnings,ProbablyAccountant.Book.Income);
            Value("owners",p=>p.Equity,Rights);
            if(r.End[A.Suspense]!=0 || (prior?.End[A.Suspense]??0)!=0) Value("xUnassigned",p=>-p.End[A.Suspense],new[]{A.Suspense});
            Value("positionCheck",p=>p.PositionCheck,Accounts);
            }
            var cash=new[]{A.Cash};
            if(sheet==2)
            {
                Heading("flow");
                Value("cashOpen",p=>p.Opening[A.Cash],cash);
                Value("opIn",p=>p.Moves.Operating.Received,cash,Flow.Operating,ActivityFilter.Received);
                Value("opOut",p=>-p.Moves.Operating.Paid,cash,Flow.Operating,ActivityFilter.Paid);
                Value("fOperating",p=>p.Operating,cash,Flow.Operating);
                Value("invIn",p=>p.Moves.Investing.Received,cash,Flow.Investing,ActivityFilter.Received);
                Value("invOut",p=>-p.Moves.Investing.Paid,cash,Flow.Investing,ActivityFilter.Paid);
                Value("fInvesting",p=>p.Investing,cash,Flow.Investing);
                Value("finIn",p=>p.Moves.Financing.Received,cash,Flow.Financing,ActivityFilter.Received);
                Value("finOut",p=>-p.Moves.Financing.Paid,cash,Flow.Financing,ActivityFilter.Paid);
                Value("fFinancing",p=>p.Financing,cash,Flow.Financing);
                if(r.Moves.HasUnknown || prior!=null && prior.Moves.HasUnknown) Value("fUnclassified",p=>p.Unknown,cash,Flow.Unclassified);
                if(r.GapCash!=0 || (prior?.GapCash??0)!=0) Value("restartCash",p=>p.GapCash,cash);
                Value("change",p=>p.Cash-p.Opening[A.Cash],cash);
                Value("cashEnd",p=>p.Cash,cash);
                Value("discrepancy",p=>p.CashCheck,cash);
            }
            if(sheet!=3) return;
            Heading("equity");
            if(r.GapEquity!=0 || (prior?.GapEquity??0)!=0) Value("restartEquity",p=>p.GapEquity,Rights);
            Value("equityCheck",p=>p.EquityCheck,Rights);
            Value("ebit",p=>p.EBIT,Operations);
            Value("operatingOther",p=>p.OperatingOther,new[]{A.Other});
            Value("noncash",p=>p.NonCash,new[]{A.Depreciation,A.Loss,A.Cost,A.Expense,A.Equipment});
            Value("working",p=>-p.WorkingChange,StockAccounts.Concat(new[]{A.Receivable,A.Prepaid,A.Payable,A.RentDue}).ToArray());
            bool stock=r.StockDifference!=0 || (prior?.StockDifference??0)!=0;
            if(stock) Value("xStockDifference",p=>p.StockDifference,new[]{A.Suspense});
            Value("paidInterest",p=>-p.Interest,new[]{A.Interest});
            Value("fOperating",p=>p.Operating,cash,Flow.Operating);
            Value("addInterest",p=>p.Interest,new[]{A.Interest});
            Value("capex",p=>-p.Capex,new[]{A.Equipment,A.Shop});
            Value("fcff",p=>p.Free,Accounts);
            Value(stock?"xRemainingBridge":"bridge",p=>p.BridgeCheck-p.StockDifference,Accounts);
        }
    }
}
