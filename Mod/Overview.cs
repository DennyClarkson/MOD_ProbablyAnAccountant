using System;
using System.Linq;
using TMPro;
using static ProbablyAccountant.L;

namespace ProbablyAccountant
{
    internal static partial class Reader
    {
        static void ActivityJournal(ActivityFilter filter,string label=null,A[] accounts=null,Flow? flow=null,bool adjustment=false)
        {
            var selected=v;
            Navigate("journal",x=>{
                x.From=selected.From; x.To=selected.To; x.Span=selected.Span;
                x.SealedOnly=!Live(selected.Page) || selected.SealedOnly;
                x.Matched=selected.Matched;
                x.Activity=filter; x.CashFlow=flow;
                if(accounts==null) return;
                x.Focus=accounts; x.Metric=label; x.Adjustment=adjustment;
            });
        }

        static void CashT()
        {
            if(v.Page=="tDaily" && v.SingleAccount && Accounts[v.Account]==A.Cash)
            {
                int cash=v.Account+1;
                Navigate("journal",x=>x.Account=cash);
                return;
            }
            ShopT(A.Cash);
        }

        static void MoneyStrip(ShopSummary s,Action profitPage=null,int sealDay=0)
        {
            bool visible=s.Days>0;
            void Profit()
            {
                if(profitPage!=null) profitPage();
                else if(v.Page=="tDaily") Navigate(s.Open?"preview":"overview");
                else if(v.Explain) {v.Explain=false; Refresh();}
                else if(s.Open) ActivityJournal(ActivityFilter.Activity,"net",ProbablyAccountant.Book.Income);
                else Navigate("statements");
            }
            Row();
            int symbol=0;
            void Slot(string label,decimal? value,string tip,Action open,bool primary=false)
            {
                string amount=value.HasValue?N(value.Value):"—";
                string hint=label+"   "+amount+"\n"+T(tip);
                var line=OpenRow(222,78,open,hint,false);
                line.Metric(label,amount,value<0?Paper.Rust:Paper.Sea,primary,symbol++);
            }
            // A day slip can be opened from an entire month. Its links
            // always belong to the seal, even when the caller was filtered.
            void Journal(ActivityFilter filter,Flow? flow=null)
            {
                if(sealDay==0) { ActivityJournal(filter,flow:flow); return; }
                Navigate("journal",x=>{
                    x.From=x.To=sealDay; x.Span=1; x.SealedOnly=true;
                    x.Activity=filter; x.CashFlow=flow;
                });
            }
            void Cash() { if(sealDay>0) TraceDay(sealDay,A.Cash); else CashT(); }
            Slot(T("shopReceived"),visible?s.Moves.Received:(decimal?)null,"receivedHint",()=>Journal(ActivityFilter.Received));
            Slot(T("shopPaid"),visible?s.Moves.Paid:(decimal?)null,"paidHint",()=>Journal(ActivityFilter.Paid));
            bool cashPage=v.Page=="tDaily" && v.SingleAccount && Accounts[v.Account]==A.Cash;
            Slot(T(s.Open?"shopCashNow":"cashEnd"),s.Cash,cashPage?"cashListHint":"cashNowHint",Cash);
            string profit=T(s.Profit<0?"resultLoss":s.Profit>0?"resultGain":"shopProfit");
            string mark=s.Provisional || s.Gap?"resultPending":s.Open?"resultOpen":s.Estimated?"estShort":null;
            if(mark!=null) profit+=" · "+T(mark);
            Slot(profit,visible?s.Profit:(decimal?)null,s.Open?"liveHint":"resultHint",Profit,true);
            End();
            if(s.Moves.HasUnknown)
            {
                Row();
                Link(T("unknownMove",N(s.Moves.Unknown.Received),N(s.Moves.Unknown.Paid)),
                    ()=>Journal(ActivityFilter.All,Flow.Unclassified),903);
                End();
            }
        }

        static string Signed(decimal value)=>(value>0?"+":"")+N(value);

        static void IncludeToday()
        {
            int span=v.Span,from=v.From;
            bool explain=v.Explain;
            Navigate("preview",x=>{
                x.From=from; x.To=Book.Day; x.Span=span; x.Matched=0;
                x.Explain=explain; x.Anchor=Book.Day;
            });
        }

        static bool CanIncludeToday=>v.To==Book.Day-1 && (v.Span==Period.Week || v.Span==Period.Month) &&
            v.From==Period.Start(Book.Day,v.Span);

        static void Overview()
        {
            if(v.To<v.From || r!=null && r.Days==0)
            {
                Text(T(v.To>=v.From?"tNoRecords":v.Span==Period.Month?"emptyMonth":
                    v.Span==Period.Week?"emptyWeek":"noClose"),895,true);
                if(v.To<v.From && Book.IsClosed(v.To)) Text(T("lastBalance",v.To,N(r.Cash)),895);
                Text(T("closeGuide"),900);
                Row();
                if(CanIncludeToday) Button(T("includeToday"),IncludeToday,214,true);
                else Button(T("tToday"),()=>Jump(Book.Day,1,"tDaily"),214,true);
                if(Sibling(-1)>0)
                    Button(T(v.Span==Period.Month?"lastMonth":v.Span==Period.Week?"lastWeek":"prev"),
                        ()=>Browse(-1),234);
                if(v.To<v.From && Book.IsClosed(v.To)) Button(T("position"),()=>Navigate("statements",x=>x.Sheet=1),220);
                Button(T("navRent"),()=>OpenShop(Book.Day),196);
                End();
                return;
            }
            var s=new ShopSummary(Book,v.From,v.To,r);
            if(s.Open && OpeningPeriod && !v.Explain)
            {
                OpeningDigest(s);
                return;
            }
            MoneyStrip(s);
            Row();
            Button(T("howProfit"),()=>{if(v.Explain){v.Explain=false;Refresh();}},236,!v.Explain,height:37);
            Button(T("howCash"),ExplainCash,261,v.Explain,height:37);
            if(s.Open) Compact(T("previewNote"),394,true);
            else
            {
                Compact(PeriodCaption(r,v.Span),147,true);
                AuditLink(r,v.Span,235);
            }
            End();
            if(s.Provisional) Compact(T("shopUncertain"),896,true);
            else if(s.Estimated && s.Open) Compact(T("previewEstimate"),896);
            if(v.Explain) CashReasons(s);
            else Results(s);
            if(s.Open) RentReminder();
            Rule(TWidth,1);
            Row();
            if(s.Open)
            {
                bool explain=v.Explain;
                bool weekStart=Book.Day==Book.First || Period.Start(Book.Day,Period.Week)==Book.Day;
                if(OpeningPeriod || v.Span==1 && weekStart)
                    Button(T("openingHome"),()=>Jump(Period.Start(Book.Day,Period.Week),Period.Week,"overview"),271);
                else Button(T("sealedSummary"),()=>Navigate("overview",x=>x.Explain=explain),271);
                Button(T("tDaily"),()=>Section("tDaily"),262);
            }
            else
            {
                bool today=CanIncludeToday;
                if(today) Button(T("includeToday"),IncludeToday,186,true);
                Button(T("statements"),()=>Navigate("statements"),today?183:222);
                Button(T("ratios"),()=>Navigate("ratios"),today?167:222);
                Button(T("journal"),()=>Navigate("journal"),today?184:222);
                Button(T("charts"),()=>Navigate("charts"),today?162:222);
            }
            End();
        }

        static void ExplainCash()
        {
            if(v.Explain) return;
            v.Explain=true;
            Refresh();
        }

        static void CompareProfit(ShopSummary s)
        {
            var state=Navigation.Compare(r,prior);
            string diff;
            if(state==Comparison.Ready || state==Comparison.Unverified)
            {
                var movement=Navigation.ProfitChange(s.Profit,prior.Profit);
                diff=movement.Amount.HasValue?T(movement.Key,N(movement.Amount.Value)):T(movement.Key);
                if(state==Comparison.Unverified) diff+=" · "+T("resultPending");
                else if(s.Estimated || prior.Estimated) diff+=" · "+T("estShort");
            }
            else diff=T(state==Comparison.Unequal?"unequalShort":Navigation.GapDescription(r,prior,true));
            string days=Range(prior.RecordedFrom,prior.To);
            string caption=prior.Profit==0?T("priorEven",days):
                T(prior.Profit<0?"priorLoss":"priorGain",days,N(Math.Abs(prior.Profit)));
            bool toggle=(v.Span==Period.Week || v.Span==Period.Month) && r.Expected<v.Span;
            Row();
            var line=OpenRow(toggle?679:906,37,JumpPrior,caption+"\n"+diff,false);
            line.Cell(caption+"  ›",316,gap:0);
            line.Cell(diff,toggle?363:590,ink:Paper.Sea,gap:0,bold:true);
            line.Show();
            if(toggle) Button(T(v.Full?"useLikeDays":"useFullPeriod"),()=>{v.Full=!v.Full;Refresh();},219);
            End();
        }

        static void Results(ShopSummary s)
        {
            int stripe=0;
            void Component(string key,decimal amount,A[] accounts,bool total=false,bool always=false)
            {
                if(amount==0 && !always && !total) return;
                string label=T(key), money=total?N(amount):Signed(amount);
                void Open()=>ActivityJournal(ActivityFilter.Activity,key,accounts);
                var line=OpenRow(TWidth,36,Open,label+"  "+money+"\n"+T("seeItems"),(stripe++&1)!=0,total);
                line.Cell(label+"   ›",683,ink:total?Paper.Sea:Paper.Ink,gap:0,bold:total);
                line.Cell(money,223,true,bold:total);
                line.Show();
            }
            var a=s.Activity;
            Component("shopSales",s.Revenue,new[]{A.Sales},always:true);
            Component("shopSoldCost",-a[A.Cost],new[]{A.Cost},always:true);
            Component("shopGross",s.Gross,new[]{A.Sales,A.Cost},true);
            Component("shopServices",-a[A.Expense],new[]{A.Expense});
            Component("shopRentCost",-a[A.Rent],new[]{A.Rent});
            Component("aInterest",-a[A.Interest],new[]{A.Interest});
            Component("aLoss",-a[A.Loss],new[]{A.Loss});
            Component("aDepreciation",-a[A.Depreciation],new[]{A.Depreciation});
            Component("aOther",-a[A.Other],new[]{A.Other});
            Component(s.Provisional?"shopTentative":"net",s.Profit,ProbablyAccountant.Book.Income,true);
            if(!s.Open && prior!=null) CompareProfit(s);
            Rule(TWidth,1);
            string difference=T("shopDifference",Signed(s.CashChange),Signed(s.Profit));
            string why=MainDifferences(s);
            var change=OpenRow(TWidth,39,ExplainCash,difference+"\n"+why,false);
            change.Cell(difference,684,ink:Paper.Ink,gap:0,bold:true);
            change.Cell(T("explainChange")+"  ›",222,true,Paper.Sea,gap:0,bold:true);
            change.Show();
            Compact(why,TWidth);
        }

        static string MainDifferences(ShopSummary summary)
        {
            var two=summary.Differences().Where(x=>x.Effect!=0).OrderByDescending(x=>Math.Abs(x.Effect))
                .Take(2).Select(x=>T(x.Key+(x.Effect>0?"Up":"Down"))+" "+N(Math.Abs(x.Effect)));
            string why=string.Join("   ·   ",two);
            return why==""?T("noDifference"):why;
        }

        static void JumpPrior()
        {
            int from=prior.From,to=prior.To,span=v.Span;
            Navigate("overview",x=>{ x.From=from;x.To=to;x.Span=span;x.Matched=x.Full?0:to-from+1; });
        }

        static void CashReasons(ShopSummary s)
        {
            int n=0;
            void AmountRow(string title,decimal amount)
            {
                Row(); Shade(true);
                Compact("  "+title,662,true);
                ui.Last.text.fontStyle=FontStyles.Bold;
                Figure(Signed(amount),238,true);
                End();
            }
            Text(T("whyGuide"),905);
            AmountRow(T("net"),s.Profit);
            foreach(var effect in s.Differences().Where(x=>x.Effect!=0).OrderByDescending(x=>Math.Abs(x.Effect)))
            {
                string title=T(effect.Key+(effect.Effect>0?"Up":"Down")), amount=Signed(effect.Effect);
                void Trace()=>ActivityJournal(ActivityFilter.Activity,effect.Key,effect.Accounts,adjustment:true);
                var row=OpenRow(TWidth,36,Trace,title+"   "+amount+"\n"+T("seeItems"),(n++&1)!=0);
                row.Cell(title+"   ›",683,gap:0);
                row.Cell(amount,223,true);
                row.Show();
            }
            if(n==0) Text(T("noDifference"));
            Rule(TWidth,1);
            AmountRow(T("knownChange"),s.CashChange);
            if(s.Gap) Text(T("cashGap"),900,true);
            else if(s.Cash.HasValue) Text(T("cashMath",N(s.Cash.Value-s.CashChange),
                Signed(s.CashChange),N(s.Cash.Value)),900);
            if(!s.Open)
            {
                Row();
                Button(T("flow"),()=>Navigate("statements",x=>x.Sheet=2),283);
                Button(T("shortBridge"),()=>Navigate("statements",x=>x.Sheet=3),283);
                End();
            }
        }
    }
}
