using System;
using System.Linq;

namespace ProbablyAccountant
{
    internal sealed partial class FinancialPdf
    {
        // Use the book's eligibility rules. In particular, loss-making periods
        // do not have a cash-to-profit multiple, and missing costs are not zero.
        string RatioText(Ratio ratio)
        {
            decimal value=ratio.Value.Value;
            bool pct=ratio.Unit=="pct";
            string unit=pct?"%":ratio.Unit=="days"?" "+Z("pdfDuration")+" / "+E("pdfDuration"):"×";
            decimal magnitude=Math.Abs(value);
            if(pct) magnitude*=100;
            string number=magnitude>0 && magnitude<.01m?AnalysisFormat.Reading(magnitude):
                magnitude>=1000000000m?magnitude.ToString("G6",Inv):magnitude.ToString("#,##0.00",Inv);
            return value<0?"("+number+unit+")":number+unit;
        }
        void RatioCell(double x,double y,Ratio ratio,bool current)
        {
            if(ratio==null) { Right(x,y+6,"-",10,Muted); return; }
            if(ratio.Reason!="")
            {
                string why="apWhy"+ratio.Reason;
                Right(x,y,Z(why),9,Muted,false,96);
                Right(x,y+12,E(why),8.5,Muted,false,96);
                return;
            }
            Right(x,y+6,RatioText(ratio),current?11:10,current?Teal:Ink,current,96);
        }

        void Ratios()
        {
            Heading(5,"pdfRatios");
            var current=now.Ratios().ToDictionary(r=>r.Key);
            var earlier=prior?.Ratios().ToDictionary(r=>r.Key);
            Put(L+6,160,Both("pdfCurrent")+"   "+Z("pdfDaysCount",now.Days)+"   "+E("pdfDaysCount",now.Days),9.5,Ink,true);
            if(prior!=null)
                Put(L+6,174,Both("pdfPrior")+"   "+Z("pdfDaysCount",prior.Days)+"   "+E("pdfDaysCount",prior.Days),9,Muted);
            Span(now,Mid,false); Span(prior,R-6,false);
            Columns(199,"pdfMetric");
            int y=228;
            void Group(string title,params string[] keys)
            {
                pdf.Box(L,y-14,R-L,20,Teal);
                Put(L+6,y,Z(title),10,White,true);
                Put(167,y,E(title),9.5,White,true);
                y+=23;
                foreach(string key in keys)
                {
                    Put(L+6,y,Both("apName"+key),10,Ink,true,290);
                    Put(L+6,y+13,Both("apFormula"+key),8.7,Muted,false,290);
                    RatioCell(Mid,y,current[key],true);
                    RatioCell(R-6,y,earlier?[key],false);
                    Line(y+21,.35);
                    y+=36;
                }
                y+=2;
            }
            Group("pdfProfitability","grossMargin","operatingMargin","netMargin","roa","roe");
            Group("pdfEfficiency","turnover","inventoryDays","assetTurn");
            Group("pdfLiquidity","currentRatio","quick","leverage","cashProfit");
            Put(L,737,Z("pdfRatioBasis"),9,Ink);
            Put(L,751,E("pdfRatioBasis"),9,Muted);
            Quality();
            Finish("pdfRatios");
        }

        void Trends()
        {
            Heading(6,"pdfTrends");
            var t=new PdfTrend(book,now);
            var first=t.Periods[0];
            var last=t.Periods[t.Periods.Length-1];
            string dates=first.From==last.To?"pdfOneDay":"pdfDays";
            string range=Z(dates,first.From,last.To)+"    "+E(dates,first.From,last.To);
            if(pdf.Width(range,8.5)>240) range="D"+first.From.ToString(Inv)+" - D"+last.To.ToString(Inv);
            Put(L,149,range,10,Ink,true,240);
            Right(R,149,Both("pdfQuality")+"    "+Both(Status(now)),9,Gold,true,260);
            void Detail(int y,string key,params object[] args)=>
                Put(L,y,Z(key,args)+"     "+E(key,args),9,Muted);
            int tail=last.To-last.From+1;
            bool shortEnd=tail<t.Step && t.Cash[t.Cash.Length-1].HasValue;
            if(t.Step==1) Detail(165,"pdfDaily");
            else
            {
                Detail(165,"pdfBuckets",t.Step);
                if(shortEnd) Detail(179,tail==1?"pdfShortDay":"pdfShortBucket",tail);
            }
            Plot(205,"aSales",now.Revenue,t.Periods,t.Revenue,Teal,shortEnd);
            Plot(342,"pdfNet",now.Profit,t.Periods,t.Profit,Gold,shortEnd);
            Plot(479,"pdfOperating",now.Operating,t.Periods,t.Operating,".14 .34 .53",shortEnd);
            Plot(616,"cashEnd",now.Cash,t.Periods,t.Cash,Teal,shortEnd,true);
            Line(739);
            Put(L,753,Z("pdfTrendBasis"),9,Ink);
            Put(L,766,E("pdfTrendBasis"),9,Muted);
            if(t.Cash.Any(v=>!v.HasValue) && t.Cash.Any(v=>v.HasValue))
                Detail(779,"pdfGaps");
            Finish("pdfTrends");
        }

        void Plot(int y,string key,decimal total,ChartPeriod[] periods,decimal?[] values,string color,bool shortEnd,bool balance=false)
        {
            pdf.Box(L,y-10,3,11,color);
            Put(L+9,y,Both(key),10.5,Ink,true,266);
            Right(R,y,Both(balance?"pdfEndValue":"pdfTotal")+"     "+Money(total),10,color,true,230);
            var scale=ChartScale.Fit(new[]{values});
            if(scale==null)
            {
                pdf.Box(L,y+17,R-L,79,Tint);
                Put(L+10,y+60,Both("pdfNoPoints"),10,Muted);
                return;
            }
            const double left=102,right=537,height=76;
            double bottom=y+96;
            int count=values.Length;
            double step=(right-left)/Math.Max(1,count-1);
            double X(int i)=>count==1?(left+right)/2:left+i*step;
            double Y(int i)=>bottom-height*scale.Position(values[i].Value);

            // All four charts retain the same columns, including missing dates.
            for(int i=0;i<count;i++)
                if(!values[i].HasValue)
                {
                    double start=Math.Max(left,X(i)-step/2);
                    pdf.Box(start,bottom-height,Math.Min(right,X(i)+step/2)-start,height,".93 .94 .94");
                }
            if(scale.Offset!=null)
                Right(R,y+13,Both("pdfBaseAxis")+"   "+scale.Offset,8.5,Muted);
            for(int i=0;i<scale.Labels.Length;i++)
            {
                double tick=bottom-i*height/(scale.Labels.Length-1);
                string label=scale.Labels[i];
                pdf.Line(left,tick,right,label=="0"?.8:.35,label=="0"?Muted:Rule);
                Right(left-8,tick+3,label,8.5,Muted,false,left-L-8);
            }
            // Keep both endpoints even if a short final interval ends near
            // its predecessor. A single close has a point, never a flat line.
            double widest=pdf.Width("D"+periods[count-1].To.ToString(Inv),8.5);
            int stride=Math.Max(1,(int)Math.Ceiling((widest+10)/step));
            int ticks=Math.Min(8,1+(count-1)/stride);
            for(int j=0;j<ticks;j++)
            {
                int i=(int)Math.Round(j*(count-1d)/Math.Max(1,ticks-1));
                string label="D"+periods[i].To.ToString(Inv);
                double width=pdf.Width(label,8.5);
                Put(Math.Min(X(i)-width/2,R-width),bottom+15,label,8.5,Muted);
            }
            // A short last bucket is not comparable to the full intervals.
            // Keep its actual value visible without drawing a false downturn.
            for(int i=1;i<count-(shortEnd?1:0);i++)
                if(values[i-1].HasValue && values[i].HasValue)
                    pdf.Segment(X(i-1),Y(i-1),X(i),Y(i),1.6,color);
            for(int i=0;i<count;i++)
                if(values[i].HasValue)
                {
                    bool hollow=shortEnd && i==count-1;
                    pdf.Dot(X(i),Y(i),hollow?7:6,hollow?color:White);
                    pdf.Dot(X(i),Y(i),hollow?3.8:4.4,hollow?White:color);
                }
        }
    }
}
