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
        static bool indexDaily, indexExpanded;
        static int indexSelection=-1;

        static void ForgetIndex()
        {
            indexLeaf=null; indexOwner=null; indexLanguage=null;
            sections=null; more=null;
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
        const int AdvancedStart=7, SettingsIndex=11;
        static Button more;

        static void Contents(bool daily)
        {
            string current=v.Page=="lotCard"?"lots":v.Page=="voucher" || v.Page=="memoGroup"?"journal":
                v.Page=="account"?"trial":v.Page=="review"?"statements":v.Page=="evidence"?"ratios":
                v.Page=="preview"?"overview":v.Page;
            bool fresh=!indexLeaf;
            if(fresh)
            {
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
                    if(i==0 || i==4)
                    {
                        if(i>0) ui.AddSpace(8);
                        Text(T(i==0?"deskDaily":"deskResults"),174,true);
                        ui.Last.SetPreferredSize(174,28);
                        var heading=ui.Last.text;
                        heading.enableAutoSizing=true;
                        heading.fontSizeMin=14;heading.fontSizeMax=18;
                        heading.enableWordWrapping=false;
                        heading.fontStyle=FontStyles.Bold;
                        Paper.Chapter(heading,i==0);
                    }
                    if(i==AdvancedStart)
                    {
                        ui.AddSpace(8);
                        Button(T("moreReports"),ToggleReports,172,height:36);
                        more=ui.Last.button;
                    }
                    if(i==SettingsIndex) ui.AddSpace(8);
                    string page=Menu[i];
                    string title=page=="journal"?T("navJournal"):page=="lots"?T("navLots"):
                        page=="premises"?T("navRent"):page=="notes"?T("navSettings"):T(page);
                    Button(title,()=>Section(page),172,current==page,true,36);
                    sections[i]=ui.Last.button;
                }
                End();
                indexLeaf=leaf; indexOwner=Book; indexLanguage=Language+T("indexDaily");
            }
            int selectedIndex=Array.IndexOf(Menu,current);
            bool expand=v.Advanced;
            if(!fresh && indexSelection==selectedIndex && indexDaily==daily && indexExpanded==expand) return;
            for(int i=0;i<Menu.Length;i++)
            {
                var link=sections[i];
                if((fresh || expand!=indexExpanded) && i>=AdvancedStart && i<SettingsIndex)
                    link.gameObject.SetActive(expand);
                if(!fresh && i!=selectedIndex && i!=indexSelection) continue;
                link.name=i==selectedIndex?"CSA.Chosen":"CSA.Index";
                if(!fresh) Paper.ButtonInk(link,daily);
            }
            if(fresh || expand!=indexExpanded)
                more.GetComponentInChildren<TextMeshProUGUI>(true).text=T(expand?"lessReports":"moreReports");
            more.name=!expand && selectedIndex>=AdvancedStart && selectedIndex<SettingsIndex?"CSA.Active":"CSA.Control";
            if(fresh) Paper.Letter(indexLeaf,daily);
            else Paper.ButtonInk(more,daily);
            indexSelection=selectedIndex;
            indexExpanded=expand;
            indexDaily=daily;
        }

        static void ToggleReports()
        {
            // Only the index grows. Rebuilding the other leaf here used to
            // discard unfinished search text, chart hover and scroll state.
            if(!indexLeaf || !ReferenceEquals(indexOwner,Book)) return;
            v.Advanced=!v.Advanced;
            Contents(indexDaily);
        }

        static void Section(string page)
        {
            if(page==v.Page && v.Focus==null)
            {
                if(page=="tDaily" && v.SingleAccount) Navigate("tDaily");
                else if(page=="journal" && (HasFilters || v.Until>0 || v.Filters)) ClearFilters();
                return;
            }
            if(page=="overview" && v.Page=="preview" && OpeningPeriod && !v.Explain) return;
            if(page=="premises")
            {
                int eventDay=EntryDay(v);
                int day=eventDay!=0?eventDay:!Dated(v.Page) || v.To<v.From?Book.Day:v.To;
                OpenShop(day,eventDay==0 && Dated(v.Page) && v.Span==Period.Month?Period.Month:Period.Week);
                return;
            }
            var previous=v;
            Navigate(page,x=>{
                // A tap on the index starts a section. In contrast, amount
                // links inside a statement retain their exact source limits.
                if(!Dated(previous.Page) && !Live(page) && Dated(page))
                {
                    int day=EntryDay(previous);
                    if(day>0 && day<Book.Day) { x.From=x.To=day;x.Span=1; }
                    else
                    {
                        x.Span=Period.Week;
                        (x.From,x.To)=Navigation.PeriodAt(Book.Day,x.Span,Book.Day,false);
                    }
                }
                else if(page=="tDaily" && previous.Page=="journal")
                {
                    x.Account=previous.Account>0?previous.Account-1:previous.Focus?.Length==1?
                        Array.IndexOf(Accounts,previous.Focus[0]):-1;
                    x.SingleAccount=x.Account>=0;
                }
                else if(page=="journal" && previous.Page=="tDaily" && previous.SingleAccount) x.Account=previous.Account+1;
                // Opening a report from the index on Monday should go to
                // the last actual report. An explicitly selected empty date
                // is still available from the date bar.
                if(page!="overview" && Dated(page) && !Live(page) && x.To<x.From &&
                    Navigation.OpeningPeriod(x.From,x.To,x.Span,Book.First,Book.Day))
                {
                    int priorStart=Navigation.PreviousStart(Book,x.Span);
                    if(priorStart>0) x.From=priorStart;
                }
                int slot=Array.IndexOf(Menu,page);
                x.Advanced=slot>=AdvancedStart && slot<SettingsIndex;
            });
        }

        static string BookmarkLabel(View page)
        {
            if(page==null) return T("noBookmark");
            int day=EntryDay(page);
            if(day!=0)
                return T("day",day)+"  ·  "+VoucherId(page.Selected)+"  ·  "+Summary(Book.Journal[page.Selected]);
            string title=page.Page=="notes"?T(HelpTopics[page.Sheet]):T(page.Page);
            if(page.Page=="lotCard") return title+"  ·  "+ItemNames.Brief(ItemNames.At(Book,page.Filter),36);
            if(!Dated(page.Page) && page.Page!="exportBook") return title;
            string period=page.To<page.From?T("noClose"):Range(page.From,page.To);
            if(page.Page=="tDaily" && page.SingleAccount && page.Account>=0 && page.Account<Accounts.Length)
                title=T("a"+Accounts[page.Account])+"  ·  "+title;
            if(page.Page=="journal" && page.Metric!=null) title=T(page.Metric);
            return title+"  ·  "+period;
        }

        static void Toolbar(int to)
        {
            Row();
            Compact(T(v.Page=="notes"?"navSettings":v.Page=="preview" && v.To<Book.Day?"overview":v.Page),365,true);
            var heading=ui.Last.text;
            heading.fontSizeMax=heading.fontSize=27;
            heading.fontStyle=FontStyles.Bold;
            Button("‹ "+T("back"),()=>{v=Back.Pop();Render();},123,enabled:Back.Count!=0);
            Button(T(Main.LargePrint?"zoomOut":"zoomIn"),()=>{Remember();Main.TogglePrint();Render();},114);
            Hint(T("zoomTip"));
            Button(T("bookmarks"),()=>{Remember();v.Bookmarks=!v.Bookmarks;v.Dates=false;Render();},133,v.Bookmarks);
            if(v.Page!="exportBook")
            {
                Button(T("export"),OpenExport,164);
                Hint(T("exportScope"));
            }
            End();
            Rule(940,2);
            if(v.Bookmarks)
            {
                Row();
                Button(T("bookmark"),()=>{
                    Remember();v.Bookmarks=false;mark=v.Copy();notice=T("savedMark",BookmarkLabel(mark));Render();
                },162);
                Button(T("recall"),()=>{v.Bookmarks=false;Push();v=mark.Copy();Render();},155,enabled:mark!=null);
                Compact(BookmarkLabel(mark),580);
                End();
            }
            if(Main.Blocked)
            {
                Text(T("locked"),918,true);
                ui.Last.text.name="CSA.Warning";
            }
            if(notice!=null && v.Page!="exportBook") {Text(notice,918,true);notice=null;}
            if(!Dated(v.Page)) return;
            PeriodBar(to);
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
            ui.Last.button.name="CSA.Inline";
            ui.Last.text.alignment=TextAlignmentOptions.MidlineLeft;
        }
    }
}
