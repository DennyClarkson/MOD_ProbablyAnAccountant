using System;
using static ProbablyAccountant.L;

namespace ProbablyAccountant
{
    internal static partial class Reader
    {
        // On the two home pages, six familiar dates and the date picker
        // replace the separate scale, previous/next and jump controls.
        // Keep the original navigation for older or custom selections.
        static bool QuickDates(string caption)
        {
            if(v.Dates || v.Until!=0 || v.SingleAccount ||
                v.Page!="tDaily" && v.Page!="overview" && v.Page!="preview") return false;
            int today=Book.Day;
            bool Selected(int day,int span)
            {
                if(day<1 || v.Span!=span) return false;
                int start=Period.Start(day,span);
                return v.From==start && v.To>=start && (v.To==Math.Min(start+span-1,today) ||
                    span>1 && start+span>today && v.To==today-1);
            }
            int priorWeek=Period.Start(today,Period.Week)-1;
            int priorMonth=Period.Start(today,Period.Month)-1;
            if(!Selected(today,1) && !Selected(today-1,1) && !Selected(today,Period.Week) &&
                !Selected(priorWeek,Period.Week) && !Selected(today,Period.Month) &&
                !Selected(priorMonth,Period.Month)) return false;
            void Pick(string key,int day,int span,int width)
            {
                bool active=Selected(day,span);
                Button(T(key),()=>{
                    if(active) return;
                    v.ShowBalances=false;
                    v.Bookmarks=false;
                    ChangePeriod(day,span);
                },width,active,height:42,enabled:day>=Book.First);
            }
            Row();
            Button(caption+"   +",()=>{Remember();v.Dates=true;v.Bookmarks=false;Render();},227,height:42);
            Hint(T("chooseDate"));
            Pick("backToday",today,1,93);
            Pick("yesterday",today-1,1,110);
            Pick("thisWeek",today,Period.Week,106);
            Pick("prevWeek",priorWeek,Period.Week,108);
            Pick("thisMonth",today,Period.Month,114);
            Pick("prevMonth",priorMonth,Period.Month,118);
            End();
            if(v.From<Book.First && v.To>=Book.First) Compact(T("startsLate",Book.First),920);
            if(r==null?Book.HasCloseGap(v.From,Math.Min(v.To,today-1)):r.Gap && r.Expected>0)
                Text(T("partialWarning"),920,true);
            Rule(940,1);
            return true;
        }
    }
}
