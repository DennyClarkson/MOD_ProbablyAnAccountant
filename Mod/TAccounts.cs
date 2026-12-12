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

        static void TPosting(PairedLedger.Posting row,bool oneAccount,bool stripe)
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
            var record=OpenRow(TWidth,height,Open,info,stripe);
            void Side(A? label,string detail)
            {
                if(!label.HasValue) {record.Cell(null,TSide,gap:0);return;}
                record.Cell(T("a"+label.Value)+"\n"+detail,TCaption,gap:0);
                record.Cell(amount,TNumber,true,name:"CSA.TNumber",gap:0);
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
        }

        static void DailyT()
        {
            int chosen=v.From;
            if(!v.SingleAccount || v.Account<0 || v.Account>=Accounts.Length)
            {
                v.Account=0; v.SingleAccount=false;
            }
            A? account=v.SingleAccount?Accounts[v.Account]:(A?)null;
            int selected=v.SingleAccount?v.Account+1:0;
            void JournalFor(int quality=0)=>Navigate("journal",x=>{x.Account=selected;x.Quality=quality;});
            Row();
            Choice(new[]{T("tGeneral")}.Concat(Accounts.Select(a=>T("a"+a))).ToArray(),selected,306,i=>{
                v.SingleAccount=i!=0; v.Account=Math.Max(0,i-1);
            });
            Compact(T("date"),45);
            Action<string> date=s=>chosen=int.TryParse(s,out int d)?d:-1;
            ui.AddInput(T("date"),v.From.ToString(),date,onTyping:date);
            ui.Last.SetPreferredSize(80,34).SetFixedWidth(80);
            void Select(int step)
            {
                if(chosen<1 || chosen>Book.Day){notice=T("tDayError",Book.Day);Render();return;}
                v.Span=step; v.From=Period.Start(chosen,step);
                v.Matched=0; v.SealedOnly=false;
                v.To=Navigation.End(v.From,step,Book.Day,0); v.Offset=0; Refresh();
            }
            OnReturn(()=>Select(v.Span==Period.Week || v.Span==Period.Month?v.Span:1));
            foreach(int step in new[]{1,Period.Week,Period.Month})
                Button(T(step==1?"tPerDay":step==Period.Week?"tPerWeek":"tPerMonth"),()=>Select(step),95,v.Span==step);
            Button(T("journal"),()=>JournalFor(),154);
            End();
            if(v.To<Book.First) {Text(T("tOld"));return;}
            const int pageSize=5;
            var t=new PairedLedger(Book,v.From,v.To,account,v.Offset,pageSize);
            v.Offset=t.Page;
            if(!t.Observed) {Text(T("tNoRecords"),TWidth,true);return;}

            void Amounts(string label,decimal? amount,bool accent)
            {
                if(!amount.HasValue) {TLabel(" ",TSide,28);return;}
                TLabel(label,TCaption,28,accent:accent);
                string value=N(amount.Value);
                TLabel(value,TNumber,28,true,accent);
                ui.Last.text.name="CSA.Figure";
                if(value.Length>11) ui.WithTooltip(label+"  "+value);
            }
            void Bal(string key,PairedLedger.Balance pair)
            {
                TRow();
                Amounts(T(key),pair.Left,true);
                Spine(28);
                Amounts(T(key),pair.Right,true);
                End();
            }
            TRow();
            TLabel((account.HasValue?T("a"+account.Value):T("tGeneral"))+"   /   "+Range(v.From,v.To),556,32,accent:true);
            ui.Last.text.fontSizeMax=22; ui.Last.text.fontStyle=FontStyles.Bold;
            if(!account.HasValue) ui.WithTooltip(T("tBalanceHint"));
            TLabel(T("tHow"),350,32,true);
            End();
            ui.BeginColumn(TGap,TextAnchor.UpperLeft);
            THeader(account);
            Bal("begin",t.Opening);
            // On the last page leave the page turners under the pointer.
            // Don't fabricate clickable entries to fill a short sheet.
            for(int k=0;k<(t.Pages>1?pageSize:Math.Max(3,t.Rows.Count));k++)
            {
                if(k<t.Rows.Count) TPosting(t.Rows[k],v.SingleAccount,(k&1)!=0);
                else
                {
                    TRow();
                    if((k&1)!=0) Shade(false);
                    int height=t.Count==0?34:46;
                    TLabel(t.Count==0 && k==0?T(account.HasValue?"tNo":"tNoPosts"):" ",TSide,height);
                    Spine(height);
                    TLabel(" ",TSide,height);
                    End();
                }
            }
            Rule(TWidth,1);
            TRow();
            Shade(true);
            string posted=T(t.Pages>1?"tFullPosted":"tPosted");
            Amounts(posted,t.Dr,false);Spine(28);Amounts(posted,t.Cr,false);
            End();
            Bal("end",t.Closing);
            if(account.HasValue && v.From-v.Span>=Book.First && Book.IsClosed(v.To-v.Span) && v.To-v.Span!=v.From-1)
                Bal("tPrevious",new PairedLedger.Balance(Book.LastClose(v.To-v.Span).End,account));
            End();

            Row();
            PageControls(t.Pages);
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
                ui.WithTooltip(T("tNonCashTip"));
            }
            else if(t.Memos>0)
            {
                Button(T("tMemoCount",t.Memos),()=>JournalFor(Reconciliation.MemoOnly),TSide);
                ui.WithTooltip(T("tMemoHint"));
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
            if(!account.HasValue || account==A.Cash) ui.WithTooltip(net+"\n"+T(account.HasValue?"tDeltaHint":"tDifferenceTip"));
            else if(net.Length>11) ui.WithTooltip(net);
            End();
        }
    }
}
