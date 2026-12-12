using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static ProbablyAccountant.L;

namespace ProbablyAccountant
{
    internal static partial class Reader
    {
        // This leaf is a sibling of the scroll view. The date and index
        // therefore stay visible even at the bottom of a long report.
        static void Contents()
        {
            ui.BeginColumn(6,TextAnchor.UpperLeft);
            var leaf=ui.CurrentContainer;
            var layout=leaf.GetComponent<LayoutElement>()??leaf.gameObject.AddComponent<LayoutElement>();
            layout.ignoreLayout=true;
            leaf.anchorMin=leaf.anchorMax=leaf.pivot=new Vector2(0,1);
            leaf.anchoredPosition=new Vector2(26,-18);
            leaf.sizeDelta=new Vector2(174,712);
            string current=v.Page=="voucher"?"journal":v.Page=="account"?"trial":v.Page;
            for(int i=0;i<Menu.Length;i++)
            {
                if(i==0 || i==3 || i==6)
                {
                    if(i>0) ui.AddSpace(6);
                    Text(T(i==0?"indexDaily":i==3?"indexLedger":"indexAnalysis"),174,true);
                    ui.Last.SetPreferredSize(174,26);
                    ui.Last.text.enableAutoSizing=true;
                    ui.Last.text.fontSizeMin=14;ui.Last.text.fontSizeMax=18;
                    ui.Last.text.enableWordWrapping=false;
                    ui.Last.text.fontStyle=FontStyles.Bold;
                }
                string page=Menu[i];
                Button(T(page),()=>{if(page!=v.Page || v.Focus!=null) Navigate(page);},
                    172,current==page,true,38);
            }
            ui.AddSpace(5);
            Button(T("language")+" · "+(Language=="Auto"?T("auto"):Language),
                ()=>{Remember();Main.Switch(false);Render();},172,height:36);
            End();
        }

        static void GoCurrent(int length)
        {
            Push();
            v=new View{Page=length==1?"tDaily":"statements",Full=v.Full};
            Current(length);
        }

        static void Toolbar(int to)
        {
            bool period=v.Page!="history" && v.Page!="lots" && v.Page!="voucher" && v.Page!="notes";
            Row();
            Text(T(v.Page),413,true);
            var heading=ui.Last.text;
            heading.fontSize=27;
            heading.fontStyle=FontStyles.Bold;
            Button("‹ "+T("back"),()=>{v=Back.Pop();Render();},100,enabled:Back.Count!=0);
            Button(T("bookmark"),()=>{Remember();mark=v.Copy();notice=T("savedMark",T(v.Page));Render();},121);
            Button(T("recall"),()=>{Push();v=mark.Copy();Render();},114,enabled:mark!=null);
            if(mark!=null) ui.WithTooltip(T(mark.Page)+" · "+Range(mark.From,mark.To));
            if(period)
            {
                Button(T("export"),Export,138,enabled:v.From<=v.To);
                ui.WithTooltip(T("exportScope"));
            }
            End();
            Rule(940,2);
            if(Main.Blocked) ui.AddWarning(T("locked"));
            if(notice!=null) {Text(notice,918,true);notice=null;}
            if(!period) return;
            bool live=Live(v.Page);
            int cut=live?v.To:to;
            int last=Book.LastClose(Math.Min(cut,Book.Day-1))?.Seal.Day??0;
            Row();
            Button("‹ "+T("prev"),()=>Browse(-1),96,enabled:Sibling(-1)>0);
            Button(T("next")+" ›",()=>Browse(1),96,enabled:Sibling(1)>0);
            string date=T("monthly",Period.Number(v.From,Period.Month))+"  /  "+
                T("weekly",Period.Number(v.From,Period.Week));
            string dates=cut<v.From?T(v.Span==Period.Month?"emptyMonth":"emptyWeek"):Range(v.From,cut);
            Text(date+"     "+dates,493,true);
            if(!live && v.Page!="charts" && v.Page!="valuation")
                Button(T(v.Full?"previousFull":"previousSame"),()=>{Remember();v.Full=!v.Full;Render();},218,enabled:v.From>v.Span);
            End();
            Row();
            Button(T("tToday"),()=>GoCurrent(1),167);
            Button(T("wtd"),()=>GoCurrent(Period.Week),183);
            Button(T("mtd"),()=>GoCurrent(Period.Month),188);
            if(live && cut==Book.Day) Text(T("open")+"  ·  "+T("day",Book.Day),356,true);
            else if(last!=0) Text(T("cutoff",last),356,true);
            else Text(T("noClose"),356,true);
            End();
            if(!live && cut<v.From)
            {
                Row();
                if(Book.Day>Period.Week)
                    Button(T("lastWeek"),()=>Jump(Period.Start(Book.Day,Period.Week)-Period.Week,Period.Week,"statements"),245);
                if(Book.Day>Period.Month)
                    Button(T("lastMonth"),()=>Jump(Period.Start(Book.Day,Period.Month)-Period.Month,Period.Month,"statements"),245);
                End();
            }
            else if(r.Days>0 && !(live && v.To==Book.Day))
            {
                Row();
                string state=T(r.Complete && r.Days==v.Span?"full":"partial")+" · "+
                    T(r.Verified?"verified":"pending")+(r.Estimated?" · "+T("estimated"):"");
                Text(state,568,true);
                if(prior!=null && v.Page!="charts" && v.Page!="valuation")
                    Text(T("prior")+"  "+Range(prior.From,prior.To)+(prior.Gap?" · "+T("partial"):""),345);
                End();
            }
            if((r.Gap && r.Expected>0) || v.From<Book.First)
                Text(T("partialWarning"),920,true);
            Rule(940,1);
        }

        static void RightLabel(string text,float width,bool accent=false)
        {
            Text(text,width,accent);
            ui.Last.text.alignment=TextAlignmentOptions.MidlineRight;
        }

        static void Figure(string value,float width,bool accent=false)
        {
            Text(value,width,accent);
            var t=ui.Last.text;
            t.name="CSA.Figure";
            t.alignment=TextAlignmentOptions.MidlineRight;
            t.enableAutoSizing=true; t.fontSizeMin=13;t.fontSizeMax=19;
            t.enableWordWrapping=false;
        }

        static void Amount(decimal amount,Action click,float width)
        {
            Button(N(amount),click,width);
            ui.Last.button.name="CSA.Number";
        }

        static void Link(string title,Action click,float width)
        {
            Button(title,click,width);
            ui.Last.button.name="CSA.Link";
            ui.Last.text.alignment=TextAlignmentOptions.MidlineLeft;
        }
    }
}
