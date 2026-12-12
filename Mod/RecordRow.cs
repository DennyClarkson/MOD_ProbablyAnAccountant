using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ProbablyAccountant
{
    internal static partial class Reader
    {
        // Every field in a posting or journal row has the same destination.
        // One raycast target and one callback let the player select the entire
        // entry. Cell coordinates are relative to a single layout element.
        sealed class RecordRow
        {
            readonly RectTransform rect;
            readonly Button button;
            readonly LayoutElement layout;
            readonly CustomUITooltipTrigger tip;
            readonly List<TextMeshProUGUI> cells=new List<TextMeshProUGUI>(7);
            RectTransform spine;
            Action click;
            int fields;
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
                tip=go.AddComponent<CustomUITooltipTrigger>();
            }

            void Select()
            {
                if(!rect || !rect.gameObject.activeInHierarchy || indexOwner==null || !ReferenceEquals(indexOwner,Book)) return;
                try { click?.Invoke(); }
                catch(Exception ex) { Main.Warn(ex.ToString()); }
            }
            internal void Park()
            {
                click=null;
                if(!rect) return;
                tip.tooltipText="";
                rect.gameObject.SetActive(false);
                rect.SetParent(indexLeaf,false);
            }

            internal void Bind(float width,int height,Action open,string hint,bool stripe,bool grouped)
            {
                click=open;
                tip.tooltipText=hint;
                fields=0;
                left=0;
                rect.SetParent(ui.CurrentContainer,false);
                rect.sizeDelta=new Vector2(width,height);
                layout.minWidth=layout.preferredWidth=width;
                layout.minHeight=layout.preferredHeight=height;
                var tint=button.colors;
                tint.colorMultiplier=1;
                tint.fadeDuration=0;
                tint.selectedColor=tint.normalColor=grouped?new Color32(55,103,83,43):
                    new Color32(130,84,38,(byte)(stripe?36:14));
                tint.highlightedColor=new Color32(255,233,168,255);
                tint.pressedColor=Paper.Mark;
                button.colors=tint;
                if(spine) spine.gameObject.SetActive(false);
                // TMP initialises its default font sizes in Awake. Let that
                // run on a new cell before applying this row's type scale.
                rect.gameObject.SetActive(true);
            }

            internal void Cell(string value,int width,bool right=false,Color32? ink=null,
                string name="CSA.Cell",int gap=6,bool wrap=false,bool bold=false)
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
                    text.fontSizeMax=18;
                    text.enableAutoSizing=true;
                    text.fontStyle=bold?FontStyles.Bold:FontStyles.Normal;
                    text.enableWordWrapping=wrap;
                    text.color=ink??(right?(value.StartsWith("-",StringComparison.Ordinal)?Paper.Rust:Paper.Sea):Paper.Ink);
                    text.text=value;
                    Paper.Typeface(text,right);
                }
                left+=width+gap;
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

            internal void Show()
            {
                for(int i=fields;i<cells.Count;i++) cells[i].gameObject.SetActive(false);
            }
        }

        // Only rows from this open window are eligible. Park them beneath the
        // index, inactive and unbound. ForgetIndex drops the pool on close,
        // book change or language change. No game item or report is retained.
        static readonly List<RecordRow> records=new List<RecordRow>(Rows);
        static int usedRows;

        static RecordRow OpenRow(float width,int height,Action open,string hint,bool stripe,bool grouped=false)
        {
            if(usedRows==records.Count) records.Add(new RecordRow(ui.CurrentContainer));
            else if(!records[usedRows].Alive) records[usedRows]=new RecordRow(ui.CurrentContainer);
            var row=records[usedRows++];
            row.Bind(width,height,open,hint,stripe,grouped);
            return row;
        }
    }
}
