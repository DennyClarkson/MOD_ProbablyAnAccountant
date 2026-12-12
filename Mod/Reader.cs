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
            public int From,To,Span,Offset,Type,Account,Selected=-1;
            public A[] Focus;
            public Flow? CashFlow;
            public bool Full,Weekly,Compare;
            public int Sheet,Chart,Expanded=-1;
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
        static A[] Accounts;
        static Kind[] Kinds;
        static bool legacy;
        static readonly string[] Menu={"tDaily","journal","lots","trial","statements","history","ratios","valuation","charts","notes"};
        static readonly Stack<View> Back=new Stack<View>();
        static View v,mark;
        static Book Book=>Main.Current;
        static CustomUIBuilder ui;
        static Report r,prior;
        public static string N(decimal value)=>value.ToString("#,##0.##",CultureInfo.InvariantCulture);
        public static void Clear() { Close(); ItemNames.Clear(); Paper.Clear(); mark=null; Back.Clear(); v=null; }
        public static void Close()
        {
            if(CustomUIManager.Instance!=null && CustomUIManager.Instance.GetWindow(Window)!=null)
                CustomUIManager.Instance.CloseWindow(Window);
            ui=null; scroll=null; r=prior=null;notice=null;
        }
        public static void Open(bool reports)
        {
            if(Book==null) return;
            Back.Clear();
            legacy=Book.Journal.Any(e=>e.Kind==Kind.Depreciation);
            Accounts=Enum.GetValues(typeof(A)).Cast<A>().Where(a=>legacy || a!=A.Accum && a!=A.Depreciation).ToArray();
            Kinds=Enum.GetValues(typeof(Kind)).Cast<Kind>().Where(k=>legacy || k!=Kind.Depreciation).ToArray();
            v=new View{Page=reports?"statements":"tDaily"};
            Current(reports?Period.Week:1);
        }
        static void Current(int unit)
        {
            v.Span=unit; v.From=Period.Start(Book.Day,unit);
            v.To=unit==1?Book.Day:Book.Day-1;
            v.Offset=0; Refresh();
        }
        static bool Live(string page)=>page=="journal" || page=="tDaily";
        static void Navigate(string page,Action<View> init=null)
        {
            Push();
            var previous=v;
            v=new View { Page=page,From=v.From,To=v.To,Span=v.Span,Full=v.Full };
            if(Live(page) && !Live(previous.Page))
            {
                v.From=v.To=Book.Day; v.Span=1;
            }
            else if(page!="voucher" && !Live(page) && v.To==Book.Day)
            {
                v.From=Period.Start(Book.Day,Period.Week); v.To=Book.Day-1; v.Span=Period.Week;
            }
            init?.Invoke(v);
            Render();
        }
        static void Jump(int day,int length,string page,bool sealedOnly=false)
        {
            if(day<1 || day>Book.Day) return;
            Navigate(page,x=>{
                x.From=day; x.Span=length;
                x.To=Math.Min(day+length-1,!sealedOnly && Live(page)?Book.Day:Book.Day-1);
            });
        }
        static int Sibling(int direction)
        {
            int length=Math.Max(1,v.Span);
            if(length!=1 && length!=Period.Week && length!=Period.Month) return -1;
            int first=Period.Start(v.From,length)+length*direction;
            int last=Live(v.Page)?Book.Day:Book.Day-1;
            if(first<1 || first>last || first+length<=Book.First) return -1;
            return first;
        }
        static void Browse(int direction)
        {
            int first=Sibling(direction);
            if(first<1) return;
            v.From=first; v.To=Math.Min(first+v.Span-1,Live(v.Page)?Book.Day:Book.Day-1);
            v.Offset=0; Refresh();
        }
        static void Button(string text,Action onClick,float width=100,bool active=false,bool chapter=false,float height=34,bool enabled=true)
        {
            var source=Book;
            ui.AddButton(text,()=>{try {if(enabled && source!=null && ReferenceEquals(source,Book)) onClick();}catch(Exception ex){Main.Warn(ex.ToString());}});
            var e=ui.Last.SetPreferredSize(width,height).SetFixedWidth(width);
            if(!enabled) e.SetInteractable(false);
            if(e.text)
            {
                e.text.enableAutoSizing=true; e.text.fontSizeMin=13; e.text.fontSizeMax=chapter?20:18;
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
        static void Export()
        {
            int from=Math.Max(v.From,Book.First),to=Math.Min(v.To,Book.Day);
            try
            {
                if(!Book.Entries(from,to).Any()) notice=T("exportNone");
                else
                {
                    byte[] data=LedgerCsv.Export(Book,from,to,key=>T(key),Summary);
                    var name="exports/D"+from+"-"+to+"-"+DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fffffff",CultureInfo.InvariantCulture)+".csv";
                    ModHelper.WriteModDataFileBytes(Id,name,data);
                    byte[] check=ModHelper.ReadModDataFileBytes(Id,name);
                    if(check==null || !check.SequenceEqual(data)) throw new InvalidOperationException("CSV readback");
                    notice=T("exported",from,to,ModHelper.GetModDataFolder(Id).Replace('\\','/')+"/"+name);
                }
            }
            catch(Exception ex) { notice=T("exportError");Main.Warn(ex.Message); }
            Render();
        }
        static void Render()
        {
            if(Book==null || CustomUIManager.Instance==null) return;
            ItemNames.Prepare();
            Vector2? pos=ui?.Handle?.root ? ((RectTransform)ui.Handle.root.transform).anchoredPosition : (Vector2?)null;
            int to=Math.Min(v.To,Book.Day-1);
            r=new Report(Book,v.From,to);
            int shift=Math.Max(v.Span,Math.Max(1,to-v.From+1));
            int pFrom=v.From-shift,pTo=v.Full?v.From-1:to-shift;
            prior=pFrom>=1 && pTo>=Book.First && pFrom<=pTo?new Report(Book,pFrom,pTo):null;
            if(prior!=null && prior.Days==0) prior=null;
            bool daily=v.Page=="tDaily" || v.Page=="journal" || v.Page=="voucher" || v.Page=="lots";
            ui=CustomUIManager.Window(Window,"C S A     /     "+T(daily?"daily":"reports")+"     ·     "+T("day",Book.Day),
                CustomUIManager.LAYER_PAPER).SetSize(Paper.Width,Paper.Height).SetDraggable(true);
            Contents();
            Toolbar(to);
            ui.BeginScrollFlexible(360);
            scroll=ui.CurrentContainer.GetComponentInParent<ScrollRect>(true);
            switch(v.Page)
            {
                case "tDaily": DailyT(); break;
                case "journal": Journal(); break;
                case "voucher": Voucher(v.Selected); break;
                case "lots": Lots(); break;
                case "history": History(); break;
                case "trial": Ledger(); break;
                case "account": Account(); break;
                case "statements": Statements(); break;
                case "ratios": AnalysisPages.Ratios(ui,r,prior,a=>Focus(a),v.Expanded,index=>v.Expanded=index); break;
                case "valuation": AnalysisPages.Valuation(ui,Book,r); break;
                case "charts": Charts.Show(ui,Book,v.From,to,shift,d=>Jump(d,1,"tDaily"),
                    v.Chart,v.Weekly,v.Compare,(i,w,c)=>{v.Chart=i;v.Weekly=w;v.Compare=c;}); break;
                case "notes":
                    Row();
                    Button(T("mode")+"  /  "+T(Main.Desktop?"calendar":"desktop"),()=>{Main.Switch(true);Render();},295);
                    Button(T("impair")+" · "+T(Main.Impair?"on":"off"),()=>{Main.ToggleImpairment();Render();},370);
                    End();
                    AnalysisPages.Notes(ui,r); break;
            }
            End();
            Paper.Apply(ui.Handle,daily);
            ui.Show();
            if(pos.HasValue) ui.Handle.SetPosition(pos.Value);
            if(scroll)
            {
                CustomUIBuilder.RebuildLayout(ui.Handle.ContentRoot);
                scroll.verticalNormalizedPosition=v.Scroll;
            }
        }
        static IEnumerable<TItem> Paginate<TItem>(List<TItem> items)
        {
            int count=Math.Max(1,(items.Count+Rows-1)/Rows);
            v.Offset=Math.Min(v.Offset,count-1);
            Row();
            if(v.Offset>0) Button("‹",()=>{v.Offset--;Refresh();},55);
            Text(T("pages",v.Offset+1,count),140,true);
            if(v.Offset+1<count) Button("›",()=>{v.Offset++;Refresh();},55);
            End();
            if(items.Count==0) Text(T("noEntry"));
            return items.Skip(v.Offset*Rows).Take(Rows);
        }
        static void History()
        {
            var periods=new List<(int lo,int span)>();
            foreach(int span in new[]{Period.Month,Period.Week})
                for(int d=Book.Day<=1?0:Period.Start(Book.Day-1,span);d+span-1>=Book.First && d>0;d-=span) periods.Add((d,span));
            foreach(var p in Paginate(periods.OrderByDescending(p=>p.lo+p.span).ToList()))
            {
                int last=Math.Min(p.lo+p.span-1,Book.Day-1);
                var s=new Report(Book,p.lo,last);
                Row();
                Button(T(p.span==Period.Week?"weekly":"monthly",Period.Number(p.lo,p.span)),
                       ()=>Jump(p.lo,p.span,"statements"),158);
                Text(Range(p.lo,last),174);
                Text(T(!s.Complete || s.Days!=p.span?"partial":s.Verified?"verified":"pending"),254);
                if(s.Days>0) Text(T("net")+"  "+N(s.Profit),172);
                Button(T("journal"),()=>Jump(p.lo,p.span,"journal",true),112);
                End();
            }
        }
        static string VoucherId(int i)=>"V"+(i+1).ToString("D5");
        static string Status(Entry e)=>e.Missing && e.Estimated?T("estimated")+" · "+T("missing"):
            e.Missing?T("missing"):e.Estimated?T("estimated"):"";
        static string Summary(Entry e)
        {
            if(e.Id.StartsWith("service/",StringComparison.Ordinal))
            {
                string service=e.Id.Substring(e.Id.LastIndexOf('/')+1);
                return T(service==StoreService.POWER_SERVICE?"svcPower":
                    service==StoreService.JANITORIAL_SERVICE?"svcClean":
                    service==StoreService.INSURANCE_SERVICE?"svcCover":"svcOther");
            }
            int end=e.Id.IndexOfAny(new[]{'#','/'});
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
                case "story.georgio.luck.mismatch":
                case "story.georgio.loan.mismatch":
                case "story.appraisal.promotion.mismatch":
                case "story.mentor.mismatch":
                case "story.shareholder.mismatch":
                case "story.supplier.mismatch": return T("txnStoryCheck");
                case "print.resume": return T("txnResumePrint");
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
                case "wholesale": return T("txn32");
                case "vending.sale": return T("txn33");
                case "fountain.sale": return T("txn34");
                case "fountain.cost": return T("txn35");
                case "vending.collect": return T("txn36");
                case "mortgage.down": return T("txn37");
                case "mortgage.loan": return T("txn38");
                case "mortgage.principal": return T("txn39");
                case "mortgage.interest": return T("txn40");
                case "property": return T("txn41");
                case "Georgio.loan": return T("txn42");
                case "Georgio.principal": return T("txn43");
                case "Georgio.return": return T("txn44");
                case "network": return T("txn45");
                case "permit": return T("txn46");
                case "repair": return T("txn47");
                case "theft": return T("txn48");
                case "trash": return T("txn49");
                case "seizure": return T("txn50");
                case "meal": return T("txn51");
                case "scavenge": return T("txn52");
                case "repo": return T("repo");
                default: return T("k"+e.Kind);
            }
        }
        static bool Has(string text,string term) => text!=null && text.IndexOf(term,StringComparison.OrdinalIgnoreCase)>=0;
        static bool Match(Entry e,int i)
        {
            if(v.CashFlow.HasValue && (!Book.IsClosed(e.Day) || !e.Lines.Any(l=>l.Flow==v.CashFlow.Value))) return false;
            if(v.Account>0 && !e.Lines.Any(l=>l.Debit==Accounts[v.Account-1] || l.Credit==Accounts[v.Account-1])) return false;
            if(v.Type>0 && e.Kind!=Kinds[v.Type-1]) return false;
            string q=v.Filter;
            return q=="" || Has(e.Id,q) || Has(e.Item,q) || Has(ItemNames.Details(e.Item),q) || Has(VoucherId(i),q) || Has(Summary(e),q) ||
                e.Lines.Any(l=>Has(l.Item,q) || Has(ItemNames.Lot(l.Item),q) || Has(T("a"+l.Debit),q) || Has(T("a"+l.Credit),q));
        }
        static void Journal()
        {
            int day=v.From;
            string query=v.Filter;
            Row();
            ui.AddInput(T("date"),day.ToString(),s=>{if(int.TryParse(s,out int d)) day=d;});
            ui.Last.SetPreferredSize(74,30);
            ui.AddInput(T("search"),query,s=>query=s.Trim(),onTyping:s=>query=s.Trim());
            ui.Last.SetPreferredSize(300,30);
            Button(T("query"),()=>{
                if(day!=v.From && day>=1 && day<=Book.Day) {v.From=v.To=day;v.Span=1;}
                v.Filter=query;v.Offset=0;Refresh();
            },88);
            Button(T("all"),()=>{v.From=Book.First;v.To=Book.Day;v.Span=Book.Day-Book.First+1;v.Offset=0;Refresh();},88);
            if(Sibling(-1)>0)
                Button(T("compareItems"),()=>{Push();Browse(-1);},172);
            End();
            Row();
            ui.AddDropdown(new[]{T("subject")+" · "+T("all")}.Concat(Accounts.Select(a=>T("a"+a))).ToArray(),v.Account,
                i=>{if(i!=v.Account){v.Account=i; v.Offset=0;Refresh();}});
            ui.Last.SetPreferredSize(268,30);
            ui.AddDropdown(new[]{T("all")}.Concat(Kinds.Select(k=>T("k"+k))).ToArray(),v.Type,
                i=>{if(i!=v.Type){v.Type=i;v.Offset=0;Refresh();}});
            ui.Last.SetPreferredSize(236,30);
            Button(T("tView"),()=>Navigate("tDaily",x=>{x.From=Back.Peek().From;x.To=Back.Peek().To;x.Span=Back.Peek().Span;x.Account=Math.Max(0,Back.Peek().Account-1);}),145);
            End();
            int lo=Book.FirstIndex(v.From),hi=Book.FirstIndex(v.To+1);
            var list=Enumerable.Range(lo,hi-lo).Where(i=>{
                var e=Book.Journal[i];return e.Day>=v.From && e.Day<=v.To && Match(e,i);
            }).Reverse().ToList();
            foreach(int i in Paginate(list))
            {
                var e=Book.Journal[i];
                Row();
                Button(VoucherId(i),()=>Navigate("voucher",x=>x.Selected=i),108);
                Text(T("day",e.Day),85); Text(Summary(e),177,true);
                Text(string.IsNullOrEmpty(e.Item)?e.Id:ItemNames.Details(e.Item),346);
                Text(e.Missing?T(e.Estimated?"estBoth":"missingShort"):e.Estimated?T("estShort"):"",162); End();
            }
        }
        static void Voucher(int i)
        {
            var e=Book.Journal[i];
            Text(VoucherId(i)+"  /  "+T("day",e.Day)+"  /  "+Summary(e)+"  "+Status(e),910,true);
            ui.Last.text.fontSize=23;
            Rule(904,2);
            Text(T("source")+"   "+e.Id);
            if(!string.IsNullOrEmpty(e.Item))
            {
                var names=ItemNames.Details(e.Item);
                Text(names);
                var raw=e.Item.Replace("←","<-").Replace("→","->");
                if(names!=raw) { Text(T("sourceItem")+"   "+raw); ui.Last.text.fontSize=15; }
            }
            if(e.Kind==Kind.Start || e.Kind==Kind.Finish || e.Kind==Kind.Base)
            {
                int split=e.Item.IndexOfAny(new[]{'←','→'});
                if(split>0) Button(T("productionTrace"),()=>Find(e.Item.Substring(0,split).Trim()),290);
            }
            if(e.Kind==Kind.Policy || e.Kind==Kind.Seal) Text(T("policynow")+"   "+T(e.Impairment?"on":"off"));
            Row(); Text(T("debit"),238,true); Text(T("credit"),238,true); RightLabel(T("amount"),130,true); Text("  "+T("lot"),262,true); End();
            foreach(var l in e.Lines)
            {
                Row();
                Button(T("a"+l.Debit),()=>TraceDay(e.Day,l.Debit),238);
                Button(T("a"+l.Credit),()=>TraceDay(e.Day,l.Credit),238);
                Figure(N(l.Amount),130);
                if(!string.IsNullOrEmpty(l.Item)) LotLink(l.Item,262);
                End();
                if(l.Flow!=Flow.None) Text(T("f"+l.Flow));
            }
            if(e.Lines.Count!=0)
            {
                Rule(904,1);
                Row(); Text(T("debit")+" = "+T("credit"),482,true);
                Figure(N(e.Lines.Sum(l=>l.Amount)),130,true);End();
                decimal cash=e.Lines.Sum(l=>l.Delta(A.Cash));
                if(cash!=0){Row();Text(T("cashActivity"),482); Figure(N(cash),130);End();}
            }
        }
        static void TraceDay(int day,A a) => Navigate("journal",x=>{x.From=x.To=day;x.Span=1;x.Account=Array.IndexOf(Accounts,a)+1;});
        static void Find(string term) => Navigate("journal",x=>{x.From=Book.First;x.To=Book.Day;x.Span=x.To-x.From+1;x.Filter=term;});
        static void LotLink(string key,float width)
        {
            string label=ItemNames.Lot(key);
            Link(ItemNames.Short(label,width>260?36:28),()=>Find(key),width);
            ui.WithTooltip((label==key?key:label+"\n"+key).Replace("<","(").Replace(">",")"));
        }
        static void Lots()
        {
            Text(T("lotToday"));
            Row(); Text(T("lot"),332,true);
            foreach(string key in new[]{"qty","cost","reserve","carrying"}) RightLabel(T(key),110,true);
            End();
            foreach(var p in Paginate(Book.Lots.OrderBy(x=>x.Key).ToList()))
            {
                var lot=p.Value;
                Row(); LotLink(p.Key,332); Figure(N(lot.Qty),110);
                Figure(lot.Missing?"—":N(lot.Cost),110);Figure(N(lot.Reserve),110);
                Figure(lot.Missing?"—":N(lot.Net),110);
                Text(lot.Missing?T("unknown"):lot.Estimated?T("estShort"):"",109); End();
            }
        }
    }
}
