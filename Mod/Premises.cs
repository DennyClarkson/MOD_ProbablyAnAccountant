using System;
using System.Linq;
using static ProbablyAccountant.L;

namespace ProbablyAccountant
{
    internal static partial class Reader
    {
        static void OpenShop(int day,int span=Period.Week)
        {
            day=Math.Max(1,Math.Min(day,Book.Day));
            Navigate("premises",x=>{
                x.Span=span;
                x.From=Period.Start(day,span);
                x.To=day;
            });
        }

        static void ShopT(A account)
        {
            int from=v.From,to=v.To,span=v.Span;
            Navigate("tDaily",x=>{
                x.From=from; x.To=to; x.Span=span;
                x.SingleAccount=true; x.Account=Array.IndexOf(Accounts,account);
            });
        }

        // The header is printed on both the rent slip and its running journal.
        static void BoundBand(string[] labels,float[] widths,bool right=false)
        {
            Row();
            var strip=ui.CurrentContainer.gameObject.AddComponent<UnityEngine.UI.Image>();
            strip.raycastTarget=false;
            strip.color=Paper.Sea;
            for(int n=0;n<labels.Length;n++)
            {
                Compact("  "+T(labels[n])+"  ",widths[n]);
                ui.Last.SetPreferredSize(widths[n],32);
                var t=ui.Last.text;
                t.name="CSA.Band";
                t.fontStyle=TMPro.FontStyles.Bold;
                if(right || n>=2)
                {
                    t.alignment=TMPro.TextAlignmentOptions.MidlineRight;
                    t.margin=new UnityEngine.Vector4(0,0,9,0);
                }
            }
            End();
        }

        static void RentSlip(ShopTrace s)
        {
            BoundBand(new[]{"rentStart","rentCharge","rentPaid","rentEnd"},new[]{218f,218,218,218},true);
            Row(); Shade(true);
            foreach(var amount in new[]{s.Opening,s.Expense,s.Paid,s.Due})
            {
                Figure(N(amount),218,true);
                ui.Last.text.margin=new UnityEngine.Vector4(0,0,9,0);
                ui.Last.text.fontSizeMax=24;
                ui.Last.text.fontStyle=TMPro.FontStyles.Bold;
                ui.Last.SetPreferredSize(218,38);
            }
            End();
            if(s.Adjustment!=0) Text(T("rentImport",SignedAmount(s.Adjustment)),893,true);
        }
        static string SignedAmount(decimal money)=>(money>0?"+":"")+N(money);

        static void ShopVoucher(int index)
        {
            var e=Book.Journal[index];
            if(!ShopTrace.Relevant(e)) return;
            var s=new ShopTrace(Book,e.Day,e.Day,index+1);
            ui.AddSpace(6);
            Rule(890,1);
            Row();
            Text(T("rentUntil",VoucherId(index)),597,true);
            Button(T("shopWeek"),()=>OpenShop(e.Day),288);
            End();
            if(e.Kind==Kind.Rent || e.Kind==Kind.Grace || e.Kind==Kind.RentPayment ||
                e.Lines.Any(l=>l.Delta(A.RentDue)!=0))
            {
                RentSlip(s);
                if(!s.Gap && e.Kind==Kind.RentPayment) Text(T("rentSettlement"),890);
                else if(e.Kind==Kind.Grace) Text(T("rentGrace"),890);
            }
            else
            {
                Text(T("shopBalance",N(s.Property),N(s.Debt)),890,true);
                Text(T("shopLoanNote"),890);
            }
        }

        // A live quote compares cash on hand with this week's bill. The
        // comparison is informational only and does not post a payment.
        static void RentReminder()
        {
            if(v.To!=Book.Day || Main.Blocked) return;
#if READER_QA
            if(fixture!=null)
            {
                if(v.Page=="preview" || v.Span==1) RentStrip(2,111234.56m,1234.56m);
                return;
            }
#endif
            if(!ReferenceEquals(Book,Main.Current) || !PlayerStore.HasInstance) return;
            var store=PlayerStore.Instance;
            if(store==null || !store.IsPayingRent()) return;
            int days=store.GetRentDayCounter();
            decimal quote=store.GetRentValue();
            if(quote<=0 || days<0 || days>Period.Week || Book.Day>int.MaxValue-days) return;
            foreach(var item in Book.Entries(Book.Day,Book.Day))
                if(item.Kind==Kind.RentPayment || item.Kind==Kind.Grace) return;
            RentStrip(days,quote,Book.Cash);
        }

        static void RentStrip(int days,decimal quote,decimal cash)
        {
            string date=days==0?T("rentToday"):T("day",Book.Day+days);
            string text=T(cash<quote?"upcomingShort":"upcomingDue",date,N(quote),N(Math.Abs(quote-cash)));
            Row();
            var line=OpenRow(TWidth,39,()=>OpenShop(Book.Day),T("rentReminderHint"),true);
            line.Cell("  "+text,TWidth-196,ink:cash<quote?Paper.Rust:Paper.Ink,gap:0,bold:true);
            line.Cell(T("viewLease")+"  ›",196,true,Paper.Sea,gap:0,bold:true);
            line.Show();
            End();
        }

        // Today's contract is quoted only on the live page. The amounts in
        // the receipt and its timeline are always computed from journal lines.
        static void LiveQuote(ShopTrace s)
        {
            if(v.To!=Book.Day || Book!=Main.Current || Main.Blocked) return;
            var store=PlayerStore.Instance;
            if(store==null) return;
            if(!store.IsPayingRent())
            {
                Text(store.isPayingMortgage?T("mortgageStatus",store.mortgageWeekLeft,store.mortgageWeeklyPayment)
                    :T("ownedStatus"),890,true);
                return;
            }
            if(s.PaidToday || s.GraceToday)
            {
                Text(T(s.PaidToday?"rentTodayPaid":"rentGrace"),890,true);
                return;
            }
            int days=store.GetRentDayCounter();
            decimal quote=store.GetRentValue();
            decimal remaining=Book.Cash-quote;
            string date=days==0?T("rentToday"):T("day",Book.Day+days);
            if(remaining<0)
            {
                Text(T("rentShort",date,N(quote),N(Book.Cash),N(-remaining)),890,true);
                ui.Last.text.name="CSA.Warning";
            }
            else Text(T("rentNext",date,N(quote),N(Book.Cash),SignedAmount(remaining)),890,true);
            Hint(T("rentStatus",store.rentValue,store.temporaryRent,days));
        }

        static void Premises()
        {
            var s=new ShopTrace(Book,v.From,v.To);
            LiveQuote(s);
            RentSlip(s);
            if(s.Uncertain) Text(T("shopReview"),890,true);
            bool owns=s.Property!=0 || s.Debt!=0 || s.Funding!=0 || s.Principal!=0 ||
                s.Interest!=0 || s.Outlay!=0;
            if(owns)
            {
                Text(T("shopBalance",N(s.Property),N(s.Debt)),890,true);
                Text(T("shopMoney",N(s.Outlay),N(s.Funding),N(s.Principal),N(s.Interest)),890);
            }
            Row();
            foreach(var a in owns?new[]{A.RentDue,A.Rent,A.Shop,A.Debt,A.Interest}:new[]{A.RentDue,A.Rent,A.Cash})
            {
                Button(T("a"+a),()=>ShopT(a),owns?173:292);
                Hint(T("tView"));
            }
            End();
            if(s.Rows.Count==0)
            {
                Text(T("shopNoRows"),890);
                if(v.Span==Period.Week && Sibling(-1)>0)
                {
                    int last=v.From-1;
                    var recent=new ShopTrace(Book,last-Period.Week+1,last);
                    ui.AddSpace(12);
                    Row();
                    Button(T("shopPrior"),()=>OpenShop(last),244);
                    Compact(Range(last-Period.Week+1,last)+(recent.Gap?" · "+T("coverageGap"):
                        recent.Uncertain?" · "+T("missingShort"):""),635,true);
                    End();
                    RentSlip(recent);
                }
                return;
            }
            var rows=PageIndices(s.Rows.Count,7);
            BoundBand(new[]{"shopEntry","shopWhat","rentCharge","shopCash","rentAfter"},new[]{188f,233,143,147,155});
            foreach(int n in rows)
            {
                var x=s.Rows[n];
                var e=Book.Journal[x.Index];
                void Show()=>Navigate("voucher",q=>q.Selected=x.Index);
                Row(); if((n&1)==1) Shade(false);
                Link(T("day",e.Day)+"  "+VoucherId(x.Index),Show,188);
                string name=Summary(e);
                Link(name,Show,233);
                Hint(name+"  "+Status(e));
                Figure(x.Expense==0?"—":N(x.Expense),143);
                decimal settled=x.Paid+x.Outlay+x.Principal+x.Interest;
                Figure(settled==0?"—":N(settled),147);
                Figure(N(x.Due),155,true);
                ui.Last.text.margin=new UnityEngine.Vector4(0,0,9,0);
                End();
            }
            Rule(890,1);
            Text(T("shopFoot"),890);
            if(owns) Text(T("shopLoanNote"),890);
        }
    }
}
