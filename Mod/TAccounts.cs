using System;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static ProbablyAccountant.L;

namespace ProbablyAccountant
{
    internal static partial class Reader
    {
        static void Rule(float width,float height)
        {
            var go=new GameObject("CSA.Rule",typeof(RectTransform),typeof(Image),typeof(LayoutElement));
            go.transform.SetParent(ui.CurrentContainer,false);
            var rect=(RectTransform)go.transform;
            rect.sizeDelta=new Vector2(width,height);
            var line=go.GetComponent<Image>();
            line.color=new Color32(140,81,55,255); line.raycastTarget=false;
            var layout=go.GetComponent<LayoutElement>();
            layout.preferredWidth=width; layout.preferredHeight=height;
        }
        // Bridge the paper between rows without adding to the row height.
        const int TGap=4;
        static void Spine(int height)
        {
            Rule(2,height);
            var holder=ui.CurrentContainer.GetChild(ui.CurrentContainer.childCount-1);
            var line=holder.GetComponent<Image>();
            var child=new GameObject("CSA.Spine",typeof(RectTransform),typeof(Image));
            child.transform.SetParent(holder,false);
            var rect=(RectTransform)child.transform;
            rect.anchorMin=Vector2.zero; rect.anchorMax=Vector2.one;
            rect.offsetMin=new Vector2(0,-TGap); rect.offsetMax=new Vector2(0,TGap);
            var stroke=child.GetComponent<Image>();
            stroke.color=line.color; stroke.raycastTarget=false;
        }
        // No layout gaps inside the T: both halves have exactly the same
        // gutters. Button insets in Paper match the text margins below.
        const int TCaption=312, TNumber=140, TSide=TCaption+TNumber, TWidth=TSide*2+2;
        static void TRow()=>ui.BeginRow(0,TextAnchor.MiddleLeft);

        static void TLabel(string value,int width,int height,bool right=false,bool accent=false)
        {
            Compact(value,width,accent);
            ui.Last.SetPreferredSize(width,height);
            var label=ui.Last.text;
            label.alignment=right?TextAlignmentOptions.MidlineRight:TextAlignmentOptions.MidlineLeft;
            label.margin=right?new Vector4(4,0,10,0):new Vector4(10,0,4,0);
            label.overflowMode=TextOverflowModes.Ellipsis;
        }

        static void THeader(A? account)
        {
            TRow();
            var parent=ui.CurrentContainer;
            var band=parent.gameObject.AddComponent<Image>();
            band.raycastTarget=false; band.color=Paper.Rust;
            var left=new GameObject("CSA.Debit",typeof(RectTransform),typeof(Image),typeof(LayoutElement));
            left.transform.SetParent(parent,false);
            left.GetComponent<LayoutElement>().ignoreLayout=true;
            var rect=(RectTransform)left.transform;
            rect.anchorMin=Vector2.zero; rect.anchorMax=new Vector2(.5f,1);
            rect.offsetMin=Vector2.zero; rect.offsetMax=Vector2.zero;
            var ink=left.GetComponent<Image>();
            ink.color=Paper.Sea; ink.raycastTarget=false;
            void Side(string title)
            {
                if(account.HasValue) title+="   ·   "+T("tCounter");
                TLabel(title,TCaption,34);
                ui.Last.text.name="CSA.Band";
                ui.Last.text.fontStyle=FontStyles.Bold;
                TLabel(T("amount"),TNumber,34,true);
                ui.Last.text.name="CSA.Band";
            }
            Side(T(account==A.Cash?"tDrCash":"debit"));
            Rule(2,34);
            Side(T(account==A.Cash?"tCrCash":"credit"));
            End();
        }

        static void Amounts(string label,decimal? amount,bool accent)
        {
            if(!amount.HasValue) {TLabel(" ",TSide,28);return;}
            TLabel(label,TCaption,28,accent:accent);
            string value=N(amount.Value);
            TLabel(value,TNumber,28,true,accent);
            ui.Last.text.name="CSA.Figure";
            if(value.Length>11) Hint(label+"  "+value);
        }
        static void Bal(string key,PairedLedger.Balance pair)
        {
            TRow();
            Amounts(T(key),pair.Left,true);
            Spine(28);
            Amounts(T(key),pair.Right,true);
            End();
        }

        static void PostingTotals(decimal debit,decimal credit,bool paged)
        {
            TRow();
            Shade(true);
            string posted=T(paged?"tFullPosted":"tPosted");
            Amounts(posted,debit,false);Spine(28);Amounts(posted,credit,false);
            End();
        }

        static RecordRow TPosting(PairedLedger.Posting row,bool oneAccount,bool stripe,RecordRow record=null)
        {
            const int height=46;
            var e=Book.Journal[row.Index];
            string details=ItemNames.Details(e.Item,Book,row.Index);
            string name=string.IsNullOrEmpty(row.Line.Item)?details:ItemNames.At(Book,row.Line.Item,row.Index);
            string summary=Summary(e), day=T("day",e.Day);
            string id=VoucherId(row.Index)+(v.From==v.To?"":"  "+day);
            bool pending=Reconciliation.Pending(e);
            string flag=pending?T(e.Estimated?"estBoth":"missingShort"):e.Estimated?T("estShort"):"";
            string debit=T("a"+row.Line.Debit),credit=T("a"+row.Line.Credit),amount=N(row.Line.Amount);
            string info=(VoucherId(row.Index)+"  "+day+"  "+summary+"  "+flag+"\n"+
                T("debit")+"  "+debit+"    "+T("credit")+"  "+credit+"    "+amount+"\n"+
                (name!=details?name+"\n":"")+details).Trim().Replace("<","(").Replace(">",")");
            void Open()=>Navigate("voucher",x=>x.Selected=row.Index);
            if(record==null) record=OpenRow(TWidth,height,Open,info,stripe);
            else record.Replace(Open,info,stripe);
            void Side(A? label,string detail)
            {
                if(!label.HasValue) {record.Cell(null,TSide,gap:0);return;}
                record.AccountCell(T("a"+label.Value),detail,TCaption);
                record.Cell(amount,TNumber,true,name:"CSA.TNumber",gap:0,bold:true);
            }
            // Reserve the second line for provenance. Both halves open the
            // same source even when the voucher has equal-price items.
            string reference=oneAccount && flag!=""?id+"  "+flag:id;
            string Detail(string prefix,string text)
            {
                if(prefix=="") return ItemNames.Brief(text,32);
                int room=34-prefix.Sum(c=>c>255?2:1);
                return room<6?prefix:prefix+"  "+ItemNames.Brief(text,room);
            }
            string item=string.IsNullOrEmpty(name)?summary:name;
            string single=oneAccount?Detail(reference,item):null;
            Side(row.Left,single??Detail(id,summary));
            record.Divide();
            Side(row.Right,single??Detail(flag,item));
            record.Show();
            return record;
        }

        const int SheetRows=5;
        static void FillSheet(PairedLedger data,RecordRow[] slots)
        {
            bool stripe=false;
            int lines=slots?.Length??(data.Count==0?1:Math.Max(3,data.Rows.Count));
            for(int k=0;k<lines;k++)
            {
                if(k<data.Rows.Count)
                {
                    if(k>0 && data.Rows[k].Index!=data.Rows[k-1].Index) stripe=!stripe;
                    var row=TPosting(data.Rows[k],v.SingleAccount,stripe,slots?[k]);
                    if(slots!=null) slots[k]=row;
                }
                else if(slots!=null)
                {
                    // Keep short pages the same height without imaginary
                    // postings. There is nothing to select in this space.
                    if(slots[k]==null) slots[k]=OpenRow(TWidth,46,null,"",false);
                    else slots[k].Replace(null,"",false);
                    slots[k].Cell(null,TSide,gap:0);
                    slots[k].Divide();
                    slots[k].Show();
                }
                else
                {
                    TRow();
                    int height=data.Count==0?34:46;
                    TLabel(data.Count==0 && k==0?T(v.SingleAccount?"tNo":data.Memos>0?"tNoAmount":"tNoPosts"):" ",TSide,height);
                    Spine(height);
                    TLabel(" ",TSide,height);
                    End();
                }
            }
        }

        // Quantity-only records remain available before the first monetary
        // posting. Never put an illustrative transaction into the ledger.
        static void QuietDay(PairedLedger t,Action<int> journal,bool today)
        {
            if(t.Memos>0)
            {
                var rows=JournalRows.Memos(Book,v.From,v.To);
                TableStrip();
                TLabel(T("quietRecorded",t.Memos),TWidth,36);
                ui.Last.text.name="CSA.Band";
                End();
                // The red book reads in time order. Keep the latest three runs.
                for(int n=Math.Min(3,rows.Rows)-1;n>=0;n--)
                {
                    var group=rows.Newest(n);
                    var entry=Book.Journal[group.First];
                    bool grouped=group.Count>1;
                    bool count=grouped && StockEvidence.Group(entry);
                    string label=count?T("txnCountGroup"):Summary(entry), ids=VoucherId(group.First);
                    if(grouped) ids+=" – "+VoucherId(group.Last);
                    string detail=count?T("memoSize",group.Count):grouped?T("quietRun",group.Count):ItemNames.Details(entry.Item,Book,group.First);
                    string status=count?T("countLabel"):Reconciliation.Pending(entry)?T("missingShort"):entry.Estimated?T("estShort"):
                        grouped || entry.FreeReceipt || entry.ZeroExit?T("freeShort"):"";
                    var line=OpenRow(TWidth,44,()=>OpenMemo(group),label+"   "+ids+"\n"+detail,(n&1)==0);
                    line.Cell(label,242,gap:0,bold:true,wrap:true);
                    line.Cell(ItemNames.Brief(detail,28),268,gap:0,wrap:true);
                    line.Cell(ids,215,gap:0);
                    line.Cell(status,106,gap:0,ink:Reconciliation.Pending(entry)?Paper.Rust:Paper.Ink);
                    line.Cell("›",75,true,Paper.Sea,gap:0,bold:true);
                    line.Show();
                }
                Row();
                Button(T("quietAll",t.Memos),()=>journal(Reconciliation.MemoOnly),286,height:38);
                Button(T("quietShow"),RevealBalances,272,height:38);
                if(t.Pending>0)
                    Button(T("missingShort")+"  "+t.Pending,()=>journal(Reconciliation.Unresolved),148);
                if(t.Estimates>0)
                    Button(T("estShort")+"  "+t.Estimates,()=>journal(Reconciliation.Estimated),148);
                End();
            }
            else
            {
                Row(); Shade(true);
                TLabel(T("quietStart"),628,50,accent:true);
                ui.Last.text.fontSizeMax=20;
                Button(T("quietShow"),RevealBalances,272,height:40);
                End();
                if(Book.LastClose(Book.Day-1)==null) Text(T("tExample"),TWidth);
            }
            Rule(TWidth,1);
            RentReminder();
            if(today) YesterdayRow("tDaily",true);
            void RevealBalances() { v.ShowBalances=true; Refresh(); }
        }

        static void DailyT()
        {
            if(!v.SingleAccount || v.Account<0 || v.Account>=Accounts.Length)
            {
                v.Account=0; v.SingleAccount=false;
            }
            A? account=v.SingleAccount?Accounts[v.Account]:(A?)null;
            int selected=v.SingleAccount?v.Account+1:0;
            void JournalFor(int quality=0)=>Navigate("journal",x=>{x.Account=selected;x.Quality=quality;});
            if(v.To<Book.First) {Text(T("tOld"));return;}
            var t=new PairedLedger(Book,v.From,v.To,account,v.Offset,SheetRows);
            v.Offset=t.Page;
            bool today=v.Span==1 && v.To==Book.Day;
            bool quiet=t.Count==0 && v.From==v.To && !v.SingleAccount && (today || t.Memos>0);
            MoneyStrip(new ShopSummary(Book,v.From,v.To,r));
            if(quiet && !v.ShowBalances && t.Observed) { QuietDay(t,JournalFor,today); return; }
            Row();
            Choice(new[]{T("tGeneral")}.Concat(Accounts.Select(a=>T("a"+a))).ToArray(),selected,294,i=>{
                v.SingleAccount=i!=0; v.Account=Math.Max(0,i-1);
            });
            Hint(T(account.HasValue?"tChoose":"tBalanceHint"));
            if(account.HasValue) Button(T("tGeneral"),()=>{v.SingleAccount=false;v.Offset=0;Refresh();},154);
            else Button(T("cashOnly"),CashT,154);
            if(quiet) Button(T(v.ShowBalances?"quietHide":"quietShow"),()=>{
                v.ShowBalances=!v.ShowBalances; Refresh();
            },272,v.ShowBalances);
            else if(v.From==v.To && Book.IsClosed(v.To))
            {
                int seal=Book.LastClose(v.To).Next-1;
                Button(T("daySlip")+"  "+VoucherId(seal),()=>Navigate("voucher",x=>x.Selected=seal),272);
                Hint(T("tHow"));
            }
            else Compact(T("tHow"),272);
            Button(T("navJournal"),()=>JournalFor(),168);
            End();
            if(!t.Observed) {Text(T("tNoRecords"),TWidth,true);return;}

            ui.BeginColumn(TGap,TextAnchor.UpperLeft);
            THeader(account);
            Bal(account.HasValue?"begin":"allOpening",t.Opening);
            var slots=t.Pages>1?new RecordRow[SheetRows]:null;
            FillSheet(t,slots);
            Rule(TWidth,1);
            PostingTotals(t.Dr,t.Cr,t.Pages>1);
            Bal(account.HasValue?"end":"allClosing",t.Closing);
            if(account.HasValue && v.From-v.Span>=Book.First && Book.IsClosed(v.To-v.Span) && v.To-v.Span!=v.From-1)
                Bal("tPrevious",new PairedLedger.Balance(Book.LastClose(v.To-v.Span).End,account));
            End();

            Row();
            if(t.Count==0 && v.Span==1 && Sibling(-1)>0 &&
                (v.To!=Book.Day || Period.Start(Book.Day,Period.Week)!=Book.Day))
            {
                if(v.To==Book.Day) Button(T("weekActivity"),()=>ChangePeriod(Book.Day,Period.Week),215);
                else Button(T("prev"),()=>Browse(-1),215);
            }
            else if(t.Pages>1)
            {
                int entries=Book.Journal.Count,day=Book.Day;
                bool TurnSheet()
                {
                    // The native window may stay open while the world changes.
                    // Invalidate the totals as well if a new event arrived.
                    if(Book.Day!=day || Book.Journal.Count!=entries || slots.Any(slot=>!slot.Alive)) return false;
                    var next=new PairedLedger(Book,v.From,v.To,account,v.Offset,SheetRows);
                    if(next.Page!=v.Offset || next.Pages!=t.Pages) return false;
                    FillSheet(next,slots);
                    return true;
                }
                PageControls(t.Pages,TurnSheet);
            }
            else Compact(T("postingCount",t.Count),190,true);
            if(t.Pending>0)
                Button(T("missingShort")+"  "+t.Pending,()=>JournalFor(Reconciliation.Unresolved),148);
            if(t.Estimates>0)
                Button(T("estShort")+"  "+t.Estimates,()=>JournalFor(Reconciliation.Estimated),148);
            End();
            Rule(TWidth,1);
            TRow();
            if(account==A.Cash && t.NonCash>0)
            {
                Button(T("tNonCash",t.NonCash),()=>Navigate("journal",x=>x.CashFlow=Flow.None),TSide);
                Hint(T("tNonCashTip"));
            }
            else if(t.Memos==1)
            {
                int index=t.LatestMemo;
                var e=Book.Journal[index];
                string summary=Summary(e),detail=ItemNames.Details(e.Item,Book,index);
                string description=summary+(string.IsNullOrEmpty(detail)?"":"   "+detail);
                string label=ItemNames.Brief(description,30)+"  ›";
                Button(label,()=>Navigate("voucher",x=>x.Selected=index),TSide);
                Hint(VoucherId(index)+"   "+description+"\n"+(e.ZeroExit?T("zeroExitNote"):T("tMemoHint")));
            }
            else if(t.Memos>0)
            {
                Button(T("tMemoCount",t.Memos),()=>JournalFor(Reconciliation.MemoOnly),TSide);
                Hint(T("tMemoHint"));
            }
            else if(account==A.Rent || account==A.RentDue || account==A.Debt || account==A.Shop || account==A.Interest)
                Button(T("shopWeek"),()=>OpenShop(v.To),TSide);
            else TLabel(" ",TSide,34);
            decimal diff=t.Dr-t.Cr;
            TLabel(T(!account.HasValue?"tDifference":account==A.Cash?"tNetCash":
                diff>0?"tNetDr":diff<0?"tNetCr":"tNeutral"),TCaption+2,34,true);
            string net=(account==A.Cash && diff>0?"+":"")+N(account==A.Cash?diff:Math.Abs(diff));
            TLabel(net,TNumber,34,true,true);
            ui.Last.text.name="CSA.Figure";
            if(!account.HasValue || account==A.Cash) Hint(net+"\n"+T(account.HasValue?"tDeltaHint":"tDifferenceTip"));
            else if(net.Length>11) Hint(net);
            End();
            RentReminder();
            if(quiet && today) YesterdayRow("tDaily");
        }
    }
}
