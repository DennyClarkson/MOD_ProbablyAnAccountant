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
        static void DailyT()
        {
            int chosen=v.From;
            Row();
            ui.AddDropdown(Accounts.Select(a=>T("a"+a)).ToArray(),v.Account,i=>{
                if(v.Account!=i) { v.Account=i; v.Offset=0; Render(); }
            });
            ui.Last.SetPreferredSize(260,34);
            ui.AddInput(T("date"),v.From.ToString(),s=>{if(int.TryParse(s,out int d)) chosen=d;},
                onTyping:s=>{if(int.TryParse(s,out int d)) chosen=d;});
            ui.Last.SetPreferredSize(80,30);
            foreach(int step in new[]{1,Period.Week,Period.Month})
                Button(T(step==1?"tPerDay":step==Period.Week?"tPerWeek":"tPerMonth"),()=>{
                    v.Span=step; v.From=Period.Start(Math.Max(1,Math.Min(chosen,Book.Day)),step);
                    v.To=Math.Min(Book.Day,v.From+step-1); v.Offset=0; Render();
                },94,v.Span==step);
            Button(T("journal"),()=>{
                var state=v;
                Navigate("journal",x=>{x.From=state.From;x.To=state.To;x.Span=state.Span;x.Account=state.Account+1;});
            },130);
            End();
            if(v.To<Book.First) {Text(T("tOld"));return;}
            var a=Accounts[v.Account];
            var t=new TAccount(Book,a,v.From,v.To);
            Text(T("a"+a)+"   ·   "+Range(v.From,v.To)+"     "+T("tDetail"),910,true);
            void Pair(string left,string right,bool accent=false)
            {
                Row(); Text(left,440,accent); Rule(2,25); Text(right,440,accent); End();
            }
            void Bal(string key,decimal amount)
            {
                var txt=T("tBalance",T(key),N(Math.Abs(amount)));
                Pair(amount>=0?txt:" ",amount<0?txt:" ",true);
            }
            Row(); Text(T("debit"),448,true); Text(T("credit"),436,true); End();
            Rule(894,2); Bal("begin",t.Open);
            int n=Math.Max(t.Left.Count,t.Right.Count);
            const int pageSize=6;
            v.Offset=Math.Min(v.Offset,Math.Max(0,(n-1)/pageSize));
            void Cell(List<(int Index,A Against,decimal Amount)> side,int j)
            {
                if(j>=side.Count) { Text(" ",440); return; }
                var item=side[j]; var e=Book.Journal[item.Index];
                Button(T("tLine",VoucherId(item.Index),T("day",e.Day),T("a"+item.Against),N(item.Amount)),
                    ()=>Navigate("voucher",x=>x.Selected=item.Index),440);
                ui.WithTooltip(Summary(e)+"   "+e.Item+"   "+Status(e));
            }
            for(int j=v.Offset*pageSize;j<Math.Min(n,(v.Offset+1)*pageSize);j++)
            {
                Row(); Cell(t.Left,j); Rule(2,32); Cell(t.Right,j); End();
            }
            if(n==0) Pair(T("tNo")," ");
            Rule(894,1);
            Pair(T("tBalance",T("tPosted"),N(t.Dr)),T("tBalance",T("tPosted"),N(t.Cr)));
            Bal("end",t.Closing);
            if(v.From-v.Span>=Book.First)
                Bal("tPrevious",new TAccount(Book,a,v.From-v.Span,v.To-v.Span).Closing);
            int pages=Math.Max(1,(n+pageSize-1)/pageSize);
            Row();
            if(v.Offset>0) Button("‹",()=>{v.Offset--;Render();},55);
            Text(T("pages",v.Offset+1,pages),150);
            if(v.Offset+1<pages) Button("›",()=>{v.Offset++;Render();},55);
            End();
        }
    }
}
