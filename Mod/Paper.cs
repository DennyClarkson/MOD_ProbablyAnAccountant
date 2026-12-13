using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Object=UnityEngine.Object;

namespace ProbablyAccountant
{
    // All textures and layout changes are local to the reader. Coordinates
    // in the artwork are half-resolution, with the top left as the origin.
    internal static partial class Paper
    {
        internal const int Width=1260, Height=844;
        static readonly Sprite[] Pages=new Sprite[2];
        static readonly Sprite[] Covers=new Sprite[2];
        static Sprite ticket,chevron;
        internal static readonly Color32 Ink=Rgb(0x392f35), Rust=Rgb(0x8c3b30), Sea=Rgb(0x235656);
        internal static readonly Color32 Secondary=Rgb(0x694931), Bronze=Rgb(0xad7546);
        internal static readonly Color32 Cream=Rgb(0xffefbc), Mark=Rgb(0xd5a15b);
        internal static Color32 Rgb(int c)=>new Color32((byte)(c>>16),(byte)(c>>8),(byte)c,255);

        static Sprite Make(Color32[] pixels,int w,int h,int border=0)
        {
            var tex=new Texture2D(w,h,TextureFormat.RGBA32,false)
                {filterMode=FilterMode.Point, wrapMode=TextureWrapMode.Clamp};
            tex.SetPixels32(pixels);
            tex.Apply(false,true);
            return Sprite.Create(tex,new Rect(0,0,w,h),new Vector2(.5f,.5f),100,0,SpriteMeshType.FullRect,
                Vector4.one*border);
        }

        static Sprite Ticket()
        {
            if(ticket) return ticket;
            var px=new Color32[256];
            for(int y=0;y<16;y++) for(int x=0;x<16;x++)
            {
                int u=Math.Min(x,15-x),v=Math.Min(y,15-y);
                if(u+v<4) continue;
                byte tone=(byte)(u+v==4 || u*v==0 ? 169 : y==1 ? 207 : 255);
                px[y*16+x]=new Color32(tone,tone,tone,255);
            }
            return ticket=Make(px,16,16,6);
        }

        static Sprite Chevron()
        {
            if(chevron) return chevron;
            var px=new Color32[16*16];
            for(int x=3;x<=12;x++)
            {
                int y=4+Math.Min(Math.Abs(7-x),Math.Abs(8-x));
                for(int k=0;k<3;k++) px[(y+k)*16+x]=Rgb(0xffffff);
            }
            return chevron=Make(px,16,16);
        }

        // A pair of tiny leather covers cue the same two routes as the
        // desk books. They belong to the index and never consume a click.
        static Sprite Cover(bool daily)
        {
            int i=daily?0:1;
            if(Covers[i]) return Covers[i];
            const int w=15,h=13;
            var p=new Color32[w*h];
            void Box(int x,int y,int dx,int dy,Color32 c)
            {
                for(int v=y;v<y+dy;v++) for(int u=x;u<x+dx;u++) p[(h-v-1)*w+u]=c;
            }
            Box(1,0,13,12,Ink); Box(0,1,15,10,Ink);
            Box(1,1,13,9,daily?Rust:Sea);
            Box(1,10,12,1,Mark); Box(2,10,10,1,Cream);
            Box(2,1,1,8,daily?Rgb(0xc47351):Rgb(0x5e9890));
            if(daily)
            {
                Box(5,3,7,1,Cream); Box(8,4,1,4,Cream);
            }
            else for(int k=0;k<3;k++) Box(5+3*k,6-k*2,2,2+k*2,k==1?Mark:Cream);
            Box(10,10,2,3,daily?Rust:Sea);
            return Covers[i]=Make(p,w,h);
        }

        internal static void Chapter(TMP_Text text,bool daily)
        {
            text.name=daily?"CSA.Daily":"CSA.Results";
            text.margin=new Vector4(38,0,0,0);
            var go=new GameObject("CSA.Cover",typeof(RectTransform),typeof(Image));
            go.layer=text.gameObject.layer;
            var rect=(RectTransform)go.transform;
            rect.SetParent(text.transform,false);
            rect.anchorMin=rect.anchorMax=rect.pivot=new Vector2(0,.5f);
            rect.anchoredPosition=new Vector2(1,0);
            rect.sizeDelta=new Vector2(30,26);
            var icon=go.GetComponent<Image>();
            icon.sprite=Cover(daily);
            icon.raycastTarget=false;
        }

        static Sprite Page(bool daily)
        {
            int index=daily?0:1;
            if(Pages[index]) return Pages[index];
            const int w=Width/2,h=Height/2,gutter=111;
            var px=new Color32[w*h];
            void Box(int x,int y,int dx,int dy,int rgb)
            {
                var col=Rgb(rgb);
                for(int j=y;j<y+dy;j++) for(int i=x;i<x+dx;i++) px[(h-j-1)*w+i]=col;
            }
            void Round(int x,int y,int dx,int dy,int rgb)
            {
                Box(x+3,y,dx-6,dy,rgb);Box(x+1,y+1,dx-2,dy-2,rgb);Box(x,y+3,dx,dy-6,rgb);
            }
            int hide=daily?0x853e36:0x255257;
            int bright=daily?0xba6a48:0x497e77;
            int deep=daily?0x512c32:0x203841;
            Round(0,0,w,h,0x281f2b);
            Round(1,1,w-2,h-3,deep);
            Round(2,2,w-4,h-6,bright);
            Round(3,3,w-6,h-8,hide);
            for(int x=10;x<w-12;x+=5){Box(x,4,3,1,bright);Box(x,h-8,3,1,bright);}
            Round(8,20,w-16,h-29,deep);
            Round(9,20,w-18,h-30,0xb37e56);
            Round(9,20,w-19,h-32,0xf4d599);
            Round(9,20,w-20,h-34,0xc49561);
            Round(9,20,w-21,h-35,0xe8d5a4);
            Box(11,21,gutter-11,h-39,0xd9be89);
            Box(13,22,w-30,1,0xffeaba);
            Box(13,h-20,w-32,1,0xbd8854);
            Box(13,h-18,w-32,1,0xffecb7);
            // A folded register and a bound leaf. Keep the writing surface
            // free of fixed horizontal rules so it also works with scrolling.
            int[] tones={0x996348,0xb48459,0xcda675,0xd7b582,0xdfc28d,0xe2c995,0xe6d19f};
            for(int i=0;i<tones.Length;i++)
            {
                Box(gutter+i,22,1,h-42,tones[i]);
                if(i<3) Box(gutter-1-i,22,1,h-42,tones[i+1]);
            }
            Box(gutter+8,25,1,h-49,0xc98e69);
            Box(gutter+10,25,1,h-49,0xd9ad7c);
            Box(12,23,1,h-44,0xedce94);
            // Deterministic flecks, independent of the shop's random stream.
            uint grain=2166136261;
            for(int k=0;k<2900;k++)
            {
                grain=unchecked(grain*1664525+1013904223);
                int x=gutter+13+(int)(grain%(w-gutter-31));
                int y=24+(int)((grain>>16)%(h-46));
                Box(x,y,k%7==0?2:1,1,(grain&1)==0?0xe2ce9d:0xeedbaa);
            }
            for(int k=0;k<8;k++)
            {
                int y=36+k*50;
                Round(gutter-8,y-1,6,7,0x895239); Round(gutter+3,y-1,6,7,0x936044);
                Box(gutter-7,y,15,5,deep);Box(gutter-6,y,13,4,0xb4744c);
                Box(gutter-6,y,13,1,0xf7d990);Box(gutter-3,y+1,2,2,0xffdfa1);
            }
            for(int side=0;side<2;side++)
            {
                int u=side==0?22:w-53;
                Box(u,11,22,1,0xe4b675);Box(u+3,13,16,1,0xc58351);Box(u+10,9,2,5,0xf6cf84);
            }
            // The guild seal sits below the section index on the narrow leaf.
            const int cx=59,cy=367;
            for(int y=-27;y<=27;y++) for(int x=-34;x<=34;x++)
            {
                int d=x*x+y*y;
                if((d>=572 && d<=640 || d>=465 && d<=493) && (x*13+y*7)%19!=0)
                    Box(cx+x,cy+y,1,1,0x9e674c);
                if(Math.Abs(y)<8 && Math.Abs(x)<23) Box(cx+x,cy+y,1,1,0xd9be89);
                if(Math.Abs(y)==8 && Math.Abs(x)<32) Box(cx+x,cy+y,1,1,0x9e674c);
            }
            string[] letters={".####.#####..###.","#.....#.....#...#","#.....#.....#...#",
                "#.....#####.#####","#.........#.#...#","#.........#.#...#",".####.#####.#...#"};
            for(int y=0;y<letters.Length;y++) for(int x=0;x<letters[y].Length;x++)
                if(letters[y][x]=='#') Box(cx-17+x*2,cy-7+y*2,2,2,0x93593f);
            for(int i=-1;i<=1;i++)
            {
                Box(cx+i*9,cy-18+Math.Abs(i)*2,1,6,0x9e674c);
                Box(cx+i*9-2,cy-16+Math.Abs(i)*2,5,1,0x9e674c);
                Box(cx+i*7-1,cy+12,3,5,0x9e674c);
            }
            // Notched woven bookmark at the foot of the active leaf.
            int ribbon=w-59;
            for(int i=0;i<14;i++)
            {
                int len=11+Math.Abs(i-7)*2/3;
                Box(ribbon+i,h-20,1,len,i==0 || i==13?deep:i==2 || i==11?0xe8af68:0xa74936);
            }
            return Pages[index]=Make(px,w,h);
        }

        internal static void Clear()
        {
            void Free(Sprite sprite)
            {
                if(!sprite) return;
                Object.Destroy(sprite.texture); Object.Destroy(sprite);
            }
            for(int i=0;i<Pages.Length;i++){ Free(Pages[i]); Pages[i]=null; Free(Covers[i]); Covers[i]=null; }
            for(int i=0;i<Symbols.Length;i++){Free(Symbols[i]);Symbols[i]=null;}
            Free(leafLine);leafLine=null;Free(leafTab);leafTab=null;
            Free(ticket);ticket=null; Free(chevron);chevron=null;
        }

        // Names are scoped to controls created by this mod. They let a redraw
        // restyle a subtree without guessing state from a transient tint.
        internal static void Tab(CustomUIElement e,bool active,bool section)
        {
            if(e.button) e.button.name=active?"CSA.Active":section?"CSA.Index":"CSA.Control";
        }

        internal static void Typeface(TMP_Text txt,bool numeral=false)
        {
            var fonts=FontLoader.Instance;
            if(!fonts || !txt || string.IsNullOrEmpty(txt.text)) return;
            var face=ScriptFontSwap.FontForText(txt.text);
            if(!face) face=numeral?fonts.tektur:fonts.notoSans_Normal;
            if(face) txt.font=face;
        }

        internal static void EnableTurn(Button button,bool enabled)
        {
            if(!button || button.interactable==enabled) return;
            button.interactable=enabled;
            var text=button.GetComponentInChildren<TextMeshProUGUI>(true);
            if(text) text.color=enabled?Ink:Rgb(0x806b50);
        }

        internal static void ButtonInk(Button btn,bool daily)
        {
            var bg=btn.targetGraphic as Image;
            if(!bg) return;
            string name=btn.name;
            bool good=name=="CSA.Good", alert=name=="CSA.Alert";
            bool selected=name=="CSA.Active" || name=="CSA.Chosen" || good || alert;
            bool red=alert || daily && !good;
            bool index=name=="CSA.Index" || name=="CSA.Chosen";
            bool amount=name=="CSA.Number";
            bool link=name=="CSA.Inline" || amount;
            bg.sprite=link?null:index?LeafButton(selected):Ticket();
            bg.type=link?Image.Type.Simple:Image.Type.Sliced;
            bg.color=Color.white;
            var cc=btn.colors;
            cc.normalColor=selected?(red?Rust:Sea):index?new Color32(250,224,168,196):link?
                new Color32(182,142,82,34):Rgb(0xe2c48b);
            cc.selectedColor=cc.normalColor;
            cc.highlightedColor=selected?(red?Rgb(0xa94c32):Rgb(0x366c68)):Rgb(0xffe9a8);
            cc.pressedColor=selected?Ink:Mark;
            cc.disabledColor=new Color32(158,131,94,78);
            // The game creates each prefab with a white canvas tint. Never
            // tween the whole page from white when assigning its paper style.
            cc.fadeDuration=0;cc.colorMultiplier=1;
            btn.transition=Selectable.Transition.ColorTint;btn.colors=cc;
            foreach(var txt in btn.GetComponentsInChildren<TextMeshProUGUI>(true))
            {
                txt.color=selected?Cream:!btn.interactable?Rgb(0x806b50):amount?ValueInk(txt.text,Sea):link?Sea:Ink;
                if(link || index)
                {
                    var rect=txt.rectTransform;
                    var fitter=txt.GetComponent<ContentSizeFitter>();
                    if(fitter) fitter.enabled=false;
                    var parent=btn.GetComponent<HorizontalOrVerticalLayoutGroup>();
                    if(parent) parent.enabled=false;
                    rect.anchorMin=Vector2.zero;rect.anchorMax=Vector2.one;
                    rect.offsetMin=new Vector2(index?14:amount?4:5,1);
                    rect.offsetMax=new Vector2(amount?-10:-3,-1);
                    txt.alignment=amount?TextAlignmentOptions.MidlineRight:TextAlignmentOptions.MidlineLeft;
                    txt.enableWordWrapping=!amount && !index;
                    if(index)
                    {
                        txt.fontStyle=selected?FontStyles.Bold:FontStyles.Normal;
                        txt.fontSizeMax=21;
                        rect.offsetMax=new Vector2(-8,-1);
                    }
                    txt.margin=Vector4.zero;
                }
                txt.overflowMode=TextOverflowModes.Ellipsis;
                Typeface(txt,amount);
            }
        }

        static Color32 ValueInk(string text,Color32 positive)
        {
            return text!=null && text.StartsWith("-",StringComparison.Ordinal)?Rust:positive;
        }

        static void Field(Selectable field)
        {
            if(!(field.targetGraphic is Image paper)) return;
            paper.sprite=Ticket(); paper.type=Image.Type.Sliced; paper.color=Color.white;
            var tint=field.colors;
            tint.normalColor=Rgb(0xf5dfab);
            tint.highlightedColor=Rgb(0xffedb6);
            tint.selectedColor=Rgb(0xfff1c4);
            tint.pressedColor=Rgb(0xe9bd72);
            tint.disabledColor=Rgb(0xd9be89);
            tint.colorMultiplier=1; tint.fadeDuration=0;
            field.transition=Selectable.Transition.ColorTint;
            field.colors=tint;
        }

        // The game renders on Unity's main thread. Reuse the buffers across
        // subtrees but do not keep destroyed windows or inactive rows alive.
        static readonly List<TextMeshProUGUI> labels=new List<TextMeshProUGUI>(128);
        static readonly List<Selectable> controls=new List<Selectable>(64);
        internal static void Letter(Transform root,bool daily)
        {
            root.GetComponentsInChildren(true,labels);
            root.GetComponentsInChildren(true,controls);
            try { ApplyInk(daily); }
            finally { labels.Clear(); controls.Clear(); }
        }

        static void ApplyInk(bool daily)
        {
            foreach(var txt in labels)
            {
                string name=txt.name;
                if(name=="CSA.Cell" || name=="CSA.TNumber" || name=="CSA.Summary" || name=="CSA.Print") continue;
                // A control owns the type and ink of its own children.
                // Do not style every caption again as a standalone label.
                if(txt.GetComponentInParent<Selectable>(true)) continue;
                Color32 color=txt.color;
                if(name=="Label" && color.r==55) continue;
                Color32 ink=name=="CSA.Daily"?Rust:name=="CSA.Results"?Sea:
                    color.r==253 && color.g==210?(daily?Rust:Sea):Ink;
                txt.color=name=="CSA.Band"?Cream:name=="CSA.Warning"?Rust:
                    name=="CSA.Figure"?ValueInk(txt.text,ink):ink;
                Typeface(txt,name=="CSA.Figure");
            }
            foreach(var field in controls)
            {
                if(field is Button btn && btn.name!="Date" && btn.name!="CSA.Record" && btn.name!="CSA.Prior" && btn.name!="CSA.Link" &&
                    !btn.GetComponentInParent<TMP_Dropdown>(true) && !btn.GetComponentInParent<TMP_InputField>(true))
                {
                    ButtonInk(btn,daily);
                    continue;
                }
                if(field is TMP_InputField input) {InputInk(input); continue;}
                if(field is TMP_Dropdown drop) {DropdownInk(drop); continue;}
                if(field is Scrollbar bar && bar.targetGraphic) bar.targetGraphic.color=Rgb(0xb98156);
                var colors=field.colors;
                if(colors.fadeDuration==0) continue;
                colors.fadeDuration=0;
                field.colors=colors;
            }
        }

        static void InputInk(TMP_InputField input)
        {
            Field(input);
            input.customCaretColor=true; input.caretColor=Ink;
            input.selectionColor=new Color32(113,132,111,95);
            if(input.textComponent)
            {
                input.textComponent.color=Ink;
                input.textComponent.richText=false;
                input.textComponent.fontSize=18;
                Typeface(input.textComponent);
            }
            if(input.placeholder is TMP_Text hint)
            {
                hint.color=Rgb(0x735139);
                hint.enableAutoSizing=true;
                hint.fontSizeMax=17;hint.fontSizeMin=13;
                hint.enableWordWrapping=false;
                Typeface(hint);
            }
        }

        static void DropdownInk(TMP_Dropdown drop)
        {
            Field(drop);
            foreach(var arrow in drop.GetComponentsInChildren<Image>(true))
                if(arrow!=drop.targetGraphic && arrow.transform.parent==drop.transform &&
                    arrow.name.IndexOf("arrow",StringComparison.OrdinalIgnoreCase)>=0)
                {
                    arrow.sprite=Chevron();arrow.type=Image.Type.Simple;arrow.color=Rust;
                }
            if(drop.captionText)
            {
                drop.captionText.color=Ink;
                drop.captionText.enableAutoSizing=true;
                drop.captionText.fontSizeMax=18; drop.captionText.fontSizeMin=13;
                Typeface(drop.captionText);
            }
        }

        // Work in the game's canvas units. An operating-system pixel count
        // does not reflect the HUD scale on windowed or ultrawide displays.
        internal static void Fit(CustomUIWindow window,bool enlarged,Vector2? position)
        {
            var rect=(RectTransform)window.root.transform;
            var parent=rect.parent as RectTransform;
            Vector2 where=position??rect.anchoredPosition;
            if(parent && parent.rect.width>0 && parent.rect.height>0)
            {
                float maxWidth=parent.rect.width*.975f, maxHeight=parent.rect.height*.953f;
                float scale=Mathf.Min(enlarged?1.18f:1f,Mathf.Min(maxWidth/Width,maxHeight/Height));
                rect.localScale=new Vector3(scale,scale,1);
                if(rect.anchorMin==rect.anchorMax && rect.anchorMin==new Vector2(.5f,.5f))
                {
                    where.x=Mathf.Clamp(where.x,Width*scale*rect.pivot.x-maxWidth/2,
                        maxWidth/2-Width*scale*(1-rect.pivot.x));
                    where.y=Mathf.Clamp(where.y,Height*scale*rect.pivot.y-maxHeight/2,
                        maxHeight/2-Height*scale*(1-rect.pivot.y));
                }
            }
            window.SetPosition(where);
        }

        internal static void Apply(CustomUIWindow window,bool daily,bool reuse,Transform index)
        {
            var root=window.root;
            var frame=window.frame;
            var content=window.ContentRoot;
            if(!frame || !content) return;
            var title=frame.titleText;
            if(title)
            {
                title.alignment=TextAlignmentOptions.Center;
                title.fontSize=23;title.color=Cream;
                Typeface(title);
            }
            var bg=root.GetComponent<Image>()??root.AddComponent<Image>();
            bg.type=Image.Type.Simple;bg.sprite=Page(daily);bg.color=Color.white;
            if(!reuse)
            {
                foreach(var image in root.GetComponentsInChildren<Image>(true))
                {
                    if(image==bg || image.transform.IsChildOf(content) || image.GetComponentInParent<Button>()) continue;
                    image.color=Color.clear;
                }
                var layout=content.GetComponent<LayoutGroup>();
                if(layout) layout.padding=new RectOffset(246,30,15,38);
            }
            // The persistent index styles its controls when the selection
            // changes. Its parked row pool needs no inspection or repaint.
            for(int i=0;i<content.childCount;i++)
            {
                var child=content.GetChild(i);
                if(child!=index) Letter(child,daily);
            }
        }
    }
}
