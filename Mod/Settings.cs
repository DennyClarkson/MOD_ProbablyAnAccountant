using System;
using TMPro;
using static ProbablyAccountant.L;

namespace ProbablyAccountant
{
    internal static partial class Reader
    {
        static readonly string[] HelpTopics={"helpGuide","helpRules","helpCosts","helpAdvanced"};

        // Each choice names its destination. Clicking the selected one never
        // saves config, rebuilds the desk, or scrolls to a different section.
        static void Settings()
        {
            void Option(string label,int width,bool selected,Action change)
            {
                Button(label,()=>{
                    if(selected) return;
                    change();
                    Refresh();
                },width,selected,height:42);
            }
            Row();
            TLabel(T("language"),180,42,accent:true);
            Option(T("auto"),236,Language=="Auto",()=>Main.ChooseLanguage("Auto"));
            Option(T("langZh"),236,Language=="简体中文",()=>Main.ChooseLanguage("简体中文"));
            Option(T("langEn"),236,Language=="English",()=>Main.ChooseLanguage("English"));
            End();
            Row();
            TLabel(T("helpEntrance"),180,42,accent:true);
            Option(T("calendar"),357,!Main.Desktop,()=>Main.ChooseEntrance(false));
            Option(T("desktop"),357,Main.Desktop,()=>Main.ChooseEntrance(true));
            End();
            TLabel(Main.Desktop?T("helpDesk"):T("helpCalendar",T("tab")),TWidth,34);
            Rule(TWidth,1);
            Row();
            for(int i=0;i<HelpTopics.Length;i++)
            {
                int topic=i;
                Option(T(HelpTopics[i]),222,v.Sheet==i,()=>v.Sheet=topic);
            }
            End();
            if(v.Sheet==1)
            {
                TableStrip();
                TLabel(T("helpPeriod",Range(v.From,Math.Max(v.From,v.To))),TWidth,32);
                ui.Last.text.name="CSA.Band";
                End();
                AnalysisPages.Policies(ui,r,Book.LastClose(Math.Min(v.To,Book.Day-1))?.Seal);
            }
            else if(v.Sheet==2) CostQuestions();
            else if(v.Sheet==3) NextCloseOptions();
            else HelpGuide();
        }

        // Guide links deliberately use today's book or this week's shop,
        // regardless of which older voucher led to the settings page.
        static void HelpGuide()
        {
            TableStrip();
            ColumnLabel("helpStart",TWidth);
            End();
            int today=Book.Day;
            int week=Period.Start(today,Period.Week);
            int i=0;
            void Go(string key,string target,Action open)
            {
                string question=T(key),answer=T(key+"Hint"),name=T(target);
                var row=OpenRow(TWidth,54,open,question+"\n"+answer+"\n"+name,i++%2==0);
                row.Cell(question,266,gap:0,wrap:true,bold:true);
                row.Cell(answer,437,gap:0,wrap:true,ink:Paper.Secondary);
                row.Cell(name+"   ›",203,true,Paper.Sea,gap:0,bold:true);
                row.Show();
            }
            Go("helpMoney","navJournal",()=>Jump(today,1,"journal"));
            Go("helpProfit","overview",()=>Jump(week,Period.Week,"overview"));
            Go("helpStock","navLots",()=>Section("lots"));
            Go("helpRent","navRent",()=>OpenShop(today));
            Go("helpDebit","tDaily",()=>Jump(today,1,"tDaily"));
            Go("helpExport","export",OpenExport);
            Rule(TWidth,1);
            TLabel(T("helpBack"),TWidth,35);
        }

        static readonly string[] CostTopics={"costGoods","costMaking","costPremises","costVoucher","costLoss"};
        static void CostQuestions()
        {
            string terms=CurrentContract();
            if(terms!=null)
            {
                var row=OpenRow(TWidth,47,()=>OpenShop(Book.Day),terms+"\n"+T("navRent"),false,true);
                row.Cell(terms,685,gap:0,wrap:true,bold:true);
                row.Cell(T("navRent")+"   ›",221,true,Paper.Sea,gap:0,bold:true);
                row.Show();
            }
            TableStrip();
            ColumnLabel("helpCostHint",TWidth);
            End();
            var answers=new RowDetails();
            for(int i=0;i<CostTopics.Length;i++)
            {
                int index=i;
                string key=CostTopics[index],title=T(key),shortAnswer=T(key+"Hint");
                answers.Add(index,50,title+"\n"+shortAnswer,(row,expanded)=>{
                    row.Cell((expanded?"−  ":"+  ")+title,263,gap:0,bold:true);
                    row.Cell(shortAnswer,TWidth-263,gap:0,wrap:true);
                },host=>AnalysisPages.Costs(host,index));
            }
        }

        static void NextCloseOptions()
        {
            void SetWriteDown(bool enabled)
            {
                if(enabled==Main.Impair) return;
                Main.ChooseImpairment(enabled);
                Refresh();
            }
            void SetRate(int value)
            {
                if(value==Main.Rate) return;
                Main.ChooseRate(value);
                Refresh();
            }

            TableStrip();
            ColumnLabel("helpNext",TWidth);
            End();
            Row();
            TLabel(T("helpImpair"),371,42,accent:true);
            Button(T("off"),()=>SetWriteDown(false),258,!Main.Impair,height:42);
            Button(T("on"),()=>SetWriteDown(true),265,Main.Impair,height:42);
            End();
            Text(T("helpImpairNote"),895);
            Rule(TWidth,1);
            Row();
            TLabel(T("rate"),371,42,accent:true);
            Button("−",()=>SetRate(Main.Rate-1),75,height:42,enabled:Main.Rate>Main.MinRate);
            TLabel(Main.Rate+"%",105,42,accent:true);
            ui.Last.text.alignment=TextAlignmentOptions.Center;
            ui.Last.text.margin=UnityEngine.Vector4.zero;
            ui.Last.text.fontStyle=FontStyles.Bold;
            Button("+",()=>SetRate(Main.Rate+1),75,height:42,enabled:Main.Rate<Main.MaxRate);
            Button(T("helpDefault",Main.DefaultRate),()=>SetRate(Main.DefaultRate),256,height:42,
                enabled:Main.Rate!=Main.DefaultRate);
            End();
            Text(T("helpRate",Main.MinRate,Main.MaxRate),895);
            Rule(TWidth,1);
            Text(T("apNext",T(Main.Impair?"apEnabled":"apDisabled"),Main.Rate),895,true);
            var last=Book.LastClose(Book.Day-1)?.Seal;
            if(last!=null)
                Text(T("apAsOf",last.Day,T(last.Impairment?"apEnabled":"apDisabled"),
                    T("apUnitpct",AnalysisFormat.Number(100m*last.Rate))),895);
        }
    }
}
