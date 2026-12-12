using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;
using static ProbablyAccountant.L;

namespace ProbablyAccountant
{
    internal static partial class Reader
    {
        static void Rule(float width,float height)
        {
            var go=new GameObject("CSA.Rule",typeof(RectTransform),typeof(Image),typeof(LayoutElement));
            go.transform.SetParent(ui.CurrentContainer,false);
            var rect=(RectTransform)go.transform;
            rect.sizeDelta=new Vector2(width,height);
            var line=go.GetComponent<Image>();
            line.color=new Color32(140,81,55,255); line.raycastTarget=false;
            var layout=go.GetComponent<LayoutElement>();
            layout.preferredWidth=width; layout.preferredHeight=height;
        }
        // Each row has six units of spacing. Overlap the ends of its rule
        // without letting the rule itself increase the row height.
        static void Spine(int height)
        {
            Rule(2,height);
            var holder=ui.CurrentContainer.GetChild(ui.CurrentContainer.childCount-1);
            var line=holder.GetComponent<Image>();
            var child=new GameObject("CSA.Spine",typeof(RectTransform),typeof(Image));
            child.transform.SetParent(holder,false);
            var rect=(RectTransform)child.transform;
            rect.anchorMin=Vector2.zero; rect.anchorMax=Vector2.one;
            rect.offsetMin=new Vector2(0,-6); rect.offsetMax=new Vector2(0,6);
            var stroke=child.GetComponent<Image>();
            stroke.color=line.color; stroke.raycastTarget=false;
        }
        // Split the sheet into two inked headings. The central rule stays at
        // the same x position as the opening balance and every posting.
        static void THeader(bool cash)
        {
            Row();
            var parent=ui.CurrentContainer;
            var band=parent.gameObject.AddComponent<Image>();
            band.raycastTarget=false; band.color=Paper.Rust;
            var left=new GameObject("CSA.Debit",typeof(RectTransform),typeof(Image),typeof(LayoutElement));
            left.transform.SetParent(parent,false);
            left.GetComponent<LayoutElement>().ignoreLayout=true;
            var rect=(RectTransform)left.transform;
            rect.anchorMin=Vector2.zero; rect.anchorMax=new Vector2(.5f,1);
            rect.offsetMin=Vector2.zero; rect.offsetMax=Vector2.zero;
            var ink=left.GetComponent<Image>();
            ink.color=Paper.Sea; ink.raycastTarget=false;
            void Side(string key)
            {
                Compact("  "+T(key),322);
                ui.Last.SetPreferredSize(322,32);
                ui.Last.text.name="CSA.Band";
                ui.Last.text.fontStyle=TMPro.FontStyles.Bold;
                RightLabel(T("amount")+"  ",118);
                ui.Last.text.name="CSA.Band";
            }
            Side(cash?"tDrCash":"debit"); Rule(2,32); Side(cash?"tCrCash":"credit");
            End();
        }

        static void DailyT()
        {
            int chosen=v.From;
            Row();
            ui.AddDropdown(Accounts.Select(a=>T("a"+a)).ToArray(),v.Account,i=>{
                if(v.Account!=i) { v.Account=i; v.Offset=0; Refresh(); }
            });
            ui.Last.SetPreferredSize(300,36).SetFixedWidth(300);
            Text(T("date"),45);
            Action<string> date=s=>chosen=int.TryParse(s,out int d)?d:-1;
            ui.AddInput(T("date"),v.From.ToString(),date,onTyping:date);
            ui.Last.SetPreferredSize(80,36).SetFixedWidth(80);
            void Select(int step)
            {
                if(chosen<1 || chosen>Book.Day){notice=T("tDayError",Book.Day);Render();return;}
                v.Span=step; v.From=Period.Start(chosen,step);
                v.Matched=0; v.SealedOnly=false;
                v.To=Math.Min(Book.Day,v.From+step-1); v.Offset=0; Refresh();
            }
            OnReturn(()=>Select(v.Span==Period.Week || v.Span==Period.Month?v.Span:1));
            foreach(int step in new[]{1,Period.Week,Period.Month})
                Button(T(step==1?"tPerDay":step==Period.Week?"tPerWeek":"tPerMonth"),()=>Select(step),95,v.Span==step);
            Button(T("journal"),()=>{
                var state=v;
                Navigate("journal",x=>{x.From=state.From;x.To=state.To;x.Span=state.Span;x.Account=state.Account+1;});
            },154);
            End();
            if(v.To<Book.First) {Text(T("tOld"));return;}
            var a=Accounts[v.Account];
            var t=new TAccount(Book,a,v.From,v.To);
            const float Side=446, Caption=322, Number=118;
            const int pageSize=6;
            void Amounts(string label,decimal? amount,bool accent)
            {
                if(!amount.HasValue){ Text(" ",Side);return; }
                Text(label,Caption,accent);Figure(N(amount.Value),Number,accent);
            }
            void Pair(string key,decimal balance)
            {
                Row();
                Amounts(T(key),balance>=0?balance:(decimal?)null,true);
                Spine(28);
                Amounts(T(key),balance<0?-balance:(decimal?)null,true);
                End();
            }
            void Cell(List<TAccount.Posting> side,int j)
            {
                if(j>=side.Count) {Text(" ",Side);return;}
                var item=side[j]; var e=Book.Journal[item.Index];
                string details=ItemNames.Details(e.Item,Book,item.Index);
                string name=string.IsNullOrEmpty(item.Item)?details:ItemNames.At(Book,item.Item,item.Index);
                string dateTag=v.From==v.To?"":T("day",e.Day);
                string account=T("a"+item.Against);
                string header=T("tPaired",VoucherId(item.Index),dateTag,account);
                string label=string.IsNullOrEmpty(name)?Summary(e):ItemNames.Brief(name,30);
                string info=(T("day",e.Day)+"   "+Summary(e)+"   "+Status(e)+"\n"+details)
                    .Trim().Replace("<","(").Replace(">",")");
                void OpenLine()=>Navigate("voucher",x=>x.Selected=item.Index);
                Button(header+"\n"+label,OpenLine,Caption,height:46);
                ui.Last.button.name="CSA.Posting";
                ui.WithTooltip(info);
                Button(N(item.Amount),OpenLine,Number,height:46);
                ui.Last.button.name="CSA.Number";
                ui.WithTooltip(info);
            }
            ui.AddSpace(6);
            Row();
            Text(T("a"+a)+"   /   "+Range(v.From,v.To),544,true);
            ui.Last.text.fontSize=22; ui.Last.text.fontStyle=TMPro.FontStyles.Bold;
            RightLabel(T("tHow"),350);
            End();
            THeader(a==A.Cash);
            Pair("begin",t.Open);
            int n=Math.Max(t.Left.Count,t.Right.Count);
            v.Offset=Math.Min(v.Offset,Math.Max(0,(n-1)/pageSize));
            int shown=Math.Min(n-v.Offset*pageSize,pageSize);
            for(int k=0;k<Math.Max(3,shown);k++)
            {
                int j=k+v.Offset*pageSize;
                Row();
                if((k&1)!=0) Shade(false);
                if(n==0 && k==0) Text(T("tNo"),Side);
                else Cell(t.Left,j);
                Spine(n==0?34:46); Cell(t.Right,j); End();
            }
            Rule(Side*2+14,1);
            Row();
            Shade(true);
            string posted=T(n>pageSize?"tFullPosted":"tPosted");
            Amounts(posted,t.Dr,false);Spine(28);Amounts(posted,t.Cr,false);
            End();
            Pair("end",t.Closing);
            if(v.From-v.Span>=Book.First && Book.IsClosed(v.To-v.Span) && v.To-v.Span!=v.From-1)
                Pair("tPrevious",Book.LastClose(v.To-v.Span).End[a]);
            int pages=Math.Max(1,(n+pageSize-1)/pageSize);
            Row();
            PageControls(pages);
            if(a==A.Rent || a==A.RentDue || a==A.Debt || a==A.Shop || a==A.Interest)
                Button(T("shopWeek"),()=>OpenShop(v.To),244);
            End();
            ui.AddSpace(4);
            Rule(Side*2+14,1);
            Row();
            if(a==A.Cash && t.NonCash>0)
            {
                Button(T("tNonCash",t.NonCash),()=>Navigate("journal",x=>x.CashFlow=Flow.None),Side);
                ui.WithTooltip(T("tNonCashTip"));
            }
            else Compact(" ",Side);
            decimal diff=t.Dr-t.Cr;
            RightLabel(T(a==A.Cash?"tNetCash":diff>0?"tNetDr":diff<0?"tNetCr":"tNeutral"),Caption+8);
            Figure((a==A.Cash && diff>0?"+":"")+N(a==A.Cash?diff:Math.Abs(diff)),Number,true);
            if(a==A.Cash) ui.WithTooltip(T("tDeltaHint"));
            End();
        }
    }
}
