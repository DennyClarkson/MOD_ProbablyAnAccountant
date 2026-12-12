using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static ProbablyAccountant.L;

namespace ProbablyAccountant
{
    internal static partial class Reader
    {
        // Compiled only for -ReaderQA. Never assigns Main.Current or asks
        // the game to simulate transactions, save, or change player settings.
        static Book fixture;
        static bool ran;
        static void RunInspection()
        {
            if(ran) return;
            ran=true;
            var source=Main.Current;
            var view=v;
            var language=Language;
            int count=0, labels=0, warnings=0;
            var recorded=new HashSet<string>();
            var pages=new List<(string,View)>();
            var test=new Book("synthetic-reader-check",1);
            test.Opening(A.Cash,100000m);
            test.Import(new Part("test/coffee","beans",5),100m);
            for(int d=1;d<=57;d++)
            {
                var p=new Part("printed.sample.item.0000000000000000000000000000000000000","probe");
                test.Buy(test.Id("test"),200.25m,p);
                test.Sell(test.Id("test.sale"),345.67m,p);
                test.Post(test.Id("test.service"),A.Expense,A.Cash,20,Flow.Operating);
                if(d==28) test.Post(test.Id("report.reward"),A.Cash,A.Other,70,Flow.Operating);
                if(d==57)
                {
                    test.Issue("recipe.unfinished#57","recipe#47");
                    test.BaseReceipt("inventory.in#57",new Part("item/115/water_ration_small","water_ration_small"),5);
                }
                test.Close(d,test.Cash);
            }
            foreach(string lang in new[]{"English","简体中文"})
            {
                foreach(var key in Menu.Concat(new[]{"voucher","account","review"}))
                {
                    int n=key=="statements"?4:key=="charts"?10:key=="ratios"?12:1;
                    for(int i=0;i<n;i++) pages.Add((lang,new View{
                        Page=key, From=29, To=56, Span=28, Selected=3, Sheet=i, Chart=i, Weekly=i%2==0,
                        Compare=true, Expanded=i, Focus=key=="account"?new[]{A.Cash}:null
                    }));
                }
                void Add(string section, int from, int to, Action<View> change=null)
                {
                    var f=new View{Page=section,From=from,To=to,Span=to-from+1};
                    change?.Invoke(f);
                    pages.Add((lang,f));
                }
                Add("journal",1,56,x=>{x.Account=1;x.CashFlow=Flow.Operating;x.SealedOnly=true;});
                Add("journal",1,57,x=>x.Quality=Reconciliation.Unresolved);
                Add("review",57,57,x=>x.Span=7);
                Add("valuation",57,57,x=>x.Span=7);
                Add("charts",1,57,x=>x.ChartDay=22);
                Add("charts",1,57,x=>x.ChartDay=57);
                foreach(string evidence in new[]{"assets","owners","inv","days"})
                    Add("evidence",29,56,x=>x.Evidence=evidence);
                Add("journal",1,57,x=>{x.Filter="item/115/water_ration_small";x.Exact=true;});
                Add("history",57,57);
            }
            bool restored=false;
            void Restore()
            {
                if(restored) return;
                restored=true;
                fixture=null;Language=language;
                if(!ReferenceEquals(Main.Current,source)) return;
                v=view;
                if(ui?.Handle?.root)
                {
                    var block=ui.Handle.ContentRoot.GetComponent<CanvasGroup>();
                    if(block) block.interactable=true;
                    Render();
                }
                Main.Warn("QA result pages="+count+" labels="+labels+" flags="+warnings+" synthetic="+
                    test.LastClose(56).Seal.Valuation+" sourceUnchanged="+ReferenceEquals(source,Main.Current));
            }
            void Emit(string line)
            {
                if(recorded.Add(line)){Main.Warn("QA "+line);warnings++;}
            }
            void Advance()
            {
                try
                {
                    if(!ReferenceEquals(source,Main.Current) || !ui.Handle.root || count>=pages.Count) {Restore();return;}
                    fixture=test;
                    Language=pages[count].Item1;
                    v=pages[count].Item2;
                    Render();
                    var page=ui.Handle.ContentRoot;
                    var at=(Language=="English"?"en":"zh")+"/"+v.Page;
                    var block=page.GetComponent<CanvasGroup>()??page.gameObject.AddComponent<CanvasGroup>();
                    block.interactable=false;
                    ModHelper.Delay(Id,.09f,()=>{
                        try
                        {
                            if(!page || !ReferenceEquals(source,Main.Current)) {Restore();return;}
                            if(scroll && scroll.content.rect.height>scroll.viewport.rect.height+3 && scroll.verticalNormalizedPosition<.99f)
                                Emit(at+" top="+scroll.verticalNormalizedPosition);
                            var root=(RectTransform)ui.Handle.root.transform;
                            foreach(var txt in page.GetComponentsInChildren<TextMeshProUGUI>(false))
                            {
                                if(!txt.isActiveAndEnabled || string.IsNullOrWhiteSpace(txt.text)) continue;
                                labels++;
                                var rect=txt.rectTransform;
                                var rendered=txt.GetRenderedValues(true);
                                string key=txt.text.Substring(0,Math.Min(34,txt.text.Length));
                                if(rendered.x>rect.rect.width+3 || rendered.y>rect.rect.height+4 || txt.isTextTruncated || txt.isTextOverflowing)
                                    Emit(at+" text="+key+" box="+rect.rect.size+" rendered="+rendered+" truncate="+txt.isTextTruncated);
                                Vector3[] corners=new Vector3[4];rect.GetWorldCorners(corners);
                                var left=root.InverseTransformPoint(corners[0]);
                                var right=root.InverseTransformPoint(corners[2]);
                                if(left.x<root.rect.xMin+12 || right.x>root.rect.xMax-15)
                                    Emit(at+" out="+key+" x="+(int)left.x+".."+(int)right.x);
                            }
                            count++;
                            Advance();
                        }
                        catch(Exception ex) { Main.Warn("QA inspect "+ex);Restore(); }
                    });
                }
                catch(Exception ex) { Main.Warn("QA advance "+ex);Restore(); }
            }
            ModHelper.Delay(Id,.4f,Advance);
        }
    }
}
