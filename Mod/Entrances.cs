using System;
using System.Collections.Generic;
using EPOOutline;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace ProbablyAccountant
{
    // A shop fixture, like StoreCalendar. No inventory entry, price or save ID.
    internal sealed class DeskBook : TooltipInterface, IClickable
    {
        internal bool Reports;
        public override string GetTooltip() => L.T(Reports ? "reports" : "daily");
        public override bool IsTooltipEnabled() => true;
        public void OnClick() => Main.Open(Reports);
    }

    internal sealed class CalendarBooks : MonoBehaviour
    {
        internal AdvCalendarUIManager Calendar;
        internal Image Tab;
        internal TextMeshProUGUI Cutoff, Daily, Reports;

        internal void Select()
        {
            Calendar.OnAnySectionButtonClicked();
            Tab.color = Calendar.selectedColor;
            var through=Main.ClosedDay;
            ScriptFontSwap.Apply(Cutoff,L.T("calendarDate",L.T("day",StoreStation.GetDayCounter()),
                through>0?L.T("cutoff",through):L.T("noClose")));
            var book=Main.Current;
            string left="",right="";
            if(book!=null)
            {
                int count=book.Journal.Count-book.FirstIndex(book.Day);
                left=L.T("liveSummary",Reader.N(book.Cash),count);
                bool monday=Period.Start(book.Day,Period.Week)==book.Day;
                var week=monday?Navigation.PreviousPeriod(book,Period.Week):Report.WeekToDate(book);
                if(week==null || week.Days==0) right=L.T("weekWaiting");
                else
                {
                    string status=week.Gap?L.T("coverageGap"):week.Provisional?L.T("provisional"):
                        week.StartsLate?L.T("recordedDays",week.Days):week.Estimated?L.T("estShort"):L.T("verified");
                    right=L.T(monday?"priorWeekSummary":"weeklySummary",Reader.N(week.Profit),status);
                }
            }
            ScriptFontSwap.Apply(Daily,left);
            ScriptFontSwap.Apply(Reports,right);
            gameObject.SetActive(true);
        }

        // The game also selects sections directly, e.g. when opening a nightly report.
        // Observe the native sections only while the book index is on screen.
        private void LateUpdate()
        {
            if (Calendar.calendarSection.activeSelf || Calendar.nightlyReportSection.activeSelf ||
                Calendar.statusSection.activeSelf)
            {
                Tab.color = Calendar.normalColor;
                gameObject.SetActive(false);
            }
        }
    }

    internal static class Entrances
    {
        private static readonly List<Object> owned = new List<Object>();
        private static CalendarBooks index;

        internal static void Clear()
        {
            if (index && index.isActiveAndEnabled && index.Calendar && !index.Calendar.calendarSection.activeSelf &&
                !index.Calendar.nightlyReportSection.activeSelf && !index.Calendar.statusSection.activeSelf)
                index.Calendar.OnCalendarButtonClicked();
            index = null;
            foreach (Object item in owned)
            {
                if (!item) continue;
                if (item is GameObject go)
                {
                    if (Interactable.currentHoveringInteractable &&
                        Interactable.currentHoveringInteractable.transform.IsChildOf(go.transform))
                        Interactable.currentHoveringInteractable.OnPointerExit(null);
                    go.SetActive(false);
                }
                Object.Destroy(item);
            }
            owned.Clear();
        }

        internal static void Mount()
        {
            Clear();
            try
            {
                if (Main.Desktop)
                {
                    var root = new GameObject("CSA.Books");
                    owned.Add(root);
                    root.transform.SetParent(StoreUIManager.Instance.storeCalendar.transform.parent, false);
                    AddFixture(root.transform, false, -2.23f);
                    AddFixture(root.transform, true, -1.79f);
                }
                else AddCalendarTab(AdvCalendarUIManager.Instance);
            }
            catch (Exception error)
            {
                Clear();
                Main.Warn("CSA entrance: " + error.Message);
            }
        }

        private static void AddFixture(Transform parent, bool reports, float x)
        {
            var go = new GameObject(reports ? "CSA.Ledger" : "CSA.Journal");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = new Vector3(x, -.51f, 0);
            var shape = new DeskProjection(x);
            var renderer = go.AddComponent<SpriteRenderer>();
            renderer.sprite = DeskCover(reports, shape);
            renderer.sortingOrder = 12;
            go.AddComponent<PolygonCollider2D>().points = shape.Outline();
            var outline = go.AddComponent<Outlinable>();
            outline.TryAddTarget(new OutlineTarget(renderer, 0));
            outline.enabled = false;
            go.AddComponent<Interactable>().isControlable = false;
            go.AddComponent<DeskBook>().Reports = reports;
            go.AddComponent<TooltipContainer>();
        }

        private static RectTransform RectNode(Transform parent, string name, Vector2 size, float x, float y)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = parent.gameObject.layer;
            var rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            rect.sizeDelta = size;
            rect.anchoredPosition = new Vector2(x, y);
            return rect;
        }

        private static Button ButtonLike(RectTransform rect, Button original, Color color, string label)
        {
            var image = rect.gameObject.AddComponent<Image>();
            image.sprite = original.image.sprite;
            image.type = original.image.type;
            image.color = color;
            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            button.colors = original.colors;
            var textRect = RectNode(rect, "Title", rect.sizeDelta - new Vector2(12, 4), 0, 0);
            var text = textRect.gameObject.AddComponent<TextMeshProUGUI>();
            var sample = original.GetComponentInChildren<TextMeshProUGUI>(true);
            text.font = sample.font;
            text.color = sample.color;
            text.fontStyle = sample.fontStyle;
            text.alignment = TextAlignmentOptions.Center;
            text.enableAutoSizing = true;
            text.fontSizeMin = 16;
            text.fontSizeMax = sample.fontSize;
            text.raycastTarget = false;
            ScriptFontSwap.Apply(text, label);
            text.fontSizeMax = Mathf.Min(30, sample.fontSize);
            text.enableWordWrapping = false;
            text.margin = new Vector4(10, 0, 10, 0);
            return button;
        }

        private static void AddCalendarTab(AdvCalendarUIManager calendar)
        {
            var original = calendar.statusButton;
            var tab = RectNode(original.transform.parent, "CSA.Tab", original.image.rectTransform.sizeDelta, 0, 0);
            owned.Add(tab.gameObject);
            var button = ButtonLike(tab, original, calendar.normalColor, L.T("tab"));
            var page = RectNode(calendar.UIPanel.transform, "CSA.Index", new Vector2(1100, 600), 0, -45);
            owned.Add(page.gameObject);
            page.gameObject.SetActive(false);
            index = page.gameObject.AddComponent<CalendarBooks>();
            index.Calendar = calendar;
            index.Tab = button.image;
            button.onClick.AddListener(index.Select);
            Caption(page,L.T("calendarIntro"),0,272,34);
            index.Cutoff=Caption(page,"",0,226,23);
            index.Daily=AddChapter(calendar, page, false);
            index.Reports=AddChapter(calendar, page, true);
            // Pixel rules are children of the extra page only. The three
            // native calendar sections keep their own layout and raycasts.
            void Rule(float x,float y,float width,float height,Color32 color)
            {
                var line=RectNode(page,"CSA.Folio",new Vector2(width,height),x,y).gameObject.AddComponent<Image>();
                line.raycastTarget=false;line.color=color;
            }
            var ink=new Color32(121,73,49,150);
            Rule(0,0,2,360,ink);
            foreach(int side in new[]{-1,1})
            {
                Rule(0,side*182,10,6,ink);Rule(0,side*190,4,6,ink);
                Rule(side*353,272,230,2,ink);Rule(side*238,272,8,8,ink);
                Rule(side*245,-302,404,2,ink);
            }
        }

        private static TextMeshProUGUI Caption(Transform page,string value,float x,float y,int size)
        {
            var rect=RectNode(page,"CSA.Caption",new Vector2(x==0?920:470,48),x,y);
            var text=rect.gameObject.AddComponent<TextMeshProUGUI>();
            text.font=FontLoader.Instance.notoSans_Normal;
            text.color=new Color32(79,54,49,255);
            text.alignment=TextAlignmentOptions.Center;
            text.enableAutoSizing=true;text.fontSizeMin=17;text.fontSizeMax=size;
            text.raycastTarget=false;
            ScriptFontSwap.Apply(text,value);
            text.fontSize=size; text.fontSizeMax=size;
            return text;
        }

        private static TextMeshProUGUI AddChapter(AdvCalendarUIManager calendar, Transform page, bool reports)
        {
            var rect = RectNode(page, reports ? "CSA.Reports" : "CSA.Daily", new Vector2(408, 60),
                reports ? 245 : -245, -166);
            var button = ButtonLike(rect, calendar.statusButton, calendar.normalColor, L.T(reports ? "reports" : "daily"));
            var cover = RectNode(rect, "Cover", new Vector2(252, 308), 0, 200);
            var sprite=Cover(reports);
            var shadow=RectNode(rect,"CSA.Shadow",cover.sizeDelta,7,193).gameObject.AddComponent<Image>();
            shadow.transform.SetSiblingIndex(1);
            shadow.sprite=sprite;
            shadow.color=new Color32(81,50,41,73);shadow.raycastTarget=false;
            cover.gameObject.AddComponent<Image>().sprite=sprite;
            Caption(page,L.T(reports?"reportsTip":"dailyTip"),reports?245:-245,-222,22);
            var summary=Caption(page,"",reports?245:-245,-269,24);
            summary.color=reports?Paper.Sea:Paper.Rust;
            summary.fontStyle=FontStyles.Bold;
            summary.enableWordWrapping=false;
            button.onClick.AddListener(() =>
            {
                calendar.CloseUI();
                Main.Open(reports);
            });
            return summary;
        }

        // Trace the counter's left edge and the phone towards the centre of
        // the shutter. The vanishing point lies ~264 source pixels above the
        // front edge of a book. Map both covers into that same plane.
        private readonly struct DeskProjection
        {
            readonly float axis, front;
            public const int Width = 50, Height = 26;
            public DeskProjection(float worldX)
            {
                axis = -100 * worldX;
                front = Width / 2f - 15 - axis * 8.5f / 264;
            }
            // x is measured across the cover from its spine. y=0 is the far edge.
            public int X(int x, int y)
            {
                float left = front + x;
                return Mathf.RoundToInt(left + (axis + Width / 2f - left) * (17 - y) / 264f);
            }
            Vector2 Point(int u, int v, int drop) =>
                new Vector2(X(u,v)-Width/2f, Height/2f-(v+1+drop)) / 100f;
            public Vector2[] Outline() => new [] {
                Point(0,0,0), Point(30,0,0), Point(30,0,4),
                Point(30,17,5), Point(0,17,5), Point(0,17,0)
            };
        }

        private static Sprite DeskCover(bool reports, DeskProjection shape)
        {
            const int w = DeskProjection.Width, h = DeskProjection.Height;
            const int ink = 0x332c39, bronze = 0x916a4c, brass = 0xb88f59;
            const int gilt = 0xd8ad6e, foil = 0xf0d398;
            int dark = reports ? 0x263640 : 0x482e3b;
            int fold = reports ? 0x364950 : 0x643d42;
            int hide = reports ? 0x446867 : 0x8a5047;
            int rim = reports ? 0x58817a : 0xaa6851;
            int glint = reports ? 0x7b9885 : 0xc28461;
            var pixels = new Color32[w * h];
            void Row(int x, int y, int length, int rgb, byte alpha = 255)
            {
                var c = new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, alpha);
                for (int i = 0; i < length; i++) pixels[(h - 1 - y) * w + x + i] = c;
            }
            void Top(int x, int y, int length, int rgb)
            {
                int start = shape.X(x,y);
                Row(start, y + 1, Math.Max(1,shape.X(x+length,y)-start), rgb);
            }

            // Stack the page block vertically below the leather. Its exposed
            // right face and bottom edge share corners with the cover.
            for (int y = 0; y <= 17; y++)
            {
                int a = shape.X(0,y), b = shape.X(30,y);
                Row(a-1, y+7, b-a+2, 0x2d2534, 78);
                Row(a, y+6, b-a, 0x2d2534, 140);
            }
            for (int z = 4; z >= 1; z--)
            {
                for (int y = 0; y <= 17; y++)
                {
                    int a = shape.X(0,y), b = shape.X(30,y);
                    Row(a, y+1+z, b-a, z==4 ? ink : z==3 ? dark : z==2 ? 0x9a805f : 0x725747);
                    if(y==0) Row(b-1,y+1+z,1,ink);
                }
                if(z==4) continue;
                int f = shape.X(0,17);
                Row(f,18+z,1,ink);
                Row(f+1,18+z,4,fold);
                Row(f+2,18+z,2,z==3 ? fold : hide);
                Row(f+5,18+z,1,dark);
                Row(f+6,18+z,23,z==3 ? dark : z==2 ? 0xc3a377 : 0x976e52);
            }
            int ribbon = shape.X(20,17);
            Row(shape.X(8,17), 20, 7, 0xdbc38c);
            Row(shape.X(26,17), 20, 3, 0xb18d65);
            for (int y = 19; y < 24; y++)
            {
                Row(ribbon, y, 4, ink);
                Row(ribbon+1, y, 2, y == 19 ? 0x702E32 : 0xA63D36);
                if (y >= 20) Row(ribbon+1, y, 1, 0xc36045);
            }
            Row(ribbon+1,24,2,ink);

            // Rounded spine, raised bands and a worn, inset brass rule.
            for (int y = 0; y < 18; y++)
            {
                if (y == 0) Top(1, y, 28, ink);
                else Top(0, y, 30, ink);
                if (y == 0 || y == 17) continue;
                Top(1, y, 28, y == 1 ? rim : y == 16 ? fold : hide);
                Top(1, y, 1, fold);
                Top(2, y, 2, rim);
                Top(5, y, 1, dark);
                Top(6, y, 1, y < 15 ? rim : hide);
                Top(28, y, 1, fold);
                if (y == 3 || y == 13)
                {
                    Top(1, y, 4, brass);
                    Top(2, y, 2, gilt);
                }
                if (y == 4 || y == 14) Top(1, y, 4, dark);
                if (y == 3 || y == 14) Top(8, y, 19, y == 3 ? brass : bronze);
                if (y > 3 && y < 14)
                {
                    Top(8, y, 1, brass);
                    Top(26, y, 1, bronze);
                }
            }
            Top(2, 1, 2, glint);
            Top(7, 1, 9, glint);
            Top(23, 1, 4, glint);
            Top(8, 3, 2, gilt);
            Top(25, 3, 2, gilt);
            Top(8, 14, 2, brass);
            Top(25, 14, 2, brass);
            Top(2, 16, 2, hide);

            // Stamped marks follow the same pixel steps as the leather.
            string[] mark = reports
                ? new[] { "........##", "........##", "....##..##", "....##..##",
                          "##..##..##", "##..##..##", "##..##..##", "##########" }
                : new[] { "##########", "##########", "#...##...#", "....##....",
                          "....##....", "....##....", "....##....", "..######.." };
            for (int pass = 1; pass >= 0; pass--)
                for (int y = 0; y < mark.Length; y++)
                    for (int x = 0; x < mark[y].Length; x++)
                        if (mark[y][x] == '#') Top(13 + x + pass, 5 + y + pass, 1,
                            pass != 0 ? dark : y < 2 ? foil : gilt);

            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false)
                { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            owned.Add(tex);
            tex.SetPixels32(pixels);
            tex.Apply(false, false);
            var sprite = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(.5f, .5f), 100, 0, SpriteMeshType.FullRect);
            owned.Add(sprite);
            return sprite;
        }

        // The calendar index shows the front covers straight on.
        private static Sprite Cover(bool reports)
        {
            const int w=72,h=88;
            var pixels=new Color32[w*h];
            void Box(int x,int y,int dx,int dy,int color)
            {
                var c=Paper.Rgb(color);
                for(int i=x;i<x+dx;i++)
                    for(int j=y;j<y+dy;j++) pixels[(h-1-j)*w+i]=c;
            }
            void Frame(int x,int y,int dx,int dy,int color)
            {
                Box(x+2,y,dx-4,dy,color);
                Box(x,y+2,dx,dy-4,color);
                Box(x+1,y+1,dx-2,dy-2,color);
            }
            const int ink=0x332a37, brass=0xc59456, gilt=0xe5ba73, foil=0xffdf9c;
            int dark=reports?0x253742:0x4c2b37, fold=reports?0x314d51:0x6b3940;
            int hide=reports?0x386762:0x924937, rim=reports?0x56847a:0xb36547;
            int glint=reports?0x78a08c:0xcf8856;
            // Square fore-edge, raised spine, split silk bookmark.
            Frame(2,7,68,74,ink);Frame(4,9,64,70,dark);
            Box(15,68,51,9,0x976045);Box(15,70,51,6,0xdab275);
            Box(19,71,39,1,0xf2d59c);Box(22,74,44,1,0xf8d895);
            Box(57,72,10,1,0xb68d57);Box(16,73,20,1,0xb78c57);
            for(int i=0;i<9;i++)
            {
                int length=12+Math.Abs(i-4);
                Box(46+i,71,1,length,i==0||i==8?ink:i==2?0xe57147:0xa33c37);
            }
            Frame(2,2,68,69,ink); Frame(4,4,64,65,fold);
            Box(15,5,52,62,hide);
            Box(16,4,49,1,glint);Box(17,5,48,1,rim);
            Box(6,5,6,63,hide);Box(7,5,2,61,rim);Box(13,5,2,65,dark);
            Box(15,6,1,60,rim);Box(6,70,7,7,fold);Box(8,71,4,5,hide);
            for(int y=9;y<65;y+=4){Box(18,y,1,2,rim);Box(64,y,1,2,fold);}
            foreach(int y in new[]{11,56})
            {
                Box(4,y,9,7,dark);Box(4,y+1,9,4,brass);Box(6,y+1,5,3,gilt);Box(7,y+1,2,2,foil);
            }
            Frame(21,10,41,52,dark);Frame(21,9,41,52,brass);Frame(22,10,39,50,fold);
            Frame(24,12,35,46,hide);
            foreach(int y in new[]{12,54})
            {
                Box(26,y,31,1,brass);
                Box(24,y,3,3,gilt);Box(56,y,3,3,gilt);
                Box(40,y,3,3,foil);
            }
            // The two gilt marks repeat the ones on the actual desk.
            for(int pass=1;pass>=0;pass--)
            {
                int color=pass==1?dark:gilt,x=29+pass,y=24+pass;
                if(reports)
                {
                    Box(x,y+21,25,2,color);
                    for(int i=0;i<3;i++)
                    {
                        Box(x+2+8*i,y+13-6*i,5,7+6*i,color);
                        if(pass==0) Box(x+2+8*i,y+13-6*i,5,2,foil);
                    }
                }
                else
                {
                    Box(x,y,25,4,color);Box(x,y+4,3,3,color);Box(x+22,y+4,3,3,color);
                    Box(x+10,y+4,5,18,color);Box(x+5,y+20,15,3,color);
                    if(pass==0) {Box(x,y,25,1,foil);Box(x+10,y+4,1,16,foil);}
                }
            }
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
            owned.Add(tex);
            tex.SetPixels32(pixels);
            tex.Apply(false, false);
            var sprite = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(.5f, .5f), 100, 0, SpriteMeshType.FullRect);
            owned.Add(sprite);
            return sprite;
        }
    }
}
