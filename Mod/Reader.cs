using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static ProbablyAccountant.L;

namespace ProbablyAccountant
{
    // One navigation stack and one ledger regardless of the entrance.
    internal static partial class Reader
    {
        sealed class View
        {
            public string Page="journal", Filter="";
            public string ExportPath;
            public string ExportFormat;
            public int From,To,Span,Offset,Type,Account,Selected=-1;
            public A[] Focus;
            public string Metric;
            public Func<Report,decimal> ReadMetric;
            public Flow? CashFlow;
            public ActivityFilter Activity;
            public int Anchor;
            public bool Dates,Bookmarks,Filters,Advanced,Explain,Raw,Adjustment;
            public int Quality, Matched, Until;
            public LotOrder LotSort;
            public bool SealedOnly, Exact, Individual, SingleAccount, Services, ShowBalances;
            public string Evidence;
            public bool Full,Weekly,Compare,AllLines;
            public int Sheet,Chart,HistoryUnit,Expanded=-1;
            public ChartPick ChartPick;
            public int ChartDay {get=>ChartPick.Day;set=>ChartPick.Day=value;}
            public float Scroll=1;
            public View Copy() => (View)MemberwiseClone();
        }
        const string Window=Id+".reader";
        const int Rows=10;
        static ScrollRect scroll;
        static void Remember()
        {
            if(scroll) v.Scroll=Mathf.Clamp01(scroll.verticalNormalizedPosition);
        }
        static void Push()
        {
            Remember();
            Back.Push(v.Copy());
        }
        static void Refresh()
        {
            v.Scroll=1;
            Render();
        }
        static readonly A[] AllAccounts=(A[])Enum.GetValues(typeof(A));
        static readonly A[] CurrentAccounts=AllAccounts.Where(a=>a!=A.Accum && a!=A.Depreciation).ToArray();
        static readonly Kind[] AllKinds=(Kind[])Enum.GetValues(typeof(Kind));
        static readonly Kind[] CurrentKinds=AllKinds.Where(k=>k!=Kind.Depreciation).ToArray();
        static A[] Accounts;
        static Kind[] Kinds;
        static bool legacy;
        static readonly string[] Menu={"tDaily","journal","lots","premises","overview","history","charts",
            "statements","trial","ratios","valuation","notes"};
        static readonly Stack<View> Back=new Stack<View>();
        static View v,mark;
#if READER_QA
        static Book Book=>fixture??Main.Current;
#else
        static Book Book=>Main.Current;
#endif
        static CustomUIBuilder ui;
        static ReportWindow reports;
        static Report r=>reports.Current;
        static Report prior=>reports.Prior;
        public static string N(decimal value)=>value.ToString(value==decimal.Truncate(value)?"#,##0":"#,##0.00",CultureInfo.InvariantCulture);
        public static void Clear() { Close(); ItemNames.Clear(); Paper.Clear(); mark=null; Back.Clear(); v=null; }
        public static void Close()
        {
            if(CustomUIManager.Instance!=null && CustomUIManager.Instance.GetWindow(Window)!=null)
                CustomUIManager.Instance.CloseWindow(Window);
            ForgetIndex();
            ui=null; scroll=null; reports=default;notice=null;
        }
        public static void Open(bool reports)
        {
            if(Book==null) return;
            Back.Clear();
            legacy=Book.HasLegacyDepreciation;
            Accounts=legacy?AllAccounts:CurrentAccounts;
            Kinds=legacy?AllKinds:CurrentKinds;
            v=new View{Page=reports?"overview":"tDaily"};
            Current(reports?Period.Week:1);
#if READER_QA
            RunInspection();
#endif
        }
        static void Current(int unit)
        {
            v.Span=unit;
            (v.From,v.To)=Navigation.PeriodAt(Book.Day,unit,Book.Day,Live(v.Page));
            v.Offset=0; Refresh();
        }
        static bool Live(string page)=>page=="journal" || page=="tDaily" || page=="premises" || page=="preview";
        static bool Dated(string page)=>page!="exportBook" && page!="lotCard" && page!="history" && page!="lots" &&
            page!="voucher" && page!="memoGroup" && page!="notes";
        static int EntryDay(View view)=>(view.Page=="voucher" || view.Page=="memoGroup") &&
            view.Selected>=0 && view.Selected<Book.Journal.Count?Book.Journal[view.Selected].Day:0;
        static void Navigate(string page,Action<View> init=null)
        {
            Push();
            var previous=v;
            v=new View { Page=page,From=v.From,To=v.To,Span=v.Span,Full=v.Full,Advanced=v.Advanced };
            if(Live(page) && !Live(previous.Page))
            {
                if(Dated(previous.Page) && previous.To>=previous.From)
                    v.SealedOnly=true;
                else
                {
                    int day=EntryDay(previous);
                    v.From=v.To=day>0?day:Book.Day; v.Span=1;
                }
            }
            else if(Live(page))
            {
                v.SealedOnly=previous.SealedOnly;
                v.Matched=previous.Matched;
            }
            else if(Dated(page) && v.To==Book.Day)
            {
                // Keep the selected month or multi-day range when moving from
                // a live ledger into the reports. Only today is still open.
                if(v.Span==1)
                {
                    v.From=Period.Start(Book.Day,Period.Week);
                    v.Span=Period.Week;
                }
                v.To=Book.Day-1;
            }
            init?.Invoke(v);
            if(v.To==Book.Day || page=="premises") v.SealedOnly=false;
            if(v.From==previous.From && v.To==previous.To && v.Span==previous.Span)
            {
                v.Anchor=previous.Anchor;
                if(v.Matched==0 && Dated(previous.Page)) v.Matched=previous.Matched;
            }
            Render();
        }
        static void Jump(int day,int length,string page,bool sealedOnly=false)
        {
            if(day<1 || day>Book.Day) return;
            Navigate(page,x=>{
                x.From=day; x.Span=length; x.SealedOnly=sealedOnly; x.Matched=0;
                x.To=Math.Min(day+length-1,!sealedOnly && Live(page)?Book.Day:Book.Day-1);
            });
        }
        static int LastDay=>Live(v.Page) && !v.SealedOnly?Book.Day:Book.Day-1;
        static int Sibling(int direction)=>v.Until>0?-1:
            Navigation.Adjacent(v.From,v.Span,direction,Book.First,LastDay,v.Matched);
        static void Browse(int direction)
        {
            int first=Sibling(direction);
            if(first<1) return;
            v.ChartDay=v.Anchor=0; v.From=first; v.To=Navigation.End(first,v.Span,LastDay,v.Matched);
            v.Offset=0; Refresh();
        }
        static void FlowJournal(Report p,Flow flow,int stride=0,ActivityFilter filter=ActivityFilter.All)
        {
            Navigate("journal",x=>{
                x.From=p.From;x.To=p.To;x.CashFlow=flow;x.Activity=filter;
                if(stride>0) x.Span=stride;
                x.SealedOnly=true; x.Matched=x.Full?0:p.Expected;
            });
        }
        static void Button(string text,Action onClick,float width=100,bool active=false,bool chapter=false,float height=34,bool enabled=true)
        {
            var source=Book;
            ui.AddButton(text,()=>{try {if(enabled && source!=null && ReferenceEquals(source,Book)) onClick();}catch(Exception ex){Main.Warn(ex.ToString());}});
            var e=ui.Last.SetPreferredSize(width,height).SetFixedWidth(width);
            if(!enabled) e.SetInteractable(false);
            if(e.text)
            {
                e.text.enableAutoSizing=true; e.text.fontSizeMin=13; e.text.fontSizeMax=chapter?21:19;
                e.text.richText=false;
            }
            Paper.Tab(e,active,chapter);
        }
        static void Text(string text,float width=900,bool accent=false)
        {
            ui.AddLabel(text);
            var e=ui.Last.SetFixedWidth(width);
            if(e.text)
            {
                e.text.richText=false;
                e.text.enableWordWrapping=true;
                e.text.fontSize=18;
                if(accent) e.SetTextColor(new Color32(253,210,135,255));
            }
        }
        static void Row()=>ui.BeginRow(6,TextAnchor.MiddleLeft);
        static void End()=>ui.End();
        static string Range(int a,int z)=>a==z?T("day",a):T("chartSpan",a,z);
        static string notice;
        static void Render()
        {
            if(Book==null || CustomUIManager.Instance==null) return;
            if(v.Page=="overview" && OpeningPeriod)
            {
                v.Page="preview"; v.To=Book.Day; v.SealedOnly=false;
            }
            ItemNames.Prepare();
            Vector2? pos=ui?.Handle?.root ? ((RectTransform)ui.Handle.root.transform).anchoredPosition : (Vector2?)null;
            int to=Math.Min(v.To,Book.Day-1);
            bool needsReport=(Dated(v.Page) || v.Page=="notes" && v.Sheet==1) && v.Page!="journal" &&
                v.Page!="premises" && v.Page!="valuation" && v.Page!="charts" && !(Live(v.Page) && v.To==Book.Day);
            bool compare=v.Page!="tDaily" && v.Page!="notes" && v.Page!="review" && v.Page!="valuation" && v.Page!="charts";
            reports=needsReport?new ReportWindow(Book,v.From,to,v.Span,v.Full,compare,reports):default;
            bool daily=v.Page=="tDaily" || v.Page=="journal" || v.Page=="voucher" || v.Page=="memoGroup" || v.Page=="lots" || v.Page=="lotCard" || v.Page=="premises";
            string title="C S A     /     "+T(daily?"daily":"reports")+"     ·     "+T("day",Book.Day);
            // Creating a second window with this ID closes the first. Its old
            // frame survives until the end of the Unity frame and can flash
            // underneath the new controls. Keep one frame and one index.
            var window=ui?.Handle;
            bool reuse=window!=null && window.IsVisible && window.ContentRoot;
            if(reuse)
            {
                window.SetTitle(title);
                ResetPage(window.ContentRoot);
                ui=new CustomUIBuilder(CustomUIManager.Instance,window);
            }
            else
            {
                ForgetIndex();
                ui=CustomUIManager.Window(Window,title,CustomUIManager.LAYER_PAPER)
                    .SetSize(Paper.Width,Paper.Height).SetDraggable(true);
            }
            Contents(daily);
            Toolbar(to);
            ui.BeginScrollFlexible(360);
            scroll=ui.CurrentContainer.GetComponentInParent<ScrollRect>(true);
            switch(v.Page)
            {
                case "tDaily": DailyT(); break;
                case "overview":
                case "preview": Overview(); break;
                case "exportBook": ExportPage(); break;
                case "journal": Journal(); break;
                case "memoGroup": MemoGroup(); break;
                case "voucher": Voucher(v.Selected); break;
                case "lots": Lots(); break;
                case "lotCard": LotCard(); break;
                case "review": Review(); break;
                case "history": History(); break;
                case "premises": Premises(); break;
                case "trial": Ledger(); break;
                case "account": Account(); break;
                case "statements": Statements(); break;
                case "ratios": RatioPage(); break;
                case "evidence": Evidence(); break;
                case "valuation": ValuationPage(to); break;
                case "charts": Charts.Show(ui,Book,v.From,to,ReportWindow.ComparisonShift(v.From,to,v.Span),d=>Jump(d,1,"tDaily"),
                    v.Chart,v.Weekly,v.Compare,(i,w,c)=>{v.Chart=i;v.Weekly=w;v.Compare=c;},v.ChartPick,p=>v.ChartPick=p,()=>Section("valuation")); break;
                case "notes": Settings(); break;
            }
            End();
            Paper.Apply(ui.Handle,daily,reuse,indexLeaf);
            if(!reuse) ui.Show();
            Paper.Fit(ui.Handle,Main.LargePrint,pos);
            // Setting normalizedPosition on a fresh ScrollRect can force a
            // synchronous layout of every canvas in the game. The prefab is
            // top-anchored. Let Unity lay out new pages once before painting.
            if(scroll && scroll.content)
            {
                var body=scroll.content;
                body.pivot=new Vector2(body.pivot.x,1);
                if(v.Scroll>=.9999f) body.anchoredPosition=new Vector2(body.anchoredPosition.x,0);
                else
                {
                    CustomUIBuilder.RebuildLayout(ui.Handle.ContentRoot);
                    scroll.verticalNormalizedPosition=v.Scroll;
                }
            }
        }
        static IEnumerable<int> PageIndices(int total,int size=Rows)
        {
            PageBar(total,size);
            int start=v.Offset*size;
            return Enumerable.Range(start,Math.Min(total-start,size));
        }
        static void PageBar(int total,int size,JournalRows memos=null,Func<bool> rebind=null,bool hasSummary=false)
        {
            int count=1+Math.Max(0,total-1)/size;
            v.Offset=Math.Max(0,Math.Min(v.Offset,count-1));
            if(total==0) { Text(T(hasSummary?"noStock":"noEntry")); return; }
            if(hasSummary && count==1) return;
            Row();
            if(count>1) PageControls(count,rebind);
            if(memos!=null && memos.Rows<memos.Vouchers)
            {
                Compact(T("memoCount",memos.Vouchers,total),166);
                Button(T(v.Individual?"memoFold":"memoExpand"),()=>{
                    v.Individual=!v.Individual; v.Offset=0; Refresh();
                },142);
                Hint(T("memoGroupHint"));
            }
            else if(!hasSummary) Compact(T("resultsCount",total),206);
            End();
        }
        static void PageControls(int count,Func<bool> rebind=null)
        {
            var owner=ui;
            var view=v;
            Button prev=null,next=null,first=null,last=null;
            TMP_InputField number=null;
            int target=v.Offset+1;
            string Label()=>T("pages",v.Offset+1,count);
            TextMeshProUGUI label=null;
            void Sync()
            {
                Paper.EnableTurn(prev,v.Offset>0);
                Paper.EnableTurn(next,v.Offset<count-1);
                Paper.EnableTurn(first,v.Offset>0);
                Paper.EnableTurn(last,v.Offset<count-1);
            }
            void Turn(int page)
            {
                if(!ReferenceEquals(owner,ui) || !ReferenceEquals(view,v) || !label || page<0 || page>=count) return;
                if(page==v.Offset) return;
                v.Offset=page;
                if(rebind==null || !rebind()) {Refresh();return;}
                target=v.Offset+1;
                label.text=Label();
                if(number) number.SetTextWithoutNotify(target.ToString());
                Sync();
            }
            Button Arrow(string caption,int width,Action turn)
            {
                Button(caption,turn,width);
                ui.Last.button.name="CSA.Turn";
                return ui.Last.button;
            }
            int arrowWidth=count>7?46:55;
            if(count>1) prev=Arrow("‹",arrowWidth,()=>Turn(v.Offset-1));
            Compact(Label(),count>=100?166:155,true);
            label=ui.Last.text;
            if(count>1) next=Arrow("›",arrowWidth,()=>Turn(v.Offset+1));
            if(count>3)
            {
                int width=count>7?68:104;
                first=Arrow(T("firstPage"),width,()=>Turn(0));
                last=Arrow(T("lastPage"),width,()=>Turn(count-1));
            }
            if(count>7)
            {
                void Go()
                {
                    if(target<1 || target>count){notice=T("invalidPage",count);Render();return;}
                    Turn(target-1);
                }
                Search(target.ToString(),82,s=>target=int.TryParse(s,out int p)?p:-1,Go,"pageNumber");
                number=ui.Last.input;
                Button(T("pageGo"),Go,80);
            }
            Sync();
        }
        static IEnumerable<TItem> Paginate<TItem>(List<TItem> items)=>
            PageIndices(items.Count).Select(i=>items[i]);
        static string VoucherId(int i)=>"V"+(i+1).ToString("D5");
        static string Status(Entry e)=>e.ReviewMissing && e.Estimated?T("estimated")+" · "+T("missing"):
            e.ReviewMissing?T("missing"):e.Estimated?T("estimated"):"";
        static readonly char[] EventSeparators={'#','/'};
        static string Summary(Entry e)
        {
            if(e.Id.StartsWith("service/",StringComparison.Ordinal))
            {
                string service=e.Id.Substring(e.Id.LastIndexOf('/')+1);
                return T(service==StoreService.POWER_SERVICE?"svcPower":
                    service==StoreService.CURRENT_CONVERTER_SERVICE?"svcConverter":
                    service==StoreService.JANITORIAL_SERVICE?"svcClean":
                    service==StoreService.INSURANCE_SERVICE?"svcCover":"svcOther");
            }
            switch(e.Counted)
            {
                case CountNote.OldMemo: return T("txnStockMemo");
                case CountNote.SameItem: return T("txnCountLinked");
                case CountNote.Stored: return T("txnEnergyBase");
                case CountNote.Repriced: return T("txnEnergyRemaining");
                case CountNote.OldEnergy: return T("txnEnergyOld");
                case CountNote.Removal: return T("txnCountOut");
                case CountNote.Partial: return T("txnCountShort");
                case CountNote.Unpriced: return T("txnCountUnpriced");
                case CountNote.Addition:
                    if(e.Id.StartsWith("material.basis#",StringComparison.Ordinal)) return T("txnMaterialBase");
                    return T(e.RelatedVoucher>0?"txnEnergyLinked":"txnCountIn");
            }
            int end=e.Id.IndexOfAny(EventSeparators);
            switch(end<0?e.Id:e.Id.Substring(0,end))
            {
                case "stock.coverage": return T("txnCoverage");
                case "stock.correction": return T("txnTapeCorrection");
                case "stock.review": return T("txnStockReview");
                case "wholesale.price": return T("txnWholesaleCheck");
                case "personal.drink": return T("txnDrink");
                case "personal.drink.unmatched": return T("txnDrinkCheck");
                case "personal.use":
                case "personal": return T("txnPersonal");
                case "stash.gift": return T("txnStashGift");
                case "stash.unmatched": return T("txnStashCheck");
                case "network.grant": return T("txnNetworkKit");
                case "network.mismatch":
                case "network.unmatched": return T("txnNetworkCheck");
                case "story.georgio.luck.grant": return T("txnLuck");
                case "story.georgio.loan.grant": return T("txnToken");
                case "story.appraisal.promotion.grant": return T("txnGuides");
                case "story.appraisal.join.grant": return T("txnAppraisalKit");
                case "story.mentor.grant": return T("txnMentor");
                case "story.shareholder.grant": return T("txnDividend");
                case "story.supplier.grant": return T("txnSupplier");
                case "story.waste.georgio.grant": return T("txnWasteGeorgio");
                case "story.waste.counter.grant": return T("txnWasteCounter");
                case "story.tutorial.mismatch":
                case "story.welfare.mismatch":
                case "story.admirer.mismatch":
                case "story.lottery.mismatch":
                case "story.inventor.mismatch":
                case "story.junker.mismatch":
                case "story.cartel.intro.mismatch":
                case "story.cheng.mismatch":
                case "story.charity.mismatch":
                case "story.lou.custody.mismatch":
                case "story.lou.custody.return.mismatch":
                case "story.lun.seizure.mismatch":
                case "story.li.finale.mismatch":
                case "story.lou.thanks.mismatch":
                case "story.georgio.luck.mismatch":
                case "story.georgio.loan.mismatch":
                case "story.appraisal.promotion.mismatch":
                case "story.waste.counter.mismatch":
                case "story.waste.georgio.mismatch":
                case "story.mentor.mismatch":
                case "story.shareholder.mismatch":
                case "story.supplier.mismatch": return T("txnStoryCheck");
                case "print.resume": return T("txnResumePrint");
                case "print.bottle.start": return T("txnBottleStart");
                case "print.bottle.finish": return T("txnBottleDone");
                case "print.bottle.check": return T("txnBottleCheck");
                case "print.start": return T("txnPrint");
                case "print.finish": return T("txnPrinted");
                case "print.cancel": return T("txnPrintLoss");
                case "print.unmatched": return T("txnPrintCheck");
                case "recipe.start": return T("txnRecipe");
                case "recipe.finish": return T("txnMade");
                case "recipe.unfinished": return T("txnCraftCheck");
                case "wine.water": return T("txnWineWater");
                case "wine.start": return T("txnWineStart");
                case "wine.finish": return T("txnWineFinish");
                case "wine.check": return T("txnWineCheck");
                case "wine.discard": return T("txnWineLoss");
                case "power.unmatched": return T("txnPowerMiss");
                case "story.lun.seizure": return T("txnLun");
                case "story.lou.custody.grant": return T("txnLouCustody");
                case "story.lou.custody.return": return T("txnLouReturn");
                case "story.lou.goods": return T("txnLouGoods");
                case "story.lou.thanks.grant": return T("txnLouThanks");
                case "story.li.finale.grant": return T("txnLiThanks");
                case "harvest.start": return T("txnGrow");
                case "harvest.finish": return T("txnHarvest");
                case "harvest.clear": return T("txnGrowLoss");
                case "harvest.pending":
                case "harvest.review": return T("txnGrowCheck");
                case "story.li.supply": return T("txnLiAid");
                case "story.tutorial.grant": return T("txnTutorial");
                case "story.welfare.grant": return T("txnWelfare");
                case "story.admirer.grant": return T("txnAdmirer");
                case "story.lottery.grant": return T("txnLottery");
                case "story.inventor.grant": return T("txnInventor");
                case "story.junker.grant": return T("txnJunker");
                case "story.cartel.intro.grant": return T("txnCartelKit");
                case "story.cheng.grant": return T("txnCheng");
                case "story.charity.grant": return T("txnCharity");
                case "commissary.open": return T("txnStampOpening");
                case "commissary.redeem": return T("txnStampRedeem");
                case "commissary.buy": return T("txnStampBuy");
                case "commissary.in": return T("txnStampIn");
                case "commissary.out": return T("txnStampOut");
                case "commissary.mismatch": return T("txnStampMismatch");
                case "furnace.start": return T("txnFurnaceIn");
                case "furnace.finish": return T("txnFurnaceOut");
                case "deconstruct.start": return T("txnStripIn");
                case "deconstruct.finish": return T("txnStripOut");
                case "deconstruct.power": return T("txnStripPower");
                case "deconstruct.pending": return T("txnStripHold");
                case "deconstruct.review": return T("txnStripReview");
                case "recycle.power": return T("txnRecyclePower");
                case "recycle.start": return T("txnRecycleIn");
                case "recycle.finish": return T("txnRecycleOut");
                case "recycle.pending": return T("txnRecycleHold");
                case "recycle.review": return T("txnRecycleReview");
                case "power.production": return T("txnStoredPower");
                case "power.charge": return T("txnPowerCharge");
                case "power.draw": return T("txnPowerUsed");
                case "converter": return T("txnMeter");
                case "material.basis": return T("txnMaterialBase");
                case "inventory.partial": return T("txnCountShort");
                case "energy.base": return T("txnEnergyBase");
                case "card.write.start": return T("txnWriteIn");
                case "card.write.finish": return T("txnWriteOut");
                case "card.write.review": return T("txnWriteReview");
                case "module.restore.start": return T("txnModuleIn");
                case "module.restore.finish": return T("txnModuleOut");
                case "module.restore.review": return T("txnModuleReview");
                case "module.strip.start": return T("txnStripModuleIn");
                case "module.strip.finish": return T("txnStripModuleOut");
                case "module.strip.review": return T("txnStripModuleReview");
                case "inventory.in": return T("txnFound");
                case "inventory.out": return T("txnDiscrepancy");
                case "inventory.reason": return T("txnStockReason");
                case "energy.in": return T("txnMoreCharge");
                case "material.transfer": return T("txnRepack");
                case "recycle.orphan": return T("txnRecycleOrphan");
                case "dismantle.stage.start": return T("txnStageStart");
                case "dismantle.stage.finish": return T("txnStageFinish");
                case "dismantle.start": return T("txnDismantle");
                case "dismantle.finish": return T("txnDismantled");
                case "dismantle.review": return T("txnDismantleCheck");
                case "afterhours.abandon": return T("txnAbandon");
                case "story.serpico.food": return T("txnSerpicoFood");
                case "afterhours.unmatched": return T("txnAfterHoursCheck");
                case "paper.delivery": return T("txnPaper");
                case "information.paper": return T("txnInfoPaper");
                case "theft.mismatch":
                case "seizure.mismatch":
                case "repo.mismatch":
                case "trash.mismatch": return T("txnRemovalCheck");
                case "liquid.move": return T("txnLiquidMove");
                case "liquid.tap": return T("txnLiquidTap");
                case "liquid.drain": return T("txnLiquidDrain");
                case "liquid.check": return T("txnLiquidCheck");
                case "water.start": return T("txnWaterStart");
                case "water.collect": return T("txnWaterCollect");
                case "water.purify": return T("txnWaterPurify");
                case "water.check": return T("txnWaterCheck");
                case "power.batch": return T("txnBatchPower");
                case "barter.reward": return T("txnRewardChoice");
                case "story.eleanor.food": return T("txnMeals");
                case "story.eleanor.crate": return T("txnCrate");
                case "story.eleanor.farewell.grant": return T("txnPerfume");
                case "story.eleanor.farewell.mismatch": return T("txnPerfumeCheck");
                case "story.aug.reward": return T("txn0");
                case "story.serpico.aid": return T("txn1");
                case "story.disposal.service": return T("txn2");
                case "story.order.fee": return T("txn3");
                case "story.forced.purchase": return T("txn4");
                case "story.lou.locker": return T("txn5");
                case "story.lou.handover": return T("txn6");
                case "story.lou.return": return T("txn7");
                case "story.report.fine": return T("txn8");
                case "story.stolen.reward": return T("txn9");
                case "story.inspection.fine": return T("txn10");
                case "story.security.fine": return T("txn11");
                case "story.blackmail": return T("txn12");
                case "story.georgio.help": return T("txn13");
                case "story.eleanor.aid": return T("txn14");
                case "story.eleanor.bail": return T("txn15");
                case "story.eleanor.bounty": return T("txn16");
                case "story.appraisal.join": return T("txn17");
                case "story.appraisal.promotion": return T("txn18");
                case "story.lou.settle": return T("txn19");
                case "story.lou.intro": return T("txn20");
                case "story.lou.collection": return T("txn21");
                case "story.cartel.stipend": return T("txn22");
                case "story.cartel.delivery": return T("txn23");
                case "refund": return T("txn24");
                case "compensation": return T("txn25");
                case "prize": return T("txn26");
                case "appraisal": return T("txn27");
                case "report.reward": return T("txn28");
                case "customer.reward": return T("txn29");
                case "information": return T("txn30");
                case "upgrade": return T("txn31");
                case "upgrade.item": return T("txnImprove");
                case "upgrade.unmatched":
                case "upgrade.check.error": return T("txnImproveCheck");
                case "wholesale": return T("txn32");
                case "vending.sale": return T("txn33");
                case "fountain.sale": return T("txn34");
                case "fountain.cost": return T("txn35");
                case "vending.collect": return T("txn36");
                case "mortgage.down": return T("txn37");
                case "mortgage.loan": return T("txn38");
                case "mortgage.principal": return T("txn39");
                case "mortgage.interest": return T("txn40");
                case "mortgage.review": return T("txnMortgageReview");
                case "mortgage.terms":
                case "mortgage.balance":
                case "mortgage.schedule": return T("txnMortgageUnknown");
                case "opening.rent": return T("txnOpeningRent");
                case "property": return T("txn41");
                case "Georgio.opening": return T("txnGeorgioOpening");
                case "Georgio.loan": return T("txn42");
                case "Georgio.principal": return T("txn43");
                case "Georgio.return": return T("txn44");
                case "network": return T("txn45");
                case "permit": return T("txn46");
                case "repair": return T("txn47");
                case "repair.extractor": return T("txnExtractorRepair");
                case "repair.reactor": return T("txnReactorRepair");
                case "repair.check":
                case "repair.check.error": return T("txnRepairCheck");
                case "theft": return T("txn48");
                case "trash": return T("txn49");
                case "front.clear": return T("txnFrontClear");
                case "front.clear.mismatch": return T("txnFrontCheck");
                case "seizure": return T("txn50");
                case "meal": return T("txn51");
                case "scavenge": return T("txn52");
                case "repo": return T("repo");
                default: return T(e.Kind==Kind.Buy && e.FreeReceipt?"noCharge":"k"+e.Kind);
            }
        }
        static bool Has(string text,string term) => text!=null && text.IndexOf(term,StringComparison.OrdinalIgnoreCase)>=0;
        static bool Match(Entry e,int i)
        {
            if(v.Services && !e.Id.StartsWith("service/",StringComparison.Ordinal)) return false;
            if(!CashMovements.Matches(Book,e,v.Activity,v.CashFlow)) return false;
            if(v.Adjustment && ShopSummary.Contribution(e,v.Focus)==0) return false;
            if(v.Focus!=null && !v.Adjustment && !ShopSummary.Touches(e,v.Focus)) return false;
            if(v.CashFlow.HasValue && !Report.InFlow(Book,e,v.CashFlow.Value,!v.SealedOnly)) return false;
            if(!Reconciliation.Match(e,v.Quality)) return false;
            if(v.Account>0 && !e.Lines.Any(l=>l.Debit==Accounts[v.Account-1] || l.Credit==Accounts[v.Account-1])) return false;
            if(v.Type>0 && e.Kind!=Kinds[v.Type-1]) return false;
            string q=v.Filter;
            if(v.Exact) return ProbablyAccountant.Book.Mentions(e,q);
            return q=="" || Has(e.Id,q) || Has(e.Item,q) || Has(ItemNames.Details(e.Item),q) ||
                Has(e.Item,"/wine_bottle") && Has(ItemNames.Details(e.Item,Book,i),q) || Has(VoucherId(i),q) || Has(Summary(e),q) ||
                e.Lines.Any(l=>Has(l.Item,q) || Has(ItemNames.Lot(l.Item),q) ||
                    Has(l.Item,"/wine_bottle") && Has(ItemNames.At(Book,l.Item,i),q) || Has(T("a"+l.Debit),q) || Has(T("a"+l.Credit),q));
        }
        static void Voucher(int i)
        {
            var e=Book.Journal[i];
            Text(VoucherId(i)+"  /  "+T("day",e.Day)+"  /  "+Summary(e)+"  "+Status(e),910,true);
            ui.Last.text.fontSize=23;
            Rule(904,2);
            if(e.ReviewMissing || StockEvidence.Group(e) || Reconciliation.Pending(e)) Text(Reason(e),895,e.ReviewMissing);
            if(e.RelatedVoucher>0 && e.RelatedVoucher<=i)
            {
                int source=e.RelatedVoucher-1;
                Button(T("countLink",VoucherId(source)),()=>Navigate("voucher",x=>x.Selected=source),345);
            }
            string basis=EstimateBasis(e);
            if(basis!=null) Text(basis,895);
            if(e.Id.StartsWith("commissary.",StringComparison.Ordinal))
            {
                if(e.Id.StartsWith("commissary.redeem#",StringComparison.Ordinal)) Text(T("stampRedeemed"),890);
                if(e.Id.StartsWith("commissary.buy#",StringComparison.Ordinal)) Text(T("stampPurchased"),890);
                Button(T("commissaryBalance"),()=>Find(ProbablyAccountant.Book.CommissaryKey),280);
            }
            if(e.Id.StartsWith("paper.delivery#",StringComparison.Ordinal)) Text(T("paperNote"),890);
            if(e.Id.StartsWith("information.paper#",StringComparison.Ordinal)) Text(T("infoPaperNote"),890);
            if(e.Id.StartsWith("liquid.tap/",StringComparison.Ordinal)) Text(T("tapNote"),890);
            if(e.Id.StartsWith("water.collect#",StringComparison.Ordinal) || e.Id.StartsWith("water.collect/fill#",StringComparison.Ordinal)
                || e.Id.StartsWith("water.purify#",StringComparison.Ordinal))
                Text(T("waterNote"),890);
            if(e.Id.StartsWith("liquid.move/",StringComparison.Ordinal) || e.Id.StartsWith("liquid.drain#",StringComparison.Ordinal))
                Text(T("pourNote"),890);
            if(e.FreeReceipt) Text(T(e.Kind==Kind.Buy?"noChargeNote":"giftNote"),895,true);
            if(e.ZeroExit) Text(T("zeroExitNote"),895,true);
            if(e.Kind==Kind.Sell && !e.Lines.Any(l=>l.Debit==A.Cash)) Text(T("noProceeds"),895,true);
            if(e.Kind==Kind.Gap) Text(T("gapNote"),895);
            if(e.Id.StartsWith("stock.correction/",StringComparison.Ordinal))
            {
                Text(T("correctionNote"),890);
                Row();
                foreach(int idx in e.Lines.SelectMany(line=>Reconciliation.Sources(Book,e.Day,line)).Distinct().Take(5))
                    Button(VoucherId(idx),()=>Navigate("voucher",x=>x.Selected=idx),148);
                End();
            }
            string names=string.IsNullOrEmpty(e.Item)?null:ItemNames.Details(e.Item,Book,i);
            var recipe=ProductionCard.Read(e);
            if(recipe!=null)
            {
                Production(i,recipe);
                if(!v.AllLines) { RawEntry(e,names); return; }
            }
            if(!string.IsNullOrEmpty(names)) Text(names);
            QuantityLinks(e,i);
            if(e.Kind==Kind.Seal) DaySlip(e,i);
            if(e.Kind==Kind.Policy) Text(T("policynow")+"   "+T(e.Impairment?"on":"off"));
            TransferNote(i);
            var flow=Flow.None;
            bool different=false;
            foreach(var l in e.Lines)
            {
                if(l.Flow==Flow.None) continue;
                if(flow!=Flow.None && l.Flow!=flow) {different=true; break;}
                flow=l.Flow;
            }
            if(flow!=Flow.None && !different) Compact(T("f"+flow),890,true);
            if(e.Lines.Count!=0)
            {
                Row(); Text(T("debit"),238,true); Text(T("credit"),238,true); RightLabel(T("amount"),130,true); Text("  "+T("lot"),262,true); End();
            }
            foreach(var l in e.Lines)
            {
                Row();
                Button(T("a"+l.Debit),()=>TraceDay(e.Day,l.Debit),238);
                Button(T("a"+l.Credit),()=>TraceDay(e.Day,l.Credit),238);
                Figure(N(l.Amount),130);
                if(!string.IsNullOrEmpty(l.Item)) LotLink(l.Item,262,i);
                End();
                if(different && l.Flow!=Flow.None) Text(T("f"+l.Flow));
            }
            if(e.Lines.Count!=0)
            {
                Rule(904,1);
                Row(); Text(T("debit")+" = "+T("credit"),482,true);
                Figure(N(e.Lines.Sum(l=>l.Amount)),130,true);End();
                decimal cash=e.Lines.Sum(l=>l.Delta(A.Cash));
                if(cash!=0){Row();Text(T("cashActivity"),482); Figure(N(cash),130);End();}
                decimal? gross=e.SaleGross;
                if(gross.HasValue)
                {
                    Row();Shade(true);
                    Text(T(e.Estimated?"memoEstGross":"memoGross"),482,true);
                    Figure(N(gross.Value),130,true);End();
                }
            }
            ShopVoucher(i);
            RelatedVouchers(i);
            RawEntry(e,names);
        }

        static void RawEntry(Entry e,string names)
        {
            Button(T(v.Raw?"hideSource":"showSource"),()=>{Remember();v.Raw=!v.Raw;Render();},248,v.Raw);
            if(!v.Raw) return;
            Text(T("source")+"   "+e.Id);
            if(!string.IsNullOrEmpty(e.Item))
            {
                var raw=e.Item.Replace("←","<-").Replace("→","->");
                if(names!=raw) {Text(T("sourceItem")+"   "+raw);ui.Last.text.fontSize=15;}
            }
        }
        static void TraceDay(int day,A a) => Navigate("tDaily",x=>{
            x.From=x.To=day;x.Span=1;x.Account=Array.IndexOf(Accounts,a);x.SingleAccount=x.Account>=0;
        });
        static void Find(string term) => Navigate("journal",x=>{x.From=Book.First;x.To=Book.Day;x.Span=x.To-x.From+1;x.Filter=term;x.Exact=true;});
        static void LotLink(string key,float width,int index=-1)
        {
            string label=ItemNames.At(Book,key,index);
            Link(ItemNames.IndexLabel(label,"",width>260?36:28),()=>Find(key),width);
            Hint((label==key?key:label+"\n"+key).Replace("<","(").Replace(">",")"));
        }
    }
}
