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
            void Cell(List<(int Index,A Against,decimal Amount)> side,int j)
            {
                if(j>=side.Count) {Text(" ",Side);return;}
                var item=side[j]; var e=Book.Journal[item.Index];
                string info=Summary(e)+"   "+ItemNames.Details(e.Item)+"   "+Status(e);
                void OpenLine()=>Navigate("voucher",x=>x.Selected=item.Index);
                Link(T("tPaired",VoucherId(item.Index),T("day",e.Day),T("a"+item.Against)),OpenLine,Caption);
                ui.WithTooltip(info.Replace("<","(").Replace(">",")"));
                Amount(item.Amount,OpenLine,Number);
                ui.WithTooltip(info.Replace("<","(").Replace(">",")"));
            }
            ui.AddSpace(6);
            Row();
            Text(T("a"+a)+"   /   "+Range(v.From,v.To),544,true);
            ui.Last.text.fontSize=22; ui.Last.text.fontStyle=TMPro.FontStyles.Bold;
            RightLabel(T("tHow"),350);
            End();
            Row();
            Shade(false);
            Text("  "+T("debit"),Caption,true);RightLabel(T("amount")+"  ",Number,true);
            Rule(2,24);
            Text("  "+T("credit"),Caption,true);RightLabel(T("amount")+"  ",Number,true);
            End();
            Rule(Side*2+14,3);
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
                Spine(34); Cell(t.Right,j); End();
            }
            Rule(Side*2+14,1);
            Row();
            Shade(true);
            Amounts(T("tPosted"),t.Dr,false);Spine(28);Amounts(T("tPosted"),t.Cr,false);
            End();
            Pair("end",t.Closing);
            if(v.From-v.Span>=Book.First && Book.IsClosed(v.To-v.Span))
                Pair("tPrevious",new TAccount(Book,a,v.From-v.Span,v.To-v.Span).Closing);
            int pages=Math.Max(1,(n+pageSize-1)/pageSize);
            Row();
            if(v.Offset>0) Button("‹",()=>{v.Offset--;Refresh();},55);
            Text(T("pages",v.Offset+1,pages),150);
            if(v.Offset+1<pages) Button("›",()=>{v.Offset++;Refresh();},55);
            End();
        }
    }
}
