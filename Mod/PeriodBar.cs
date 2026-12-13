using System;
using static ProbablyAccountant.L;

namespace ProbablyAccountant
{
    internal static partial class Reader
    {
        static void ChangePeriod(int day,int span,bool scale=false)
        {
            if(day<1 || day>Book.Day)
            {
                notice=T("tDayError",Book.Day);
                Render();
                return;
            }
            if(v.Page=="premises" && span==1) span=Period.Week;
            // Choosing today from a closed shop summary opens its live view.
            // Changing scale can retain an explicit "include today" choice.
            // The date picker and home shortcuts follow the same rules.
            if(v.Page=="overview" || v.Page=="preview")
            {
                if(!scale || span==1) v.Page=day==Book.Day && span==1?"preview":"overview";
                if(!scale) v.Explain=false;
            }
            bool sealedOnly=scale && v.SealedOnly;
            (v.From,v.To)=Navigation.PeriodAt(day,span,Book.Day,Live(v.Page) && !sealedOnly,Book.First);
            v.Span=span;
            v.Anchor=day;
            v.SealedOnly=sealedOnly;
            v.Dates=false;
            v.Matched=v.Until=v.Offset=v.ChartDay=0;
            Refresh();
        }

        static void ChooseDates(bool live,int anchor)
        {
            int chosen=anchor;
            void Go()=>ChangePeriod(chosen,v.Page=="premises"?Period.Week:1);
            Row();
            Compact(T("date"),62);
            Search(chosen.ToString(),109,s=>chosen=int.TryParse(s,out int d)?d:-1,Go,"date");
            Button(T("jumpDate"),Go,122);
            Button(T("yesterday"),()=>ChangePeriod(Book.Day-1,1),135,enabled:Book.Day>Book.First);
            Button(T("thisWeek"),()=>ChangePeriod(Book.Day,Period.Week),146);
            Button(T("thisMonth"),()=>ChangePeriod(Book.Day,Period.Month),149);
            if(v.Page=="charts" || v.Page=="journal" || v.Page=="tDaily")
                Button(T(live?"everyDate":"allClosed"),()=>{
                    v.Dates=false;
                    v.From=Book.First; v.To=live?Book.Day:Book.Day-1; v.Span=Math.Max(1,v.To-v.From+1);
                    v.SealedOnly=!live;
                    v.Anchor=v.Matched=v.Until=v.Offset=v.ChartDay=0;
                    Refresh();
                },154,enabled:Book.Day>Book.First || live);
            End();
        }

        static void OpenChartReading()
        {
            if(v.Chart==Charts.ProjectionChart || v.Chart==Charts.ValueHistory)
            {
                int day=v.Chart==Charts.ProjectionChart?v.To:Selected().To;
                Jump(day,1,"valuation");
                return;
            }
            ChartPeriod Selected()
            {
                var chart=new ChartPage(Math.Max(v.From,Book.First),Math.Min(v.To,Book.Day-1),v.Weekly,v.ChartDay);
                return chart.Columns[chart.Selected];
            }
            var period=Selected();
            int start=v.Weekly?Period.Start(period.From,Period.Week):period.From;
            if(start<v.From && v.From>Book.First) start=v.From;
            int unit=v.Weekly?Period.Week:1;
            if(Book.HasCloseGap(period.From,period.To)) {ReviewSpan(start,period.To,unit);return;}
            Navigate("overview",x=>{
                x.From=start;x.To=period.To;x.Span=unit;x.Matched=period.To-start+1;
            });
        }

        static void PeriodBar(int to)
        {
            bool live=Live(v.Page);
            bool shop=v.Page=="premises";
            int cut=live?v.To:to;
            bool empty=cut<v.From || (!live && cut<Book.First && Book.First==Book.Day &&
                Navigation.OpeningPeriod(v.From,cut,v.Span,Book.First,Book.Day));
            int anchor=v.Anchor>0?v.Anchor:Math.Max(cut,v.From);
            int unit=v.Span;
            string dates=empty?T(unit==Period.Month?"emptyMonth":unit==Period.Week?"emptyWeek":"noClose"):
                Range(v.From,cut);
            if(!empty && (unit==Period.Month || unit==Period.Week) && Period.Start(v.From,unit)==v.From)
                dates=T(unit==Period.Month?"monthly":"weekly",Period.Number(v.From,unit))+"  ·  "+dates;
            if(QuickDates(dates)) return;
            Row();
            Button("‹",()=>Browse(-1),46,enabled:Sibling(-1)>0);
            Hint(T("prev"));
            Button(dates+(v.Dates?"  −":"  +"),()=>{Remember();v.Dates=!v.Dates;v.Bookmarks=false;Render();},258,v.Dates);
            Hint(T("chooseDate"));
            Button("›",()=>Browse(1),46,enabled:Sibling(1)>0);
            Hint(T("next"));
            if(!shop) Button(T("tPerDay"),()=>ChangePeriod(anchor,1,true),77,unit==1);
            Button(T("tPerWeek"),()=>ChangePeriod(anchor,Period.Week,true),shop?126:85,unit==Period.Week);
            Button(T("tPerMonth"),()=>ChangePeriod(anchor,Period.Month,true),shop?124:88,unit==Period.Month);
            if(live && !shop)
            {
                if(v.From==Book.Day && Book.Day>Book.First)
                    Button(T("yesterday"),()=>ChangePeriod(Book.Day-1,1),121);
                else if(v.From==Book.Day) Button(T("thisWeek"),()=>ChangePeriod(Book.Day,Period.Week),121);
                else Button(T("backToday"),()=>ChangePeriod(Book.Day,1),121);
            }
            else if(unit==Period.Week && v.From==Period.Start(Book.Day,Period.Week) &&
                v.To==(live?Book.Day:Book.Day-1) && Sibling(-1)>0)
                Button(T("prevWeek"),()=>Browse(-1),121);
            else Button(T(shop?"rentLive":"thisWeek"),()=>ChangePeriod(Book.Day,Period.Week),121);
            int last=Book.LastClose(Math.Min(cut,Book.Day-1))?.Seal.Day??0;
            Compact(live && cut==Book.Day?T("today"):last!=0?T("cutoff",last):T("noClose"),171,true);
            End();
            if(v.Dates) ChooseDates(live,anchor);

            // Summary and working books already show confidence beside their
            // amounts. Keep comparisons with the reports they describe.
            if(!live && empty && v.Page!="overview")
            {
                int week=Navigation.PreviousStart(Book,Period.Week);
                int month=Navigation.PreviousStart(Book,Period.Month);
                if(week>0 || month>0)
                {
                    Row();
                    if(week>0) Button(T("lastWeek"),()=>ChangePeriod(week,Period.Week),245);
                    if(month>0) Button(T("lastMonth"),()=>ChangePeriod(month,Period.Month),245);
                    End();
                }
            }
            else if(v.Page=="charts" && to>=Book.First)
            {
                // One close count for the chosen dates. A total report costs
                // proportional to the entire history and isn't a chart input.
                Row();
                int days=ChartWindow.Days(Book,v.From,to);
                int from=v.From;
                Compact(days==1?T("closedOne"):T("recordedDays",days),166,true);
                Button(T("chartUsePoint"),OpenChartReading,235);
                Button(T("review"),()=>ReviewSpan(from,to,unit),223);
                bool whole=from==Book.First && to==Book.Day-1;
                Button(T(whole?"chartRecent":"chartWhole"),()=>{
                    Push();
                    if(whole)
                    {
                        int day=Book.LastClose(Book.Day-1)?.Seal.Day??Book.Day-1;
                        ChangePeriod(day,Period.Week);
                        return;
                    }
                    if(v.ChartDay==0) v.ChartDay=to;
                    v.From=Book.First;v.To=Book.Day-1;v.Span=Math.Max(1,v.To-v.From+1);
                    v.Anchor=v.Matched=0;
                    v.Compare=v.Dates=false;
                    Refresh();
                },264,enabled:!whole || Period.Start(to,Period.Week)>Book.First);
                End();
            }
            else if(!live && v.Page!="overview" && v.Page!="valuation" && r!=null && r.Days>0)
            {
                Row();
                if(v.Page!="review") AuditLink(r,unit,225);
                Compact(PeriodCaption(r,unit),230,true);
                if(v.Page!="review")
                {
                    if((unit==Period.Week || unit==Period.Month) && v.From>unit && r.Expected<unit)
                        Button(T(v.Full?"useLikeDays":"useFullPeriod"),()=>{Remember();v.Full=!v.Full;Render();},196);
                    if(prior!=null)
                    {
                        Button(T("prior")+"  "+Range(prior.RecordedFrom,prior.To),()=>ReviewSpan(prior.From,prior.To,unit),247);
                        Hint(T("openPrior")+"\n"+T(prior.Gap?"coverageGap":prior.Provisional?
                            "provisional":prior.Estimated?"estimated":"verified")+
                            (prior.StartsLate?"\n"+T("startsLate",prior.RecordedFrom):""));
                    }
                }
                End();
            }
            // The value is a point at the cutoff. Earlier selected dates
            // can be outside the model's sample, including a real gap.
            if(v.Page=="valuation") {Rule(940,1);return;}
            if(v.From<Book.First && cut>=Book.First) Compact(T("startsLate",Book.First),920);
            if(r==null?Book.HasCloseGap(v.From,to):r.Gap && r.Expected>0)
                Text(T("partialWarning"),920,true);
            Rule(940,1);
        }
    }
}
