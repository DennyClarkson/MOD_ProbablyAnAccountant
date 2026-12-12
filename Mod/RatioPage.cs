using System;
using System.Linq;
using TMPro;
using UnityEngine;
using static ProbablyAccountant.AnalysisFormat;
using static ProbablyAccountant.L;

namespace ProbablyAccountant
{
    internal static partial class Reader
    {
        // Only the synopsis is rounded. The drilldown, evidence and exports
        // all use the same unrounded amounts and the original period.
        static decimal RatioScale(Ratio x)=>x.Value.Value*(x.Unit=="pct"?100m:1m);
        static string RatioValue(Ratio x)
        {
            if(!x.Value.HasValue) return T("apNA",T("apWhy"+x.Reason));
            bool multiple=x.Key=="quick" || x.Key=="currentRatio" || x.Key=="cashProfit";
            return T(multiple?"apUnitmultiple":"apUnit"+x.Unit,Reading(RatioScale(x)));
        }

        static string RatioMeaning(Report period,Ratio x)
        {
            if(!x.Value.HasValue)
            {
                switch(x.Reason)
                {
                    case "noProfit": return T("apNoProfitRead");
                    case "noRevenue": return T("apNoMarginRead");
                    case "noPayable": return T("apNoDueRead");
                    case "missingCost": return T("apNoCostRead");
                    case "noTurn": return T(x.Key=="inventoryDays"?"apNoTurnRead":"apNoTurnCost");
                    default: return T("apAbout"+x.Key);
                }
            }
            decimal value=RatioScale(x);
            if(x.Key=="quick")
            {
                decimal spare=x.Num-x.Den;
                bool cashOnly=period.End[A.Receivable]==0;
                string detail=spare==0?T("apQuickMatch"):spare>0?
                    T(cashOnly?"apQuickCashLeft":"apQuickCovers",N(spare)):
                    T(cashOnly?"apQuickOnly":"apQuickShort",N(-spare));
                return T("apReadquick",Reading(value))+"  "+detail;
            }
            if(value<0)
            {
                string loss=x.Key=="grossMargin"?"apLossGross":x.Key=="operatingMargin"?"apLossOperating":
                    x.Key=="netMargin"?"apLossNet":x.Key=="roa"?"apLossAssets":x.Key=="roe"?"apLossEquity":
                    x.Key=="cashProfit"?"apLossCash":null;
                if(loss!=null) return T(loss,Reading(-value));
            }
            return T("apRead"+x.Key,Reading(value));
        }

        static (string Label,A[] Accounts) RatioBasis(string key,bool top)
        {
            if(top)
            {
                switch(key)
                {
                    case "grossMargin": return (T("gross"),new[]{A.Sales,A.Cost});
                    case "operatingMargin": return (T("ebit"),Operations);
                    case "turnover": return (T("aCost"),new[]{A.Cost});
                    case "inventoryDays": return (T("apDaysClosed"),StockAccounts);
                    case "assetTurn": return (T("shopSales"),new[]{A.Sales});
                    case "currentRatio": return (T("apLiquid"),StockAccounts.Concat(new[]{A.Cash,A.Receivable,A.Prepaid}).ToArray());
                    case "quick": return (T("apFast"),new[]{A.Cash,A.Receivable});
                    case "leverage": return (T("liabilities"),new[]{A.Payable,A.RentDue,A.Debt});
                    case "cashProfit": return (T("apCashNet"),new[]{A.Cash});
                    case "netMargin": case "roa": case "roe": return (T("net"),ProbablyAccountant.Book.Income);
                }
            }
            else
            {
                switch(key)
                {
                    case "grossMargin": case "operatingMargin": case "netMargin": return (T("shopSales"),new[]{A.Sales});
                    case "turnover": return (T("apAvgStock"),StockAccounts);
                    case "inventoryDays": return (T("apNameturnover"),StockAccounts);
                    case "assetTurn": case "roa": return (T("apAvgAssets"),Assets);
                    case "roe": return (T("apAvgEquity"),Rights);
                    case "currentRatio": case "quick": return (T("apBills"),new[]{A.Payable,A.RentDue});
                    case "leverage": return (T("assets"),Assets);
                    case "cashProfit": return (T("net"),ProbablyAccountant.Book.Income);
                }
            }
            throw new ArgumentException("Unknown ratio",nameof(key));
        }

        static void ExplainRatio(CustomUIBuilder b,Report period,Ratio x)
        {
            var meaning=b.AddLabel(RatioMeaning(period,x)).Last.SetFixedWidth(890).text;
            meaning.fontSize=19;
            meaning.enableWordWrapping=true;
            meaning.richText=false;
            meaning.margin=new Vector4(14,0,6,0);
            if(period.Days==0) return;
            void Input(bool top,string value)
            {
                var source=RatioBasis(x.Key,top);
                var label=source.Label+"   "+value+"   ›";
                var caption=b.AddButton(label,()=>RatioSource(x.Key,top,source.Accounts))
                    .Last.SetPreferredSize(432,40).SetFixedWidth(432).text;
                caption.enableAutoSizing=true;
                caption.fontSizeMin=13;
                caption.fontSizeMax=18;
                caption.enableWordWrapping=false;
                caption.richText=false;
            }
            bool days=x.Key=="inventoryDays";
            b.BeginRow(5,TextAnchor.MiddleLeft);
            Input(true,Number(x.Num));
            var op=b.AddLabel(x.Value.HasValue?"÷":"·").Last.SetFixedWidth(32).text;
            op.alignment=TextAlignmentOptions.Center;
            Input(false,days?!period.Turnover.HasValue?"—":T("apUnittimes",Number(x.Den)):Number(x.Den));
            b.End();
        }

        // A lower row can start below the fold after a previous explanation
        // collapses. Reveal just the explanation, keeping nearby rows in view.
        static void RevealRatio(RectTransform fold)
        {
            if(!scroll || !scroll.content || !scroll.viewport) return;
            var body=scroll.content;
            CustomUIBuilder.RebuildLayout(body);
            float overflow=body.rect.height-scroll.viewport.rect.height;
            if(overflow<=0) return;
            float top=body.rect.yMax-body.InverseTransformPoint(fold.TransformPoint(new Vector3(0,fold.rect.yMax,0))).y;
            float bottom=top+fold.rect.height;
            float current=body.anchoredPosition.y;
            float wanted=Mathf.Clamp(current,bottom+6-scroll.viewport.rect.height,top-48);
            scroll.StopMovement();
            body.anchoredPosition=new Vector2(body.anchoredPosition.x,Mathf.Clamp(wanted,0,overflow));
        }

        static void RatioPage()
        {
            if(r==null) {Text(T("none"));return;}
            var period=r;
            var previous=prior?.Ratios().ToDictionary(x=>x.Key);
            bool compare=previous!=null;
            int width=compare?300:450, title=TWidth-(compare?2:1)*width;
            string PeriodName(string key,Report p)
            {
                string name=T(key)+"  "+Range(p.From,p.To);
                if(!p.Complete) name+=" · "+T("coverageGap");
                else if(p.Provisional) name+=" · "+T("resultPending");
                else if(p.Estimated) name+=" · "+T("estShort");
                return name;
            }
            if(period.Days==0) { Text(T("apWhynoDays")); return; }
            bool uncertain=period.Provisional || prior?.Provisional==true;
            bool differentDays=compare && period.Days!=prior.Days;
            // Reserve space for a two-line explanation and both sources,
            // even after selecting a longer prior period with the last row open.
            int height=uncertain || differentDays?34:37;
            ui.BeginColumn(1,TextAnchor.UpperLeft);
            if(uncertain) Text(T("apProvisional"));
            if(differentDays) Text(T("apUnequal",period.Days,prior.Days));
            void Head(string label,int size,bool right)
            {
                TLabel(label,size,36,right);
                ui.Last.text.name="CSA.Band";
                ui.Last.text.fontStyle=FontStyles.Bold;
            }
            TRow();
            var band=ui.CurrentContainer.gameObject.AddComponent<UnityEngine.UI.Image>();
            band.raycastTarget=false;
            band.color=Paper.Sea;
            Head(T("apTap"),title,false);
            Head(PeriodName("current",period),width,true);
            if(compare) Head(PeriodName("prior",prior),width,true);
            End();
            int idx=0;
            Action close=null;
            foreach(var x in period.Ratios())
            {
                int index=idx++;
                Ratio old=compare?previous[x.Key]:null;
                bool active=index==v.Expanded, built=active;
                string label=T("apName"+x.Key), value=RatioValue(x), earlier=compare?RatioValue(old):null;
                string hint=label+"  "+value+"\n"+T("apFormula"+x.Key)+"\n"+T("apAbout"+x.Key);
                bool stripe=(index&1)!=0;
                RectTransform fold=null;
                RecordRow line=null;
                void Fill(bool selected)
                {
                    line.Cell((selected?"−  ":"+  ")+label,title,gap:0,bold:selected);
                    line.Cell(value,width,true,!x.Value.HasValue?Paper.Secondary:x.Value<0?Paper.Rust:Paper.Sea,gap:0,bold:true);
                    if(compare) line.Cell(earlier,width,true,old.Value<0?Paper.Rust:Paper.Ink,gap:0);
                    line.Show();
                }
                void Set(bool open)
                {
                    fold.gameObject.SetActive(open);
                    line.Replace(Toggle,hint,stripe,open);
                    Fill(open);
                }
                void Collapse()=>Set(false);
                void Toggle()
                {
                    if(!fold || !line.Alive) return;
                    bool show=!fold.gameObject.activeSelf;
                    if(show && !built)
                    {
                        ExplainRatio(new CustomUIBuilder(CustomUIManager.Instance,ui.Handle,fold),period,x);
                        Paper.Letter(fold,false);
                        built=true;
                    }
                    close?.Invoke();
                    close=show?(Action)Collapse:null;
                    v.Expanded=show?index:-1;
                    if(show) { Set(true); RevealRatio(fold); }
                }
                line=OpenRow(TWidth,height,Toggle,hint,stripe,active);
                Fill(active);
                ui.BeginColumn(5,TextAnchor.UpperLeft);
                fold=ui.CurrentContainer;
                if(active) { ExplainRatio(ui,period,x); close=Collapse; }
                End();
                fold.gameObject.SetActive(active);
            }
            End();
            Compact(T("apRatioIntro"),TWidth);
            Text(T("apMean"),TWidth);
        }
    }
}
