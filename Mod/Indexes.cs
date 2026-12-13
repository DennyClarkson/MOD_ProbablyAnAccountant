using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using static ProbablyAccountant.L;

namespace ProbablyAccountant
{
    internal static partial class Reader
    {
        const int SummaryWidth=213, DetailWidth=238;
        static void Choice(string[] labels,int selected,int width,Action<int> apply)
        {
            ui.AddDropdown(labels,selected,i=>{
                if(i==selected || i<0 || i>=labels.Length) return;
                apply(i);v.Offset=0;Refresh();
            });
            ui.Last.SetPreferredSize(width,34).SetFixedWidth(width);
        }

        // TMP sends onEndEdit on a simple focus change as well. Only an
        // explicit submit should rebuild the window under the pointer.
        static void OnReturn(Action apply)
        {
            var source=Book;
            var view=v;
            var field=ui.Last.input;
            if(!field) return;
            field.onSubmit.AddListener(_=>{
                if(!field || field.wasCanceled || !ReferenceEquals(v,view) || source==null ||
                    !ReferenceEquals(source,Book)) return;
                try { apply(); }
                catch(Exception ex) { Main.Warn(ex.ToString()); }
            });
        }

        static void Search(string value, int width, Action<string> submit,Action apply,string hint="search")
        {
            Action<string> change=s=>submit((s??"").Trim());
            ui.AddInput(T(hint),value,change,onTyping:change);
            ui.Last.SetPreferredSize(width,34).SetFixedWidth(width);
            OnReturn(apply);
        }

        static void ClearButton(TMP_InputField search,bool active)
        {
            // A typed but unsubmitted query should be dismissible in one tap.
            Button(T("clearFilter"),ClearFilters,112,enabled:true);
            if(active || !search) return;
            var clear=ui.Last.button;
            Paper.EnableTurn(clear,!string.IsNullOrEmpty(search.text));
            search.onValueChanged.AddListener(value=>Paper.EnableTurn(clear,!string.IsNullOrEmpty(value)));
        }

        static void ClearFilters()
        {
            v.Filter=""; v.Account=v.Type=v.Quality=v.Offset=v.Until=0; v.CashFlow=null;v.Exact=false;
            v.Focus=null;v.Metric=null;v.Services=v.Adjustment=false;v.Activity=ActivityFilter.All;v.Filters=false;
            Refresh();
        }

        static void Compact(string value,float width,bool accent=false)
        {
            Text(value,width,accent);
            var text=ui.Last.text;
            text.enableAutoSizing=true; text.fontSizeMax=18; text.fontSizeMin=13;
            text.enableWordWrapping=false;
        }

        static bool ComponentDetail=>v.Focus!=null && v.Activity==ActivityFilter.Activity;
        static decimal DetailAmount(Entry e)=>ComponentDetail?ShopSummary.Contribution(e,v.Focus):
            CashMovements.Amount(e,v.Activity,v.CashFlow);

        static bool HasFilters=>v.Services || v.Exact || v.Filter!="" || v.CashFlow.HasValue || v.Account!=0 ||
            v.Type!=0 || v.Quality!=0 || v.Activity!=ActivityFilter.All || v.Focus!=null;

        static void Journal()
        {
            if(v.Until>0) Text(T("sourceLimit",VoucherId(v.Until-1)),896,true);
            if(v.Exact)
            {
                string key=v.Filter;
                bool available=v.Until==0 && Book.Lots.ContainsKey(key);
                Row();
                Text(T("exactLot",ItemNames.At(Book,key,v.Until-1)),available?627:896,true);
                Hint(key.Replace("<","(").Replace(">",")"));
                if(available) Button(T("openLotCard"),()=>OpenLot(key),260);
                End();
            }
            // Keep an exact lot key out of the search input. Changing dates,
            // sorting or exposing filters must not weaken an exact match.
            string query=v.Exact?"":v.Filter;
            void ApplyQuery()
            {
                if(v.Exact && query.Length==0) return;
                v.Exact=false;
                v.Filter=query;
            }
            void Filter() { ApplyQuery();v.Offset=0;Refresh(); }
            bool filtered=HasFilters;
            int lo=Book.FirstIndex(v.From),hi=v.Until>0?v.Until:
                v.To==int.MaxValue?Book.Journal.Count:Book.FirstIndex(v.To+1);
            // The unfiltered journal is contiguous. Avoid enumerating it
            // just to display the newest ten vouchers.
            List<int> matches=null;
            decimal total=0;
            bool sum=ComponentDetail || v.Activity==ActivityFilter.Received || v.Activity==ActivityFilter.Paid ||
                v.CashFlow.HasValue && v.CashFlow.Value!=Flow.None;
            if(filtered)
            {
                matches=new List<int>();
                var candidates=v.Exact?Book.MentionIndices(v.Filter,lo,hi):Enumerable.Range(lo,Math.Max(0,hi-lo));
                foreach(int i in candidates)
                {
                    var entry=Book.Journal[i];
                    if(!Match(entry,i)) continue;
                    matches.Add(i);
                    if(sum) total+=DetailAmount(entry);
                }
            }
            bool show=v.Filters;
            Row();
            Search(query,310,s=>query=s,Filter,v.Exact?"lotReplace":"search");
            var search=ui.Last.input;
            Button(T("query"),Filter,91);
            Button(T("everyDate"),()=>{
                ApplyQuery();v.Until=v.Matched=v.Anchor=0;v.SealedOnly=false;
                v.From=Book.First;v.To=Book.Day;v.Span=Book.Day-Book.First+1;
                v.Offset=0;Refresh();
            },125);
            Button(T(show?"hideFilters":"showFilters"),()=>{ApplyQuery();v.Filters=!show;Refresh();},122,show);
            ClearButton(search,filtered || v.Until>0 || show);
            Button(T("tView"),()=>Section("tDaily"),111);
            End();
            if(filtered || v.Until>0)
            {
                var names=new List<string>();
                if(v.Services) names.Add(T("servicePayments"));
                if(v.Activity==ActivityFilter.Received || v.Activity==ActivityFilter.Paid)
                    names.Add(T(v.Activity==ActivityFilter.Received?"shopReceived":"shopPaid"));
                if(v.Activity==ActivityFilter.Activity && !ComponentDetail) names.Add(T("activityOnly"));
                if(v.Focus!=null) names.Add(T(v.Metric));
                if(v.Account>0) names.Add(T("a"+Accounts[v.Account-1]));
                if(v.Type>0) names.Add(T("k"+Kinds[v.Type-1]));
                if(v.Quality>0) names.Add(T(Reconciliation.Filters[v.Quality]));
                if(v.CashFlow.HasValue) names.Add(T("f"+v.CashFlow.Value));
                if(names.Count!=0)
                {
                    var label=string.Join("  ·  ",names);
                    if(sum)
                    {
                        Row(); Shade(true);
                        Compact("  "+T("filtersUsed",label),578,true);
                        RightLabel(T(v.Adjustment?"effectSum":ComponentDetail?"profitSum":"cashSum",Signed(total)),314,true);
                        End();
                    }
                    else Compact(T("filtersUsed",label),896,true);
                }
            }
            if(v.Adjustment) Compact(T("effectGuide"),895);
            if(show)
            {
                Row();
                Choice(new[]{T("anyAccount")}.Concat(Accounts.Select(a=>T("a"+a))).ToArray(),v.Account,239,
                    i=>{v.Account=i;ApplyQuery();});
                Choice(new[]{T("anyKind")}.Concat(Kinds.Select(k=>T("k"+k))).ToArray(),v.Type,221,
                    i=>{v.Type=i;ApplyQuery();});
                Choice(Reconciliation.Filters.Select(k=>T(k)).ToArray(),v.Quality,172,
                    i=>{v.Quality=i;ApplyQuery();});
                var flows=new[]{Flow.Operating,Flow.Investing,Flow.Financing,Flow.Unclassified,Flow.None};
                Choice(new[]{T("anyFlow")}.Concat(flows.Select(f=>T("f"+f))).ToArray(),
                    v.CashFlow.HasValue?Array.IndexOf(flows,v.CashFlow.Value)+1:0,244,
                    i=>{v.CashFlow=i==0?(Flow?)null:flows[i-1];ApplyQuery();});
                End();
            }

            var folded=new JournalRows(Book.Journal,lo,hi,matches,!v.Exact);
            var rows=v.Individual?new JournalRows(Book.Journal,lo,hi,matches,false):folded;
            if(rows.Rows==0 && !filtered && v.Until==0 && v.From==Book.Day && v.To==Book.Day)
            {
                Text(T("openingTrade"),896,true);
                YesterdayRow("journal");
                RentReminder();
                return;
            }
            JournalTable(rows,folded);
            if(rows.Rows>0 && Sibling(-1)>0)
                Button(T("compareItems"),()=>{Push();v.Matched=v.To-v.From+1;Browse(-1);},221);
        }

        static void MemoGroup()
        {
            // A bookmark remembers the original endpoints even if the
            // player picks up more free items later on the same day.
            int first=v.Selected, last=v.Until-1;
            if(first<0 || last<first || last>=Book.Journal.Count) {Text(T("noEntry"));return;}
            var head=Book.Journal[first];
            Row(); Shade(true);
            Compact(T("day",head.Day),131,true);
            bool count=StockEvidence.Group(head);
            Compact(count?T("txnCountGroup"):Summary(head),299,true);
            Compact(VoucherId(first)+" – "+VoucherId(last),290);
            Compact(T(count?"countLabel":"freeShort"),136,true);
            End();
            Text(T(count?"countHint":"memoGroupHint"),890);
            var rows=new JournalRows(Book.Journal,first,last+1,group:false);
            JournalTable(rows);
        }

        static void OpenMemo(JournalRows.Range batch)
        {
            if(batch.Count==1) { Navigate("voucher",x=>x.Selected=batch.First); return; }
            Navigate("memoGroup",x=>{
                x.From=x.To=Book.Journal[batch.First].Day;x.Span=1;
                x.Selected=batch.First;x.Until=batch.Last+1;
            });
        }

        static void MemoRow(JournalRows.Range batch,ref RecordRow slot)
        {
            var head=Book.Journal[batch.First];
            bool count=StockEvidence.Group(head);
            string label=count?T("txnCountGroup"):Summary(head), ids=VoucherId(batch.First)+" – "+VoucherId(batch.Last);
            string tip=label+"  ·  "+ids+"\n"+T(count?"countHint":"memoGroupHint");
            var line=ListRow(ref slot,JournalWidth,()=>OpenMemo(batch),tip,false,true);
            line.Cell(T("memoSize",batch.Count),104,ink:Paper.Rust,bold:true);
            line.Cell(T("day",head.Day),77);
            line.Cell(label,SummaryWidth,name:"CSA.Summary",wrap:true);
            line.Cell(ids,DetailWidth);
            line.Cell("—",128,true);
            line.Cell(T(count?"countLabel":"freeShort"),118);
            line.Show();
        }

        const int JournalWidth=104+77+SummaryWidth+DetailWidth+128+118+5*6;
        const int TraceWidth=104+77+175+207+96+107+89+6*6;

        static void TableStrip()
        {
            Row();
            var band=ui.CurrentContainer.gameObject.AddComponent<UnityEngine.UI.Image>();
            band.raycastTarget=false;
            band.color=Paper.Sea;
        }

        static void ColumnLabel(string key,int width,bool amount=false)
        {
            Compact(T(key),width);
            ui.Last.SetPreferredSize(width,32);
            var cell=ui.Last.text;
            cell.name="CSA.Band";
            cell.alignment=amount?TextAlignmentOptions.MidlineRight:TextAlignmentOptions.MidlineLeft;
            cell.fontStyle=FontStyles.Bold;
            cell.margin=amount?new UnityEngine.Vector4(4,0,10,0):new UnityEngine.Vector4(4,0,3,0);
        }

        static void JournalTable(JournalRows rows,JournalRows folded=null)
        {
            int summary=v.Exact?175:SummaryWidth, detail=v.Exact?207:DetailWidth;
            int money=v.Exact?107:128, quality=v.Exact?89:118;
            int width=v.Exact?TraceWidth:JournalWidth;
            void Heading()
            {
                if(v.Exact)
                {
                    Compact(T("traceCostHelp"),896);
                    Hint(T("traceBlank"));
                }
                TableStrip();
                ColumnLabel("voucher",104);
                ColumnLabel("date",77);
                ColumnLabel("entrySummary",summary);
                ColumnLabel("lot",detail);
                if(v.Exact) ColumnLabel("traceUnit",96,true);
                ColumnLabel(v.Adjustment?"effectAmount":ComponentDetail?"profitImpact":v.Exact?"traceCash":"cashActivity",money,true);
                ColumnLabel("quality",quality);
                End();
            }

            void Show(int n,int row,RecordRow[] slots)
            {
                if(row<0) { ListRow(ref slots[n],width,null,"",false).Show(); return; }
                var batch=rows.Newest(row);
                if(batch.Count>1) { MemoRow(batch,ref slots[n]); return; }
                int i=batch.First;
                var e=Book.Journal[i];
                string id=VoucherId(i), label=v.Exact?LotStep(e,v.Filter):Summary(e);
                string details=ItemNames.Details(e.Item,Book,i,v.Exact?v.Filter:null,out string units);
                string shown=v.Exact?ItemNames.At(Book,v.Filter,i):details;
                string context=v.Exact && details!=shown+units?shown+units+"\n":"";
                string tooltip=(id+"  "+label+"\n"+context+details).Trim().Replace("<","(").Replace(">",")");
                void Open()=>Navigate("voucher",x=>x.Selected=i);
                decimal? cost=v.Exact?Book.TraceCost(i,v.Filter):null;
                if(v.Exact) tooltip+="\n"+T(cost.HasValue?"traceCostHelp":"traceBlank");
                var line=ListRow(ref slots[n],width,Open,tooltip,(n&1)!=0);
                line.Cell(id,104,ink:Paper.Sea,bold:true);
                line.Cell(T("day",e.Day),77);
                line.Cell(label,summary,name:"CSA.Summary",wrap:true);
                line.Cell(string.IsNullOrEmpty(shown)?"—":v.Exact?ItemNames.IndexLabel(shown,units,24):ItemNames.Brief(shown),
                    detail,wrap:true);
                if(v.Exact) line.Cell(cost.HasValue?N(cost.Value):"—",96,true);
                decimal amount=DetailAmount(e);
                line.Cell(ComponentDetail?Signed(amount):amount!=0 || e.Kind==Kind.Sell || e.Kind==Kind.Buy?N(amount):"—",money,true);
                string state=e.ReviewMissing?T(e.Estimated?"estBoth":"missingShort"):e.Estimated?T("estShort"):
                    e.FreeReceipt || e.ZeroExit?T("freeShort"):e.Kind==Kind.Seal?T("closedShort"):"";
                line.Cell(state,quality,ink:e.ReviewMissing?Paper.Rust:Paper.Ink);
                line.Show();
            }
            ListPage(rows.Rows,Heading,Show,folded);
        }

        static void Lots()
        {
            string query=v.Filter;
            Row();
            Text(T("lotToday"),586);
            Compact(T("lotSort"),72,true);
            Choice(new[]{T("lotSortId"),T("lotSortNet"),T("lotSortName"),T("lotSortQty")},
                (int)v.LotSort,224,i=>{v.LotSort=(LotOrder)i;v.Filter=query;});
            End();
            var accounts=StockAccounts.Concat(new[]{A.Equipment}).ToList();
            if(Book.Lots.TryGetValue(ProbablyAccountant.Book.CommissaryKey,out var points))
            {
                accounts.Add(A.Prepaid);
                string cost=points.Missing && points.Net==0?"—":N(points.Net);
                if(points.Missing || points.HasEstimatedCost) cost+=" · "+T(points.Missing?"missingShort":"estShort");
                Link(T("stampUnits",N(Book.CommissaryBalance),cost),()=>Find(ProbablyAccountant.Book.CommissaryKey),896);
                Hint(T("stampValue"));
            }
            // A bookmark can outlive a spent credit balance.
            if(v.Account>accounts.Count) v.Account=0;
            void Filter() { v.Filter=query;v.Offset=0;Refresh(); }
            Row();
            Search(query,284,s=>query=s,Filter,"lotQuery");
            var search=ui.Last.input;
            Choice(new[]{T("anyAccount")}.Concat(accounts
                .Select(a=>T("a"+a))).ToArray(),v.Account,225,i=>{v.Account=i;v.Filter=query;});
            Choice(new[]{T("anyQuality"),T("missingShort"),T("estShort"),T("freeShort")},v.Quality,164,
                i=>{v.Quality=i;v.Filter=query;});
            Button(T("query"),Filter,90);
            ClearButton(search,v.Filter!="" || v.Account!=0 || v.Quality!=0);
            End();
            var matches=Book.Lots.Where(x=>{
                var l=x.Value;
                if(v.Account>0 && l.Account!=accounts[v.Account-1]) return false;
                if(v.Quality==1 && !l.Missing || v.Quality==2 && !l.HasEstimatedCost ||
                    v.Quality==3 && (l.Missing || l.Cost!=0)) return false;
                return v.Filter=="" || Has(x.Key,v.Filter) || Has(l.Type,v.Filter) || Has(T("a"+l.Account),v.Filter) || Has(LotClass(l.Account),v.Filter)
                    || Has(ItemNames.At(Book,x.Key),v.Filter)
                    || x.Key.EndsWith("/wine_bottle",StringComparison.Ordinal) && Has(ItemNames.Lot(x.Key),v.Filter);
            });
            var lots=LotIndex.Sort(matches,v.LotSort,key=>ItemNames.At(Book,key));
            StockTable(lots);
        }

        static string LotClass(A account)
        {
            switch(account)
            {
                case A.Goods: return T("lotGoods");
                case A.Equipment: return T("lotEquipment");
                case A.Wip: return T("lotWip");
                default: return T("a"+account);
            }
        }

        static void StockTable(List<KeyValuePair<string,Lot>> lots)
        {
            const int nameWidth=306,qtyWidth=86,basisWidth=98,eachWidth=149,flagWidth=91,linkWidth=84;
            const int details=TWidth-nameWidth-6;
            bool reduced=false,incomplete=false,units=false;
            decimal cost=0,reserve=0,net=0;
            foreach(var item in lots)
            {
                var lot=item.Value;
                reduced|=lot.Reserve!=0;
                units|=lot.Qty!=1;
                incomplete|=lot.Missing;
                cost+=lot.Cost;
                reserve+=lot.Reserve;
                net+=lot.Net;
            }
            int valueWidth=reduced?107:160;
            void Heading()
            {
                Row(); Shade(true);
                Compact(T("matchesTotal",lots.Count),nameWidth+qtyWidth+6,true);
                if(reduced)
                {
                    Figure(N(cost),basisWidth,true);
                    Figure(N(reserve),basisWidth,true);
                }
                else Compact("",eachWidth);
                Figure(N(net),valueWidth,true);
                ui.Last.text.fontStyle=FontStyles.Bold;
                Compact(incomplete?T("knownOnly"):"",flagWidth+linkWidth+6,true);
                End();
                TableStrip();
                ColumnLabel("lotHistory",nameWidth);
                ColumnLabel("qty",qtyWidth,true);
                if(reduced)
                {
                    ColumnLabel("cost",basisWidth,true);
                    ColumnLabel("reserve",basisWidth,true);
                }
                else ColumnLabel(units?"lotAverage":"lotClass",eachWidth,units);
                ColumnLabel(reduced?"carrying":"lotNetCost",valueWidth,true);
                ColumnLabel("quality",flagWidth);
                ColumnLabel("lotCosts",linkWidth);
                End();
            }
            void Show(int n,int index,RecordRow[] slots)
            {
                int left=n*2,right=left+1;
                bool create=slots[left]==null;
                if(create) Row();
                if(index<0)
                {
                    ListRow(ref slots[left],nameWidth,null,"",false).Show();
                    ListRow(ref slots[right],details,null,"",false).Show();
                }
                else
                {
                    string key=lots[index].Key;
                    var lot=lots[index].Value;
                    bool stripe=(n&1)!=0;
                    string name=ItemNames.At(Book,key);
                    string title=(key==name?key:name+"\n"+key).Replace("<","(").Replace(">",")");
                    var label=ListRow(ref slots[left],nameWidth,()=>Find(key),title+"\n"+T("lotJournal"),stripe);
                    label.Cell(ItemNames.IndexLabel(name,"",31)+"  ›",nameWidth,ink:Paper.Sea,wrap:true,bold:true);
                    label.Show();

                    bool unknown=lot.Missing && lot.Cost==0;
                    string amount=unknown?"—":N(lot.Net),qty=LotIndex.Units(lot.Qty);
                    string flag=lot.Missing?T(lot.HasEstimatedCost?"estBoth":"missingShort"):
                        lot.HasEstimatedCost?T("estShort"):lot.Cost==0?T("freeShort"):"";
                    string tip=title+"\n"+T("qty")+"  "+qty+"    "+T("carrying")+"  "+amount+"\n"+T("openLotCard");
                    var row=ListRow(ref slots[right],details,()=>OpenLot(key),tip,stripe);
                    row.Cell(qty,qtyWidth,true);
                    if(reduced)
                    {
                        row.Cell(unknown?"—":N(lot.Cost),basisWidth,true);
                        row.Cell(unknown?"—":N(lot.Reserve),basisWidth,true);
                    }
                    else if(units) row.Cell(LotIndex.UnitValue(lot)??"—",eachWidth,true);
                    else row.Cell(LotClass(lot.Account),eachWidth,wrap:true);
                    row.Cell(amount,valueWidth,true,bold:true);
                    row.Cell(flag,flagWidth,ink:lot.Missing?Paper.Rust:Paper.Ink,wrap:true);
                    row.Cell(T("lotDetail")+"  ›",linkWidth,ink:Paper.Sea,bold:true);
                    row.Show();
                }
                if(create) End();
            }
            ListPage(lots.Count,Heading,Show,parts:2);
        }
    }
}
