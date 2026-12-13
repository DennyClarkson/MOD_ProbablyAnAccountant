using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static ProbablyAccountant.L;

namespace ProbablyAccountant
{
    internal static partial class Reader
    {
        // One hit target per posting or journal entry. Report rows can
        // reserve a separate hit area for an earlier period on the same
        // piece of paper. Both share one layout element.
        sealed class RecordRow
        {
            readonly RectTransform rect;
            readonly Button button;
            readonly LayoutElement layout;
            readonly PageHint tip;
            readonly List<TextMeshProUGUI> cells=new List<TextMeshProUGUI>(7);
            RectTransform spine,metricLine;
            Image symbol;
            sealed class Hit
            {
                internal Button Button;
                internal Action Open;
            }
            List<Hit> hits;
            Action click;
            int fields,targets;
            float left;
            internal bool Alive=>rect;

            static RectTransform Create(Transform parent,string name)
            {
                var go=new GameObject(name,typeof(RectTransform));
                go.layer=parent.gameObject.layer;
                var node=(RectTransform)go.transform;
                node.SetParent(parent,false);
                return node;
            }
            internal RecordRow(RectTransform parent)
            {
                rect=Create(parent,"CSA.Record");
                var go=rect.gameObject;
                go.SetActive(false);
                layout=go.AddComponent<LayoutElement>();
                var bg=go.AddComponent<Image>();
                button=go.AddComponent<Button>();
                button.targetGraphic=bg;
                button.onClick.AddListener(Select);
                tip=go.AddComponent<PageHint>();
            }

            void Select()=>Invoke(click);
            void Invoke(Action action)
            {
                if(!rect || !rect.gameObject.activeInHierarchy || indexOwner==null || !ReferenceEquals(indexOwner,Book)) return;
                try { action?.Invoke(); }
                catch(Exception ex) { Main.Warn(ex.ToString()); }
            }
            internal void Park()
            {
                click=null;
                if(hits!=null) foreach(var hit in hits) hit.Open=null;
                if(!rect) return;
                tip.tooltipText="";
                rect.gameObject.SetActive(false);
                rect.SetParent(indexLeaf,false);
            }

            internal void Bind(RectTransform parent,float width,int height,Action open,string hint,bool stripe,bool grouped)
            {
                rect.SetParent(parent,false);
                rect.sizeDelta=new Vector2(width,height);
                layout.minWidth=layout.preferredWidth=width;
                layout.minHeight=layout.preferredHeight=height;
                Replace(open,hint,stripe,grouped);
            }

            // Keep the RectTransform and layout in place on page changes.
            // An empty slot retains the spine but neither focus nor a hit box.
            internal void Replace(Action open,string hint,bool stripe,bool grouped=false)
            {
                tip.Dismiss();
                click=open;
                targets=0;
                tip.tooltipText=hint;
                fields=0;
                left=0;
                button.interactable=button.targetGraphic.raycastTarget=open!=null;
                var tint=button.colors;
                tint.disabledColor=Color.clear;
                tint.colorMultiplier=1;
                tint.fadeDuration=0;
                tint.selectedColor=tint.normalColor=grouped?new Color32(55,103,83,43):
                    new Color32(130,84,38,(byte)(stripe?36:14));
                tint.highlightedColor=new Color32(255,233,168,255);
                tint.pressedColor=Paper.Mark;
                button.colors=tint;
                if(spine) spine.gameObject.SetActive(false);
                if(metricLine) metricLine.gameObject.SetActive(false);
                if(symbol) symbol.gameObject.SetActive(false);
                // TMP initialises its default font sizes in Awake. Let that
                // run on a new cell before applying this row's type scale.
                rect.gameObject.SetActive(true);
            }

            internal void Cell(string value,int width,bool right=false,Color32? ink=null,
                string name="CSA.Cell",int gap=6,bool wrap=false,bool bold=false,int size=18)
            {
                if(!string.IsNullOrEmpty(value))
                {
                    if(fields>=cells.Count)
                    {
                        var child=Create(rect,name);
                        child.anchorMin=child.anchorMax=child.pivot=new Vector2(0,.5f);
                        var label=child.gameObject.AddComponent<TextMeshProUGUI>();
                        var sample=CustomUIManager.Instance.labelPrefab?.GetComponentInChildren<TextMeshProUGUI>(true);
                        if(sample) label.font=sample.font;
                        label.richText=false;
                        label.raycastTarget=false;
                        label.overflowMode=TextOverflowModes.Ellipsis;
                        cells.Add(label);
                    }
                    var text=cells[fields++];
                    text.gameObject.SetActive(true);
                    text.name=name;
                    var box=text.rectTransform;
                    box.anchoredPosition=new Vector2(left,0);
                    box.sizeDelta=new Vector2(width,layout.preferredHeight-2);
                    text.margin=right?new Vector4(4,0,10,0):
                        gap==0?new Vector4(10,0,4,0):new Vector4(4,0,3,0);
                    text.alignment=right?TextAlignmentOptions.MidlineRight:TextAlignmentOptions.MidlineLeft;
                    text.fontSize=18;
                    text.fontSizeMin=13;
                    text.fontSizeMax=size;
                    text.enableAutoSizing=true;
                    text.fontStyle=bold?FontStyles.Bold:FontStyles.Normal;
                    text.enableWordWrapping=wrap;
                    text.color=ink??(right?(value.StartsWith("-",StringComparison.Ordinal)?Paper.Rust:Paper.Sea):Paper.Ink);
                    text.text=value;
                    Paper.Typeface(text,right);
                }
                left+=width+gap;
            }

            // Non-interactive labels share one layout row. Some columns have
            // a separate destination. Keep their buttons behind the text,
            // reuse them on page turns and drop any unused bindings in Show.
            internal void Target(int width,Action open,bool prior=false)
            {
                if(open==null) return;
                if(hits==null) hits=new List<Hit>(1);
                if(targets==hits.Count)
                {
                    var child=Create(rect,"CSA.Link");
                    child.anchorMin=child.anchorMax=child.pivot=new Vector2(0,.5f);
                    child.SetAsFirstSibling();
                    var image=child.gameObject.AddComponent<Image>();
                    var hit=new Hit{Button=child.gameObject.AddComponent<Button>()};
                    hit.Button.targetGraphic=image;
                    hit.Button.onClick.AddListener(()=>Invoke(hit.Open));
                    hits.Add(hit);
                }
                var link=hits[targets++];
                link.Open=open;
                var control=link.Button;
                control.name=prior?"CSA.Prior":"CSA.Link";
                var area=(RectTransform)control.transform;
                area.anchoredPosition=new Vector2(left,0);
                area.sizeDelta=new Vector2(width,layout.preferredHeight);
                var tint=control.colors;
                tint.colorMultiplier=1;
                tint.fadeDuration=0;
                tint.normalColor=tint.selectedColor=prior?(Color)new Color32(126,86,53,23):Color.clear;
                tint.highlightedColor=new Color32(246,199,117,255);
                tint.pressedColor=Paper.Mark;
                control.colors=tint;
                control.gameObject.SetActive(true);
            }

            internal void PriorCell(string amount,int width,Action open,bool total)
            {
                Target(width,open,true);
                Cell(amount,width,right:true,gap:0,bold:total);
            }

            // Keep the title and supporting reference on separate baselines.
            // A long item name never shrinks the account above.
            internal void AccountCell(string account,string detail,int width) => Pair(account,detail,width);

            internal void Pair(string title,string detail,int width,Color32? ink=null,bool right=false,Color32? noteInk=null)
            {
                float x=left;
                Cell(title,width,right,ink,gap:0,bold:true);
                if(!string.IsNullOrEmpty(title))
                {
                    var name=cells[fields-1].rectTransform;
                    name.sizeDelta=new Vector2(width,23);
                    name.anchoredPosition=new Vector2(x,10);
                }
                if(string.IsNullOrEmpty(detail)) return;
                left=x;
                Cell(detail,width,right,noteInk??Paper.Secondary,gap:0);
                var note=cells[fields-1];
                note.fontSizeMax=16;
                note.rectTransform.sizeDelta=new Vector2(width,21);
                note.rectTransform.anchoredPosition=new Vector2(x,-11);
            }

            internal void Divide()
            {
                if(!spine)
                {
                    spine=Create(rect,"CSA.Divider");
                    spine.anchorMin=Vector2.zero;
                    spine.anchorMax=Vector2.up;
                    spine.pivot=new Vector2(0,.5f);
                    var stroke=spine.gameObject.AddComponent<Image>();
                    stroke.color=new Color32(140,81,55,255);
                    stroke.raycastTarget=false;
                }
                spine.offsetMin=new Vector2(left,-TGap);
                spine.offsetMax=new Vector2(left+2,TGap);
                spine.gameObject.SetActive(true);
                left+=2;
            }

            // Two lines at different type sizes on a single piece of paper.
            // A fresh Cell call always resets geometry, font size and colour
            // before the same label can be rebound as a posting.
            internal void Metric(string caption,string amount,Color32 ink,bool solid,int cue=-1)
            {
                int width=(int)layout.preferredWidth;
                var tint=button.colors;
                tint.selectedColor=tint.normalColor=solid?ink:new Color32(125,80,38,26);
                tint.highlightedColor=solid?Paper.Ink:Paper.Cream;
                tint.pressedColor=solid?new Color32(86,57,48,255):Paper.Mark;
                button.colors=tint;
                if(!metricLine)
                {
                    metricLine=Create(rect,"CSA.MetricRule");
                    metricLine.anchorMin=new Vector2(0,1);
                    metricLine.anchorMax=Vector2.one;
                    metricLine.offsetMin=new Vector2(0,-3);
                    metricLine.offsetMax=Vector2.zero;
                    var edge=metricLine.gameObject.AddComponent<Image>();
                    edge.color=Paper.Bronze;
                    edge.raycastTarget=false;
                }
                metricLine.gameObject.SetActive(true);
                Cell(caption+"   ›",width,ink:solid?Paper.Cream:Paper.Ink,gap:0,bold:true);
                var label=cells[0];
                label.rectTransform.sizeDelta=new Vector2(width,28);
                label.rectTransform.anchoredPosition=new Vector2(0,cue>=0?19:15);
                if(cue>=0)
                {
                    if(!symbol)
                    {
                        var glyph=Create(rect,"CSA.MoneyIcon");
                        glyph.anchorMin=glyph.anchorMax=glyph.pivot=new Vector2(0,.5f);
                        glyph.anchoredPosition=new Vector2(8,19);
                        glyph.sizeDelta=new Vector2(30,27);
                        symbol=glyph.gameObject.AddComponent<Image>();
                        symbol.raycastTarget=false;
                    }
                    symbol.sprite=Paper.CashSymbol(cue);
                    symbol.gameObject.SetActive(true);
                    label.margin=new Vector4(44,0,4,0);
                    label.fontSizeMax=20;
                }
                left=0;
                Cell(amount,width,true,solid?Paper.Cream:ink,gap:0,bold:true);
                var figure=cells[1];
                figure.rectTransform.sizeDelta=new Vector2(width,cue>=0?39:35);
                figure.rectTransform.anchoredPosition=new Vector2(0,cue>=0?-15:-14);
                figure.fontSizeMax=cue>=0?30:26;
                Show();
            }

            internal void Show()
            {
                for(int i=fields;i<cells.Count;i++) cells[i].gameObject.SetActive(false);
                if(hits==null) return;
                for(int i=targets;i<hits.Count;i++)
                {
                    var hit=hits[i];
                    hit.Open=null;
                    hit.Button.gameObject.SetActive(false);
                }
            }
        }

        // Only rows from this open window are eligible. Park them beneath the
        // index, inactive and unbound. ForgetIndex drops the pool on close,
        // book change or language change. No game item or report is retained.
        internal static int MaxRecords=>Math.Max(Rows*2,Math.Max(AllAccounts.Length,StatementLayout.Sheets[1].Length));
        static readonly List<RecordRow> records=new List<RecordRow>(Rows*2);
        static int usedRows;

        // A list keeps its original result set only for the lifetime of its
        // controls. Refresh the query, headers and totals on a ledger change.
        static void ListPage(int total,Action header,Action<int,int,RecordRow[]> draw,
            JournalRows memos=null,int parts=1)
        {
            var book=Book;
            var slots=new RecordRow[Math.Min(Rows,total)*parts];
            int entries=book.Journal.Count,day=book.Day,stock=book.Lots.Count;
            var last=book.LastClose(day-1);
            string language=Language+T("indexDaily");
            void Fill()
            {
                int start=v.Offset*Rows;
                for(int i=0;i<slots.Length/parts;i++)
                    draw(i,start+i<total?start+i:-1,slots);
            }
            bool Turn()
            {
                if(!ReferenceEquals(book,Book) || book.Day!=day || book.Journal.Count!=entries ||
                    book.Lots.Count!=stock || !ReferenceEquals(last,book.LastClose(day-1)) ||
                    language!=Language+T("indexDaily")) return false;
                foreach(var slot in slots) if(slot==null || !slot.Alive) return false;
                Fill();
                return true;
            }
            PageBar(total,Rows,memos,Turn,hasSummary:parts==2);
            if(total==0) return;
            header();
            Fill();
        }

        static RecordRow ListRow(ref RecordRow slot,int width,Action open,string hint,bool stripe,bool grouped=false)
        {
            if(slot==null) slot=OpenRow(width,36,open,hint,stripe,grouped);
            else slot.Replace(open,hint,stripe,grouped);
            return slot;
        }

        static RecordRow OpenRow(float width,int height,Action open,string hint,bool stripe,bool grouped=false,
            RectTransform holder=null)
        {
            var parent=holder?holder:ui.CurrentContainer;
            if(usedRows==records.Count) records.Add(new RecordRow(parent));
            else if(!records[usedRows].Alive) records[usedRows]=new RecordRow(parent);
            var row=records[usedRows++];
            row.Bind(parent,width,height,open,hint,stripe,grouped);
            return row;
        }
    }
}
