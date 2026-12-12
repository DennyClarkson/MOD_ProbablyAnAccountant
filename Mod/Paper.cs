using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Object=UnityEngine.Object;

namespace ProbablyAccountant
{
    // All artwork belongs to this window. Never change a shared prefab, an
    // atlas, or a global colour. The cover, paper and binding are one draw.
    internal static class Paper
    {
        internal const int Width=1056,Height=808;
        static readonly Sprite[] Pages=new Sprite[2];
        static readonly Color32 Ink=Rgb(0x46343b), Rust=Rgb(0x923c29), Sea=Rgb(0x235356);
        static readonly Color32 Cream=Rgb(0xffefbc), Mark=Rgb(0xdcb46e);
        static Color32 Rgb(int c)=>new Color32((byte)(c>>16),(byte)(c>>8),(byte)c,255);
        static Sprite Page(bool daily)
        {
            int index=daily?0:1;
            if(Pages[index]) return Pages[index];
            const int w=Width/2,h=Height/2;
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
            for(int x=12;x<w-12;x+=5){ Box(x,5,3,1,bright); Box(x,h-8,3,1,bright); }
            Box(8,6,1,h-15,deep);Box(9,6,1,h-15,bright);
            // Flyleaf, stepped edge of the paper block and worn binding.
            Round(11,20,w-19,h-29,deep);
            Round(12,20,w-21,h-30,0xb37e56);
            Round(12,20,w-22,h-32,0xf4d599);
            Round(12,20,w-23,h-34,0xc49561);
            Round(12,20,w-24,h-35,0xe7d29e);
            Box(13,21,1,h-38,0xcda673);Box(14,21,2,h-38,0xd9b87d);
            Box(17,22,w-33,1,0xffeaba);Box(18,h-20,w-36,1,0xbd8854);
            Box(18,h-18,w-36,1,0xffecb7);
            for(int k=0;k<7;k++)
            {
                int y=35+k*55;
                Box(4,y,10,5,deep);Box(4,y,10,3,0xc38452);
                Box(5,y,8,1,0xf5ce80);Box(6,y+1,1,2,0xffdfa1);
            }
            for(int x=0;x<2;x++)
            {
                int u=x==0?20:w-40;
                Box(u,11,17,1,0xe4b675);Box(u+3,13,11,1,0xc58351);
                Box(u+7,9,3,5,0xf6cf84);
            }
            Box(w-64,h-20,13,16,deep);
            Box(w-63,h-20,11,15,0xaf4636);Box(w-61,h-20,1,15,0xde8554);
            var tex=new Texture2D(w,h,TextureFormat.RGBA32,false){filterMode=FilterMode.Point};
            tex.SetPixels32(px); tex.Apply(false,true);
            return Pages[index]=Sprite.Create(tex,new Rect(0,0,w,h),new Vector2(.5f,.5f),100,0,SpriteMeshType.FullRect);
        }
        internal static void Clear()
        {
            for(int i=0;i<Pages.Length;i++) if(Pages[i])
            {
                Object.Destroy(Pages[i].texture); Object.Destroy(Pages[i]); Pages[i]=null;
            }
        }
        // A tinted tab uses a colour swatch until Apply runs, so a redraw can
        // use the same functions for native and custom controls.
        internal static void Tab(CustomUIElement e,bool active,bool section)
        {
            if(e.image) e.image.color=active?new Color32(249,204,127,255):
                section?new Color32(244,203,121,255):Color.white;
        }
        static void ButtonInk(Button btn,bool daily)
        {
            var bg=btn.targetGraphic as Image;
            if(!bg) return;
            var c=(Color32)bg.color;
            bool selected=c.r==249 && c.g==204;
            bool chapter=c.r==244 && c.g==203;
            bg.sprite=null; bg.type=Image.Type.Simple;
            bg.color=Color.white;
            var cc=btn.colors;
            cc.normalColor=selected?(daily?Rust:Sea):chapter?Rgb(0xc99f68):Rgb(0xdbc18a);
            cc.selectedColor=cc.normalColor;
            cc.highlightedColor=selected?(daily?Rgb(0xa94c32):Rgb(0x366c68)):Rgb(0xffe9a8);
            cc.pressedColor=Mark;
            cc.fadeDuration=.06f; cc.colorMultiplier=1;
            btn.transition=Selectable.Transition.ColorTint; btn.colors=cc;
            foreach(var txt in btn.GetComponentsInChildren<TextMeshProUGUI>(true))
                txt.color=selected?Cream:Ink;
        }
        internal static void Letter(Transform root,bool daily)
        {
            foreach(var txt in root.GetComponentsInChildren<TextMeshProUGUI>(true))
            {
                if(txt.GetComponentInParent<TMP_Dropdown>() || txt.GetComponentInParent<TMP_InputField>()) continue;
                Color32 color=txt.color;
                if(txt.gameObject.name!="Label" || color.r!=55)
                    txt.color=color.r==253 && color.g==210?(daily?Rust:Sea):Ink;
                if(L.Language=="简体中文" && !string.IsNullOrEmpty(txt.text))
                    ScriptFontSwap.Apply(txt,txt.text);
            }
            foreach(var btn in root.GetComponentsInChildren<Button>(true))
                if(btn.gameObject.name!="Date" && !btn.GetComponentInParent<TMP_Dropdown>() &&
                    !btn.GetComponentInParent<TMP_InputField>()) ButtonInk(btn,daily);
            foreach(var bar in root.GetComponentsInChildren<Scrollbar>(true))
                if(bar.targetGraphic) bar.targetGraphic.color=Rgb(0xb98156);
        }
        internal static void Apply(CustomUIWindow window,bool daily)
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
                if(L.Language=="简体中文") ScriptFontSwap.Apply(title,title.text);
            }
            var bg=root.GetComponent<Image>()??root.AddComponent<Image>();
            bg.type=Image.Type.Simple; bg.sprite=Page(daily); bg.color=Color.white;
            foreach(var image in root.GetComponentsInChildren<Image>(true))
            {
                if(image==bg || image.transform.IsChildOf(content) || image.GetComponentInParent<Button>()) continue;
                image.color=Color.clear;
            }
            // The window's own layout drives the content rectangle after Show.
            // Inset its children instead, including the scroll viewport.
            var layout=content.GetComponent<LayoutGroup>();
            if(layout) layout.padding=new RectOffset(32,24,8,36);
            Letter(content,daily);
        }
    }
}
