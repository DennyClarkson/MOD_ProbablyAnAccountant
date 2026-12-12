using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static ProbablyAccountant.L;

namespace ProbablyAccountant
{
    internal static partial class Reader
    {
        static RectTransform indexLeaf;
        static Book indexOwner;
        static string indexLanguage;
        static Button[] sections;

        static void ForgetIndex()
        {
            indexLeaf=null; indexOwner=null; indexLanguage=null;
            sections=null;
            usedRows=0;
            records.Clear();
        }

        static void ResetPage(RectTransform root)
        {
            if(!indexLeaf || indexLeaf.parent!=root || !ReferenceEquals(indexOwner,Book) ||
               indexLanguage!=Language+T("indexDaily") || sections==null || sections.Length!=Menu.Length)
            {
                ForgetIndex();
                CustomUIBuilder.ClearContainer(root);
                return;
            }
            // Only the bound controls to the right change. Remove them from
            // layout and hit testing synchronously before the next layout pass.
            for(int i=0;i<usedRows;i++) records[i].Park();
            usedRows=0;
            for(int i=root.childCount-1;i>=0;i--)
            {
                var child=root.GetChild(i);
                if(child==indexLeaf) continue;
                child.gameObject.SetActive(false);
                child.SetParent(null,false);
                UnityEngine.Object.Destroy(child.gameObject);
            }
        }

        // This leaf is a sibling of the scroll view. The date and index
        // therefore stay visible even at the bottom of a long report.
        static void Contents()
        {
            string current=v.Page=="lotCard"?"lots":v.Page=="voucher" || v.Page=="memoGroup"?"journal":
                v.Page=="account"?"trial":v.Page=="review"?"statements":v.Page=="evidence"?"ratios":v.Page;
            if(indexLeaf)
            {
                for(int i=0;i<Menu.Length;i++)
                    sections[i].name=Menu[i]==current?"CSA.Active":"CSA.Index";
                return;
            }
            sections=new Button[Menu.Length];
            ui.BeginColumn(4,TextAnchor.UpperLeft);
            var leaf=ui.CurrentContainer;
            var layout=leaf.GetComponent<LayoutElement>()??leaf.gameObject.AddComponent<LayoutElement>();
            layout.ignoreLayout=true;
            leaf.anchorMin=leaf.anchorMax=leaf.pivot=new Vector2(0,1);
            leaf.anchoredPosition=new Vector2(26,-18);
            leaf.sizeDelta=new Vector2(174,712);
            for(int i=0;i<Menu.Length;i++)
            {
                if(i==0 || i==3 || i==7)
                {
                    if(i>0) ui.AddSpace(6);
                    Text(T(i==0?"indexDaily":i==3?"indexLedger":"indexAnalysis"),174,true);
                    ui.Last.SetPreferredSize(174,26);
                    ui.Last.text.enableAutoSizing=true;
                    ui.Last.text.fontSizeMin=14;ui.Last.text.fontSizeMax=18;
                    ui.Last.text.enableWordWrapping=false;
                    ui.Last.text.fontStyle=FontStyles.Bold;
                    ui.Last.text.name="CSA.Section";
                }
                string page=Menu[i];
                Button(T(page),()=>{
                    if(page=="premises" && page!=v.Page)
                    {
                        int day=v.Page=="voucher"?Book.Journal[v.Selected].Day:v.To<v.From?Book.Day:v.To;
                        OpenShop(day,v.Span==Period.Month?Period.Month:Period.Week);
                    }
                    else if(page!=v.Page || v.Focus!=null) Navigate(page);
                },172,current==page,true,36);
                sections[i]=ui.Last.button;
            }
            ui.AddSpace(5);
            Button(T("language")+" · "+(Language=="Auto"?T("auto"):Language),
                ()=>{Remember();Main.Switch(false);Render();},172,height:36);
            End();
            indexLeaf=leaf; indexOwner=Book; indexLanguage=Language+T("indexDaily");
        }

        static void GoCurrent(int length)
        {
            Push();
            int account=v.Page=="tDaily"?v.Account:v.Page=="journal"?Math.Max(0,v.Account-1):0;
            v=new View{Page=length==1?"tDaily":"statements",Full=v.Full,
                SingleAccount=length==1 && (v.Page=="tDaily" && v.SingleAccount || v.Page=="journal" && v.Account>0),
                Account=length==1?account:0, Sheet=v.Page=="statements"?v.Sheet:0};
            Current(length);
        }

        static void Toolbar(int to)
        {
            bool period=v.Page!="exportBook" && v.Page!="lotCard" && v.Page!="history" && v.Page!="lots" && v.Page!="voucher" && v.Page!="memoGroup" && v.Page!="notes";
            Row();
            Compact(T(v.Page),308,true);
            var heading=ui.Last.text;
            heading.fontSizeMax=heading.fontSize=27;
            heading.fontStyle=FontStyles.Bold;
            Button(T(Main.LargePrint?"zoomOut":"zoomIn"),()=>{Remember();Main.TogglePrint();Render();},99);
            ui.WithTooltip(T("zoomTip"));
            Button("‹ "+T("back"),()=>{v=Back.Pop();Render();},100,enabled:Back.Count!=0);
            Button(T("bookmark"),()=>{Remember();mark=v.Copy();notice=T("savedMark",T(v.Page));Render();},121);
            Button(T("recall"),()=>{Push();v=mark.Copy();Render();},114,enabled:mark!=null);
            if(mark!=null) ui.WithTooltip(T(mark.Page)+" · "+(mark.Page=="lotCard"?
                ItemNames.At(Book,mark.Filter).Replace("<","(").Replace(">",")"):Range(mark.From,mark.To)));
            if(v.Page!="exportBook")
            {
                Button(T("export"),OpenExport,138);
                ui.WithTooltip(T("exportScope"));
            }
            End();
            Rule(940,2);
            if(Main.Blocked)
            {
                // Keep recovery instructions legible even without an optional
                // warning prefab in the selected game theme.
                Text(T("locked"),918,true);
                ui.Last.text.name="CSA.Warning";
            }
            if(notice!=null && v.Page!="exportBook") {Text(notice,918,true);notice=null;}
            if(!period) return;
            bool live=Live(v.Page);
            int cut=live?v.To:to;
            int last=Book.LastClose(Math.Min(cut,Book.Day-1))?.Seal.Day??0;
            Row();
            Button("‹ "+T("prev"),()=>Browse(-1),96,enabled:Sibling(-1)>0);
            Button(T("next")+" ›",()=>Browse(1),96,enabled:Sibling(1)>0);
            int startWeek=Period.Number(v.From,Period.Week);
            int endWeek=Period.Number(Math.Max(v.From,cut),Period.Week);
            int month=Period.Number(v.From,Period.Month);
            string date=month==Period.Number(Math.Max(v.From,cut),Period.Month)
                ?T("monthly",month)+"  /  "+(endWeek==startWeek?
                    T("weekly",startWeek):T("periodDateRange",startWeek,endWeek)):T("periodMulti");
            string dates=cut<v.From?T(v.Span==Period.Month?"emptyMonth":"emptyWeek"):Range(v.From,cut);
            Compact(date+"     "+dates,493,true);
            if(v.Page=="premises") Button(T("rentLive"),()=>OpenShop(Book.Day),218);
            else if(v.Page=="charts")
                Button(T("allClosed"),()=>{Push();v.From=Book.First;v.To=Book.Day-1;v.Span=Math.Max(1,v.To-v.From+1);
                    v.Matched=v.ChartDay=0;Refresh();},218,enabled:Book.Day>Book.First);
            else if(!live && v.Page!="valuation" && v.Page!="review")
                Button(T(v.Full?"previousFull":"previousSame"),()=>{Remember();v.Full=!v.Full;Render();},218,enabled:v.From>v.Span);
            End();
            Row();
            Button(T("tToday"),()=>GoCurrent(1),167);
            if(v.Page=="premises")
            {
                Button(T("tPerWeek"),()=>OpenShop(v.To),183,v.Span==Period.Week);
                Button(T("tPerMonth"),()=>OpenShop(v.To,Period.Month),188,v.Span==Period.Month);
            }
            else
            {
                Button(T("wtd"),()=>GoCurrent(Period.Week),183);
                Button(T("mtd"),()=>GoCurrent(Period.Month),188);
            }
            if(live && cut==Book.Day) Text(T("open")+"  ·  "+T("day",Book.Day),356,true);
            else if(last!=0) Text(T("cutoff",last),356,true);
            else Text(T("noClose"),356,true);
            End();
            if(!live && cut<v.From && v.Page!="charts")
            {
                Row();
                if(Book.Day>Period.Week)
                    Button(T("lastWeek"),()=>Jump(Period.Start(Book.Day,Period.Week)-Period.Week,Period.Week,"statements"),245);
                if(Book.Day>Period.Month)
                    Button(T("lastMonth"),()=>Jump(Period.Start(Book.Day,Period.Month)-Period.Month,Period.Month,"statements"),245);
                End();
            }
            else if(r!=null && r.Days>0 && !(live && v.To==Book.Day))
            {
                Row();
                if(v.Page!="review") AuditLink(r,v.Span,250);
                Text(PeriodCaption(r,v.Span),v.Page=="review"?880:310,true);
                if(prior!=null && v.Page!="charts" && v.Page!="valuation" && v.Page!="review")
                {
                    string status=prior.Gap?T("coverageGap"):!prior.Verified || prior.BridgeCheck!=0?
                        T("missingShort"):prior.Estimated?T("estShort"):"";
                    string label=T("prior")+"  "+Range(prior.From,prior.To)+(status==""?"":" · "+status);
                    Button(label,()=>ReviewSpan(prior.From,prior.To,v.Span),344,height:33);
                    ui.WithTooltip(T("openPrior"));
                }
                End();
            }
            if(v.From<Book.First || (r==null?Book.HasCloseGap(v.From,to):r.Gap && r.Expected>0))
                Text(T("partialWarning"),920,true);
            Rule(940,1);
        }

        static void RightLabel(string text,float width,bool accent=false)
        {
            Text(text,width,accent);
            ui.Last.text.alignment=TextAlignmentOptions.MidlineRight;
            ui.Last.text.margin=new Vector4(0,0,10,0);
        }

        static void Figure(string value,float width,bool accent=false)
        {
            Text(value,width,accent);
            var t=ui.Last.text;
            t.name="CSA.Figure";
            t.alignment=TextAlignmentOptions.MidlineRight;
            t.margin=new Vector4(0,0,10,0);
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
