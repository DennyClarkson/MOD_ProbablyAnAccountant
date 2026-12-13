using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static ProbablyAccountant.L;

namespace ProbablyAccountant
{
    internal static partial class Reader
    {
        static readonly A[] StockAccounts=StatementLayout.Stock;
        static readonly A[] Assets=StatementLayout.Assets;
        static readonly A[] Rights=StatementLayout.Rights;
        static readonly A[] Operations=StatementLayout.Operations;
        static void Focus(A[] accounts,Report forPeriod=null,string key=null,Func<Report,decimal> read=null,int stride=0)
        {
            var span=forPeriod??r;
            Navigate("trial",x=>{
                x.Focus=accounts.Intersect(Accounts).ToArray();x.From=span.From;x.To=span.To;
                x.Metric=key; x.ReadMetric=read;
                if(stride>0) x.Span=stride;
                x.Matched=x.Full?0:span.Expected;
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
            int i=0;
            foreach(var a in keys)
            {
                string name=T("a"+a);
                var line=OpenRow(919,36,()=>Navigate("account",x=>x.Focus=new[]{a}),
                    T("ledgerAccountHint",name), (i++&1)!=0);
                line.Cell(name+"   ›",274);
                line.Cell(N(r.Opening[a]),123,true);
                line.Cell(N(r.Debit[a]),123,true);
                line.Cell(N(r.Credit[a]),123,true);
                line.Cell(N(r.End[a]),123,true,bold:true);
                line.Cell(prior==null?"—":N(prior.End[a]),123,true);
                line.Show();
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
            Bal("begin",new PairedLedger.Balance(r.Opening,a));
            foreach(int i in display) TPosting(refs[i],true,(i&1)!=0);
            Rule(TWidth,1);
            PostingTotals(r.Debit[a],r.Credit[a],refs.Count>6);
            Bal("end",new PairedLedger.Balance(r.End,a));
            if(prior!=null) Bal("tPrevious",new PairedLedger.Balance(prior.End,a));
            End();
            Compact(T("tAccountNote"),TWidth);
        }
        static void Shade(bool total)
        {
            var bg=ui.CurrentContainer.gameObject.AddComponent<UnityEngine.UI.Image>();
            bg.raycastTarget=false;
            bg.color=total?new UnityEngine.Color32(55,103,83,43):new UnityEngine.Color32(125,80,38,19);
        }
        // The period can come from either a statement column or an archive
        // row. Keep the calendar stride and omit non-operating transfers.
        static void ProfitJournal(Report period,string metric,A[] accounts,int stride=0)
        {
            Navigate("journal",x=>{
                x.From=period.From; x.To=period.To; x.SealedOnly=true;
                x.Matched=x.Full?0:period.Expected;
                if(stride>0) x.Span=stride;
                x.Activity=ActivityFilter.Activity; x.Metric=metric; x.Focus=accounts;
            });
        }

        static void StatementDetail(int sheet,StatementLine line,Report period)
        {
            if(line.Movement.HasValue)
            {
                FlowJournal(period,line.Movement.Value,filter:line.Filter);
                return;
            }
            if(sheet==0)
            {
                // Profit contributions exclude opening and closing transfers.
                // Show the signed effect on profit, like the shop summary.
                ProfitJournal(period,line.Key,line.Accounts);
                return;
            }
            if(sheet==1 && line.Individual && period.Days>0)
            {
                Navigate("account",x=>{
                    x.Focus=line.Accounts; x.From=period.From; x.To=period.To;
                    x.Matched=x.Full?0:period.Expected;
                });
                return;
            }
            Focus(line.Accounts,period,line.Key,line.Read);
        }

        const int StatementWidth=902,StatementFigure=171;
        static void StatementHeading(Report now,Report earlier)
        {
            var comparison=Navigation.Compare(now,earlier);
            if(comparison==Comparison.Incomplete)
                Text(T(Navigation.GapDescription(now,earlier)),897,true);
            else if(comparison==Comparison.Unequal || comparison==Comparison.Unverified)
                Text(T(comparison==Comparison.Unequal?"compareLength":"compareCheck"),897,true);
            const int width=StatementWidth,figure=StatementFigure;
            int nameWidth=width-figure*(earlier==null?1:3);
            Row();
            Compact(T(earlier==null?"statementOpen":"statementOpenTwo"),nameWidth,true);
            RightLabel(T("current"),figure-6,true);
            if(earlier!=null) {RightLabel(T("prior"),figure-6,true); RightLabel(T("diff"),figure-6,true);}
            End();
            Rule(width,2);
        }

        static void StatementRows(RectTransform holder,int sheet,Report now,Report earlier)
        {
            const int width=StatementWidth,figure=StatementFigure;
            int nameWidth=width-figure*(earlier==null?1:3);
            var comparison=Navigation.Compare(now,earlier);
            bool difference=comparison==Comparison.Ready || comparison==Comparison.Unverified;
            string here=now.Days>0?"    "+Range(now.RecordedFrom,now.To):"";
            string there=earlier==null?"":"    "+Range(earlier.RecordedFrom,earlier.To);
            string help=T(sheet==0?"statementEffect":earlier==null?"statementOpen":"statementOpenTwo");
            int number=0;
            foreach(var line in StatementLayout.Sheets[sheet])
            {
                if(!line.Show(now,earlier,legacy,v.AllLines)) continue;
                var value=line.Read(now);
                var old=earlier==null?0:line.Read(earlier);
                string label=T(line.Key);
                string amount=N(value),before=earlier==null?null:N(old);
                string hint=label+"    "+amount+here;
                if(earlier!=null) hint+="\n"+T("prior")+"    "+before+there;
                hint+="\n"+help;
                Action action=()=>StatementDetail(sheet,line,now);
                bool stripe=(number&1)!=0;
                RecordRow record;
                if(number>=usedRows) record=OpenRow(width,36,action,hint,stripe,line.Total,holder);
                else
                {
                    record=records[number];
                    record.Replace(action,hint,stripe,line.Total);
                }
                number++;
                record.Cell(label+"   ›",nameWidth,ink:line.Total?Paper.Sea:Paper.Ink,gap:0,bold:line.Total);
                record.Cell(amount,figure,true,gap:0,bold:line.Total);
                if(earlier!=null)
                {
                    record.PriorCell(before,figure,()=>StatementDetail(sheet,line,earlier),line.Total);
                    record.Cell(difference?Signed(value-old):"—",figure,true,gap:0);
                }
                record.Show();
            }
            while(usedRows>number) records[--usedRows].Park();
        }

        static string StatementCaption(int sheet)
        {
            if(sheet==1 && r.CountedBalance!=0)
                return T("statementCounts",N(r.CountedBalance),N(r.RemainingPosition));
            if(sheet==1)
                return r.PositionCheck==0?T("statementIdentity",N(r.Assets),N(r.Liabilities),N(r.Equity)):
                    T("positionCheck")+"  "+N(r.PositionCheck);
            if(sheet==2 && !r.Gap) return T("cashMath",N(r.Opening[A.Cash]),Signed(r.Cash-r.Opening[A.Cash]),N(r.Cash));
            if(sheet==2 || sheet==3) return T("shopDifference",Signed(r.Activity[A.Cash]),Signed(r.Profit));
            return T("autoSummary",N(r.Revenue),N(r.Profit),N(r.Cash));
        }

        static void Statements()
        {
            if(r.Days==0 && (r.Gap || r.To<Book.First || r.Expected>0)) { Text(T("none")); return; }
            var owner=ui;
            var view=v;
            var book=Book;
            var now=r;
            var earlier=prior;
            var closed=book.LastClose(book.Day-1);
            int day=book.Day;
            string language=Language+T("indexDaily");
            var tabs=new Button[4];
            Button expand=null;
            TextMeshProUGUI summary=null;
            RectTransform holder=null;
            string Caption()=>StatementCaption(v.Sheet)+"   ›";
            string Fold()=>T(v.AllLines?"statementCompact":"statementExpand");
            void Expand()
            {
                Button(Fold(),()=>Turn(v.Sheet,true),255,v.AllLines);
                expand=ui.Last.button;
                Hint(T("statementScope"));
            }
            void ShowTab(Button tab,bool selected)
            {
                tab.name=selected?"CSA.Active":"CSA.Control";
                Paper.ButtonInk(tab,false);
            }
            void Turn(int sheet,bool fold)
            {
                if(!ReferenceEquals(owner,ui) || !ReferenceEquals(view,v) || !holder || !expand) return;
                int last=v.Sheet;
                if(!fold && last==sheet) return;
                if(fold) v.AllLines=!v.AllLines;
                else v.Sheet=sheet;
                // Rebind only the table. A different save, date, language
                // or rebuilt seal invalidates the headings and comparisons.
                if(!ReferenceEquals(Book,book) || book.Day!=day || !ReferenceEquals(closed,book.LastClose(day-1)) ||
                    Language+T("indexDaily")!=language || !scroll || !scroll.content)
                {Refresh();return;}
                if(fold)
                {
                    expand.GetComponentInChildren<TextMeshProUGUI>(true).text=Fold();
                    ShowTab(expand,v.AllLines);
                }
                else
                {
                    ShowTab(tabs[last],false);
                    ShowTab(tabs[sheet],true);
                    summary.text=Caption();
                    Paper.Typeface(summary);
                }
                StatementRows(holder,now.Days==0?1:sheet,now,earlier);
                scroll.StopMovement();
                var body=scroll.content;
                body.anchoredPosition=new Vector2(body.anchoredPosition.x,0);
                v.Scroll=1;
            }
            if(r.Days>0)
            {
                Row(); Shade(true);
                Link(Caption(),()=>{
                    if(v.Sheet==1) Navigate("trial");
                    else Navigate("overview",x=>x.Explain=view.Sheet>=2);
                },630);
                summary=ui.Last.text;
                Expand();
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
                    Button(T(sheets[i]),()=>Turn(page,false),221,i==v.Sheet,height:38);
                    tabs[i]=ui.Last.button;
                }
                End();
            }
            else
            {
                Row(); Shade(true);
                Compact(T("closedPositionAt")+" "+r.To,422,true);
                Button(T("tToday"),()=>Jump(Book.Day,1,"tDaily"),202);
                Expand();
                End();
            }
            StatementHeading(now,earlier);
            holder=ui.CurrentContainer;
            StatementRows(holder,now.Days==0?1:v.Sheet,now,earlier);
        }
    }
}
