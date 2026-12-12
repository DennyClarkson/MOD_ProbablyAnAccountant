using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static ProbablyAccountant.L;

namespace ProbablyAccountant
{
    internal enum PlotMark { None, Estimate, Event, Gap }

    internal sealed class PlotRow
    {
        internal readonly string[] Dates, Notes;
        internal readonly int[] Days;
        internal string Unavailable;
        internal readonly Action[] Open;
        internal readonly PlotMark[] Marks;
        internal readonly decimal?[][] Values;

        internal PlotRow(int metrics, int count)
        {
            Days = new int[count];
            Dates = new string[count];
            Notes = new string[count];
            Open = new Action[count];
            Marks = new PlotMark[count];
            Values = Enumerable.Range(0, metrics).Select(_ => new decimal?[count]).ToArray();
        }
    }

    // All ink except the movable reading rule lives in one masked UI mesh.
    internal sealed class PlotLines : MaskableGraphic
    {
        private readonly List<(Vector2 a, Vector2 b, float width, Color32 color)> lines =
            new List<(Vector2, Vector2, float, Color32)>();

        internal int Count=>lines.Count;
        internal void Trim(int keep)
        {
            if(keep<lines.Count) lines.RemoveRange(keep,lines.Count-keep);
        }

        internal void Line(Vector2 a, Vector2 b, float width, Color32 ink, bool dashed = false)
        {
            if (!dashed) { lines.Add((a, b, width, ink)); return; }
            Vector2 direction = (b - a).normalized;
            float length = (b - a).magnitude;
            for (float i = 0; i < length; i += 14)
                lines.Add((a + direction * i, a + direction * Mathf.Min(i + 8, length), width, ink));
        }

        internal void Rule(float x, float y, float to, Color32 ink, float width = 1, bool dashed = false) =>
            Line(new Vector2(x, y), new Vector2(to, y), width, ink, dashed);

        internal void Post(float x, float y, float to, Color32 ink, float width = 1) =>
            Line(new Vector2(x, y), new Vector2(x, to), width, ink);

        internal void Point(Vector2 at, Color32 ink, bool dashed)
        {
            if (!dashed) { Rule(at.x - 3.5f, at.y, at.x + 3.5f, ink, 7); return; }
            // A hollow diamond remains visible around the current square at an exact tie.
            var radius = new Vector2(3.6f, 3.6f);
            Line(at - radius, at + radius, 10, ink);
            radius = new Vector2(1.9f, 1.9f);
            Line(at - radius, at + radius, 5.4f, Plot.Parchment);
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            foreach (var segment in lines)
            {
                Vector2 v = segment.b - segment.a;
                Vector2 n = new Vector2(-v.y, v.x).normalized * (segment.width / 2);
                int start = mesh.currentVertCount;
                mesh.AddVert(segment.a + n, segment.color, Vector4.zero);
                mesh.AddVert(segment.b + n, segment.color, Vector4.zero);
                mesh.AddVert(segment.b - n, segment.color, Vector4.zero);
                mesh.AddVert(segment.a - n, segment.color, Vector4.zero);
                mesh.AddTriangle(start, start + 1, start + 2);
                mesh.AddTriangle(start, start + 2, start + 3);
            }
        }
    }

    internal static partial class Plot
    {
        internal const int Width = 906;
        const int DateWidth=274;
        private const float Left = ChartPointer.Left, Right = ChartPointer.Right, Bottom = 40, Top = 257;
        private static readonly Color32 Grid = Paper.Rgb(0xd5bf8f);
        private static readonly Color32 Edge = Paper.Rgb(0x966e4d);
        internal static readonly Color32 Parchment = Paper.Rgb(0xf8e8ba);
        private static readonly Color32[] Colors = { Paper.Sea, Paper.Rust, Paper.Rgb(0x484575) };

        internal static void Draw(CustomUIBuilder b, string[] names, PlotRow[] rows, bool forecast,
            bool margins,int selected,Action<int> pin,int solo,Action<int> isolate)
        {
            int n=rows[0].Dates.Length;
            bool bars=!forecast && n==1;
            var series=rows.Length==1?rows[0].Values:rows[0].Values.Concat(rows[1].Values).ToArray();
            var scale=ChartScale.Fit(series,bars);
            if(scale?.Offset!=null) Charts.Caption(b,T("chartOffset",scale.Offset));

            int height=310+(rows.Length==2?3:1)*26;
            var root=Node(b.CurrentContainer,"CSA.Chart",0,0,Width,height);
            var size=root.gameObject.AddComponent<LayoutElement>();
            size.minWidth=size.preferredWidth=Width;
            size.minHeight=size.preferredHeight=height;
            root.gameObject.AddComponent<Image>().color=new Color32(255,241,201,174);
            var layer=Node(root,"Lines",0,0,Width,height);
            layer.pivot=Vector2.zero;
            layer.anchoredPosition=Vector2.zero;
            var lines=layer.gameObject.AddComponent<PlotLines>();
            lines.raycastTarget=false;
            var headers=new TextMeshProUGUI[names.Length];
            var read=Ledger(root,lines,height,rows,names,forecast,margins,bars,headers);
            if(bars)
            {
                read(0);
                Bars(root,lines,scale,rows,names);
                return;
            }
            var map=new ChartPointer(n);
            var notes=new string[n];
            for(int i=0;i<n;i++)
            {
                float x=map.X(i);
                var note=new StringBuilder();
                PlotMark mark=PlotMark.None;
                for(int p=0;p<rows.Length;p++)
                {
                    if(rows[p].Marks[i]>mark) mark=rows[p].Marks[i];
                    string events=rows[p].Notes[i];
                    if(string.IsNullOrEmpty(events)) continue;
                    if(note.Length!=0) note.Append("     /     ");
                    string date=rows[p].Dates[i];
                    note.Append(p==0?date:T("chartPrior",date)).Append("    ").Append(events);
                }
                notes[i]=note.ToString();
                if(mark==PlotMark.Estimate) lines.Rule(x-3,Top+10,x+3,Edge,6);
                else if(mark==PlotMark.Gap)
                {
                    lines.Line(new Vector2(x-5,Top+5),new Vector2(x+5,Top+15),2.5f,Paper.Rust);
                    lines.Line(new Vector2(x-5,Top+15),new Vector2(x+5,Top+5),2.5f,Paper.Rust);
                }
                else if(mark==PlotMark.Event)
                {
                    lines.Post(x,Top+4,Top+17,Paper.Rust,2);
                    lines.Rule(x,Top+14,x+10,Paper.Rust,5);
                    lines.Rule(x,Top+11,x+6,Paper.Rust,2);
                }
            }
            Axes(root,lines,scale,rows[0].Dates,map.X,map.Label);
            // Keep the reading ledger and all axes in one mesh. Filtering
            // rewrites just the colored segments, on the same scale.
            int fixedInk=lines.Count;
            bool interactive=scale!=null && names.Length>1;
            bool tied=false;
            int active=interactive && solo<=names.Length?solo:0;
            var status=b.AddLabel("").Last.SetFixedWidth(Width);
            var strip=status.text;
            status.SetPreferredSize(Width,44);
            strip.richText=false;
            strip.name="CSA.Print";
            strip.enableAutoSizing=true;
            strip.fontSizeMax=18;
            strip.fontSizeMin=13;
            strip.enableWordWrapping=true;
            strip.overflowMode=TextOverflowModes.Ellipsis;
            strip.margin=new Vector4(8,0,8,0);
            strip.raycastTarget=true;
            strip.color=Paper.Sea;
            var detail=strip.gameObject.AddComponent<PageHint>();
            string ordinary=T(forecast?"chartStart":"chartNoEvents");
            string shared=T("chartShared");
            int reading=selected;
            void Note()
            {
                detail.Dismiss();
                string info=notes[reading];
                string message=active>0?T("chartOnly",names[active-1]):tied?shared:"";
                if(string.IsNullOrEmpty(info)) info=message.Length>0?"":ordinary;
                strip.text=detail.tooltipText=message+(message.Length>0 && info.Length>0?"    ·    ":"")+info;
            }
            void Ink()
            {
                lines.Trim(fixedInk);
                tied=false;
                for(int s=0;s<names.Length;s++)
                {
                    headers[s].fontStyle=active==s+1?FontStyles.Bold:FontStyles.Normal;
                    headers[s].color=active==0 || active==s+1?Colors[s]:Paper.Secondary;
                }
                if(scale==null) return;
                for(int p=rows.Length-1;p>=0;p--)
                    tied|=Trace(lines,rows[p].Values,scale,map,forecast || p>0,active);
                lines.SetVerticesDirty();
            }
            if(interactive)
            {
                float slot=(Width-DateWidth)/(float)names.Length;
                for(int s=0;s<names.Length;s++)
                {
                    int chosen=s+1;
                    var hit=Hit(root,DateWidth+slot*s,height-30,slot,30,()=>{
                        active=active==chosen?0:chosen;
                        isolate(active);
                        Ink();
                        Note();
                    });
                    hit.gameObject.AddComponent<PageHint>().tooltipText=T("chartLegend");
                }
            }
            Ink();
            void Read(int i) {reading=i;read(i);Note();}
            var pointer=Hit(root,0,0,Width,Top+19,null).gameObject.AddComponent<PlotPicker>();
            pointer.Bind(map,selected,Read,pin,forecast?null:rows[0].Open);
        }

        // Exact ties keep their true coordinates. Alternate the inks along
        // a shared segment and divide each common point amongst its series.
        static int Members(int mask)=>mask==7?3:(mask&(mask-1))==0?1:2;
        static Color32 Part(int mask,int index)
        {
            for(int s=0;s<Colors.Length;s++)
                if((mask&(1<<s))!=0 && index--==0) return Colors[s];
            return Paper.Ink;
        }

        static bool Trace(PlotLines lines,decimal?[][] series,ChartScale scale,ChartPointer map,bool dashed,int active)
        {
            bool tied=false;
            for(int pass=0;pass<2;pass++)
                for(int s=0;s<series.Length;s++)
                {
                    if(active>0 && active!=s+1) continue;
                    var values=series[s];
                    Vector2 At(int i)=>new Vector2(map.X(i),Bottom+scale.Position(values[i].Value)*(Top-Bottom));
                    bool segment=pass==0;
                    for(int i=segment?1:0;i<values.Length;i++)
                    {
                        if(!values[i].HasValue || segment && !values[i-1].HasValue) continue;
                        int mask=active>0?1<<s:ChartPointer.Group(series,s,i,segment);
                        if(mask==0) continue;
                        int members=Members(mask);
                        var point=At(i);
                        if(!segment)
                        {
                            if(members==1) lines.Point(point,Colors[s],dashed);
                            else
                            {
                                if(dashed) lines.Point(point,Colors[s],true);
                                float width=(dashed?7:10)/(float)members;
                                float x=point.x-width*members/2;
                                for(int k=0;k<members;k++)
                                    lines.Rule(x+k*width,point.y,x+(k+1)*width,Part(mask,k),dashed?6:9);
                            }
                            continue;
                        }
                        var start=At(i-1);
                        if(members==1)
                        {
                            lines.Line(start,point,dashed?2.8f:3.3f,Colors[s],dashed);
                            continue;
                        }
                        tied=true;
                        int count=Math.Max(members,Mathf.RoundToInt((point-start).magnitude/14));
                        for(int k=0;k<count;k++)
                        {
                            Vector2 a=Vector2.Lerp(start,point,k/(float)count);
                            Vector2 z=Vector2.Lerp(start,point,(k+(dashed?.68f:1f))/count);
                            lines.Line(a,z,dashed?3.5f:4.4f,Part(mask,k%members));
                        }
                    }
                }
            return tied;
        }

        private static void Axes(RectTransform root, PlotLines lines, ChartScale scale, string[] dates,
            Func<int, float> x, Action<int, float, float> watchDate)
        {
            if (scale == null)
                Label(root, T("chartNoValue"), Left, (Top + Bottom) / 2, Right - Left, TextAlignmentOptions.Center, Paper.Ink);
            else
                for (int i = 0; i < scale.Labels.Length; i++)
                {
                    float y = Bottom + i * (Top - Bottom) / (scale.Labels.Length - 1);
                    bool zero = scale.Labels[i] == "0";
                    lines.Rule(Left - 5, y, Right, zero ? Edge : Grid, zero ? 2 : 1.5f);
                    Label(root, scale.Labels[i], 4, y, Left - 15, TextAlignmentOptions.MidlineRight, Paper.Ink, true);
                }
            lines.Post(Left, Bottom, Top, Edge, 1.5f);
            lines.Rule(Left, Bottom, Right, Edge, 1.5f);
            lines.Rule(1, 1, Width - 1, Edge, 2);

            // Reserve a full label for each endpoint. A tight axis loses labels, never samples.
            int count = dates.Length;
            float width = Mathf.Clamp(dates.Max(d => d.Sum(c => c >= 0x2e80 ? 19 : 11)) + 8, 78, 288);
            int labels = Math.Min(8, count);
            float overhang = Math.Max(0, Right + width / 2 + 4 - Width);
            while (labels > 2 && x((count - 1) / (labels - 1)) - x(0) < width + 4 + overhang) labels--;
            for (int k = 0; k < labels; k++)
            {
                int i = labels == 1 ? 0 : Mathf.RoundToInt(k * (count - 1f) / (labels - 1));
                float center = x(i);
                float left = Mathf.Clamp(center - width / 2, 4, Width - width - 4);
                lines.Post(center, Bottom - 6, Bottom, Edge, 2);
                Label(root, dates[i], left, 18, width, TextAlignmentOptions.Center, Paper.Ink);
                watchDate(i, left, width);
            }
        }

        // The legend doubles as a fixed reading table. It stays put while the pointer
        // moves to one of the two date links, including the prior period's close.
        private static Action<int> Ledger(RectTransform root, PlotLines lines, int height, PlotRow[] rows,
            string[] names, bool forecast, bool margins, bool bars, TextMeshProUGUI[] headers)
        {
            const int dates = DateWidth;
            float slot = (Width - dates) / (float)names.Length;
            bool pair = rows.Length == 2;
            int readings = pair ? 3 : 1;
            var figures = new TextMeshProUGUI[readings, names.Length];
            var exact = new CustomUITooltipTrigger[readings, names.Length];
            var days = new TextMeshProUGUI[rows.Length];
            var links = new Button[rows.Length];
            RectTransform cursor = null;
            if (!bars)
            {
                cursor = Node(root, "CSA.Rule", 0, Bottom - 4, 3, Top - Bottom + 22);
                var rule = cursor.gameObject.AddComponent<Image>();
                rule.color = new Color32(140, 59, 48, 102);
                rule.raycastTarget = false;
            }
            lines.Rule(1, height - 1, Width - 1, Edge, 2);
            lines.Rule(1, height - 30, Width - 1, Grid, 1.5f);
            lines.Rule(1, 280, Width - 1, Edge, 1.5f);
            Label(root, T(forecast ? "chartForecast" : "date"), 16, height - 16, dates - 22,
                TextAlignmentOptions.MidlineLeft, Paper.Ink);
            for (int s = 0; s < names.Length; s++)
            {
                float x = dates + s * slot;
                lines.Post(x, 283, height - 4, Grid, 1.5f);
                lines.Rule(x + 13, height - 16, x + 45, Colors[s], 3, forecast);
                headers[s]=Label(root, names[s], x + 53, height - 16, slot - 59, TextAlignmentOptions.MidlineLeft, Colors[s]);
            }

            int selected = -1;
            string change = T(margins ? "marginChange" : "readingChange");
            for (int p = 0; p < readings; p++)
            {
                float y = height - 43 - 26 * p;
                bool dashed = forecast || p > 0;
                if (p == 2)
                {
                    lines.Rule(2, y, Width - 2, new Color32(51, 100, 82, 28), 25);
                    Label(root, change, 16, y, dates - 24, TextAlignmentOptions.MidlineLeft, Paper.Ink);
                }
                else
                {
                    if (bars) Bar(lines, 14, 50, y, 12, Paper.Ink, p != 0);
                    else
                    {
                        lines.Rule(14, y, 50, Paper.Ink, dashed ? 2.5f : 3, dashed);
                        lines.Point(new Vector2(32, y), Paper.Ink, dashed);
                    }
                    days[p] = Label(root, "", 59, y, dates - 66, TextAlignmentOptions.MidlineLeft, Paper.Ink);
                }
                if (!forecast && p < rows.Length)
                {
                    int row = p;
                    links[p] = Hit(root, 5, y - 13, dates - 8, 26, () => rows[row].Open[selected]?.Invoke())
                        .GetComponent<Button>();
                }
                for (int s = 0; s < names.Length; s++)
                {
                    var value = figures[p, s] = Label(root, "", dates + slot * s + 13, y, slot - 21,
                        TextAlignmentOptions.MidlineRight, Colors[s], true);
                    value.raycastTarget = true;
                    exact[p, s] = value.gameObject.AddComponent<CustomUITooltipTrigger>();
                }
            }

            return i =>
            {
                if (i == selected) return;
                selected = i;
                if (cursor)
                {
                    int count = rows[0].Dates.Length;
                    float fraction = count == 1 ? .5f : i / (count - 1f);
                    cursor.anchoredPosition = new Vector2(Left + fraction * (Right - Left), cursor.anchoredPosition.y);
                }
                for (int p = 0; p < rows.Length; p++)
                {
                    string date = rows[p].Dates[i];
                    days[p].text = rows.Length == 1 ? date : p == 0 ? T("current") + " · " + date : T("chartPrior", date);
                    Paper.Typeface(days[p]);
                    if (links[p]) links[p].interactable = rows[p].Open[i] != null;
                    for (int s = 0; s < names.Length; s++)
                    {
                        var value = rows[p].Values[s][i];
                        figures[p, s].text = Number(value);
                        exact[p, s].tooltipText = value.HasValue ? days[p].text + " · " + names[s] + "\n" +
                            value.Value.ToString("G29", CultureInfo.InvariantCulture) : "";
                    }
                }
                if (!pair) return;
                for (int s = 0; s < names.Length; s++)
                {
                    bool uneven = rows[0].Days[i] != rows[1].Days[i] && rows[0].Days[i] > 0 && rows[1].Days[i] > 0;
                    var difference = uneven ? null : ChartPage.Difference(rows[0].Values[s][i], rows[1].Values[s][i]);
                    var cell = figures[2, s];
                    cell.text = (difference > 0 ? "+" : "") + Number(difference);
                    cell.color = difference < 0 ? Paper.Rust : difference > 0 ? Paper.Sea : Paper.Ink;
                    exact[2, s].tooltipText = change + " · " + names[s] + "\n" +
                        (difference?.ToString("G29", CultureInfo.InvariantCulture) ?? T(uneven ? "unequalShort" : "chartNoValue"));
                }
            };
        }

        private static string Number(decimal? value)
        {
            if (!value.HasValue) return "—";
            decimal amount = value.Value;
            string text = amount.ToString("#,##0.####", CultureInfo.InvariantCulture);
            return text.Length > 16 || (amount != 0 && text == "0")
                ? amount.ToString("G9", CultureInfo.InvariantCulture) : text;
        }

        private static RectTransform Hit(Transform parent, float x, float y, float w, float h, Action click)
        {
            var node = Node(parent, "Date", x, y, w, h);
            var image = node.gameObject.AddComponent<Image>();
            image.color = new Color32(35, 86, 86, 1);
            if (click == null) return node;
            image.color = new Color32(35, 86, 86, 52);
            var button = node.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            var colors = button.colors;
            colors.normalColor = colors.selectedColor = colors.disabledColor = new Color32(255, 255, 255, 5);
            colors.highlightedColor = new Color32(255, 255, 255, (byte)(w > 120 && h > 30 ? 42 : 102));
            colors.pressedColor = Color.white;
            colors.fadeDuration = 0;
            button.colors = colors;
            button.onClick.AddListener(() => click());
            return node;
        }

        private static RectTransform Node(Transform parent, string name, float x, float y, float width, float height)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = parent.gameObject.layer;
            var rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = Vector2.zero;
            rect.sizeDelta = new Vector2(width, height);
            rect.anchoredPosition = new Vector2(x + width / 2, y + height / 2);
            return rect;
        }

        private static TextMeshProUGUI Label(RectTransform parent, string value, float x, float y, float width,
            TextAlignmentOptions alignment, Color32 ink, bool numeral = false)
        {
            var label = Node(parent, "CSA.Print", x, y - 13, width, 26).gameObject.AddComponent<TextMeshProUGUI>();
            var sample = CustomUIManager.Instance.labelPrefab?.GetComponentInChildren<TextMeshProUGUI>(true);
            if (sample) label.font = sample.font;
            label.richText = false;
            label.color = ink;
            label.alignment = alignment;
            label.raycastTarget = false;
            label.enableWordWrapping = false;
            label.enableAutoSizing = true;
            label.fontSizeMax = numeral ? 19 : 18;
            label.fontSizeMin = 14;
            label.text = value.Length == 0 && numeral ? "0" : value;
            Paper.Typeface(label, numeral);
            return label;
        }
    }
}
