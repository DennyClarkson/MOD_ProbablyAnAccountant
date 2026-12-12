using System;
using UnityEngine;

namespace ProbablyAccountant
{
    internal static partial class Reader
    {
        // A lower row can start below the fold after a previous explanation
        // collapses. Reveal just the explanation, keeping nearby rows in view.
        static void RevealDetails(RectTransform fold)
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

        // Exactly one disclosure is open in a list. Build the extra controls
        // only when requested. Switching rows keeps the page and its controls.
        sealed class RowDetails
        {
            Action close;

            internal void Add(int index,int height,string hint,Action<RecordRow,bool> print,
                Action<CustomUIBuilder> explain)
            {
                bool active=index==v.Expanded,built=active,stripe=(index&1)!=0;
                RectTransform fold=null;
                RecordRow line=null;
                void Set(bool open)
                {
                    fold.gameObject.SetActive(open);
                    line.Replace(Toggle,hint,stripe,open);
                    print(line,open);
                    line.Show();
                }
                void Collapse()=>Set(false);
                void Toggle()
                {
                    if(!fold || !line.Alive) return;
                    bool show=!fold.gameObject.activeSelf;
                    if(show && !built)
                    {
                        explain(new CustomUIBuilder(CustomUIManager.Instance,ui.Handle,fold));
                        Paper.Letter(fold,false);
                        built=true;
                    }
                    close?.Invoke();
                    close=show?(Action)Collapse:null;
                    v.Expanded=show?index:-1;
                    if(show) { Set(true); RevealDetails(fold); }
                }
                line=OpenRow(TWidth,height,Toggle,hint,stripe,active);
                print(line,active);
                line.Show();
                ui.BeginColumn(5,TextAnchor.UpperLeft);
                fold=ui.CurrentContainer;
                if(active) { explain(ui); close=Collapse; }
                End();
                fold.gameObject.SetActive(active);
            }
        }
    }
}
