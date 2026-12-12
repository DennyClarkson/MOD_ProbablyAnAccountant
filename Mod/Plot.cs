using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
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

    internal sealed class PlotHover : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        internal Action Enter, Exit;
        public void OnPointerEnter(PointerEventData data) => Enter?.Invoke();
        public void OnPointerExit(PointerEventData data) => Exit?.Invoke();
    }

    // All ink except the movable reading rule lives in one masked UI mesh.
    internal sealed class PlotLines : MaskableGraphic
    {
        private readonly List<(Vector2 a, Vector2 b, float width, Color32 color)> lines =
            new List<(Vector2, Vector2, float, Color32)>();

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
        private const float Left = 118, Right = 842, Bottom = 40, Top = 257;
        private static readonly Color32 Grid = Paper.Rgb(0xd5bf8f);
        private static readonly Color32 Edge = Paper.Rgb(0x966e4d);
        internal static readonly Color32 Parchment = Paper.Rgb(0xf8e8ba);
        private static readonly Color32[] Colors = { Paper.Sea, Paper.Rust, Paper.Rgb(0x484575) };

        internal static void Draw(CustomUIBuilder b, string[] names, PlotRow[] rows, bool forecast,
            bool margins = false, int selected = 0)
        {
            int n = rows[0].Dates.Length;
            bool bars = !forecast && n == 1;
            var series = rows.Length == 1 ? rows[0].Values : rows[0].Values.Concat(rows[1].Values).ToArray();
            var scale = ChartScale.Fit(series, bars);
            if (scale?.Offset != null) Charts.Caption(b, T("chartOffset", scale.Offset));
            float step = (Right - Left) / Math.Max(1, n - 1);
            float X(int i) => n == 1 ? (Left + Right) / 2 : Left + step * i;

            int height = 310 + (rows.Length == 2 ? 3 : 1) * 26;
            var root = Node(b.CurrentContainer, "CSA.Chart", 0, 0, Width, height);
            var size = root.gameObject.AddComponent<LayoutElement>();
            size.minWidth = size.preferredWidth = Width;
            size.minHeight = size.preferredHeight = height;
            root.gameObject.AddComponent<Image>().color = new Color32(255, 241, 201, 174);
            var layer = Node(root, "Lines", 0, 0, Width, height);
            layer.pivot = Vector2.zero;
            layer.anchoredPosition = Vector2.zero;
            var lines = layer.gameObject.AddComponent<PlotLines>();
            lines.raycastTarget = false;

            var read = Ledger(root, lines, height, rows, names, forecast, margins, bars);
            if (bars)
            {
                read(0);
                Bars(root, lines, scale, rows, names);
                return;
            }
            int pinned = forecast ? 0 : selected;
            read(pinned);
            var notes = new string[n];
            void Watch(int column, float left, float y, float w, float h)
            {
                Action click = rows[0].Open[column];
                if (forecast) click = () => { pinned = column; read(column); };
                var hit = Hit(root, left, y, w, h, click);
                var hover = hit.gameObject.AddComponent<PlotHover>();
                hover.Enter = () => read(column);
                if (forecast) hover.Exit = () => read(pinned);
                if (notes[column].Length != 0)
                    hit.gameObject.AddComponent<CustomUITooltipTrigger>().tooltipText = notes[column];
            }
            for (int i = 0; i < n; i++)
            {
                float x = X(i);
                var note = new StringBuilder();
                PlotMark mark = PlotMark.None;
                for (int p = 0; p < rows.Length; p++)
                {
                    if (rows[p].Marks[i] > mark) mark = rows[p].Marks[i];
                    string events = rows[p].Notes[i];
                    if (string.IsNullOrEmpty(events)) continue;
                    if (note.Length != 0) note.AppendLine();
                    string date = rows[p].Dates[i];
                    note.Append(p == 0 ? date : T("chartPrior", date)).AppendLine().Append(events);
                }
                // Cost estimates often persist across an entire month. Reserve
                // flags for specific events, and break the line at missing data.
                if (mark == PlotMark.Estimate)
                    lines.Rule(x - 3, Top + 10, x + 3, Edge, 6);
                else if (mark == PlotMark.Gap)
                {
                    lines.Line(new Vector2(x-5, Top+5), new Vector2(x+5, Top+15), 2.5f, Paper.Rust);
                    lines.Line(new Vector2(x-5, Top+15), new Vector2(x+5, Top+5), 2.5f, Paper.Rust);
                }
                else if (mark == PlotMark.Event)
                {
                    lines.Post(x, Top + 4, Top + 17, Paper.Rust, 2);
                    lines.Rule(x, Top + 14, x + 10, Paper.Rust, 5);
                    lines.Rule(x, Top + 11, x + 6, Paper.Rust, 2);
                }
                float from = i == 0 ? Left - 14 : x - step / 2;
                float to = i == n - 1 ? Right + 14 : x + step / 2;
                notes[i] = note.ToString();
                Watch(i, from, 32, to - from, Top + 19 - 32);
            }
            // On a dense graph one printed date spans several data columns. The
            // entire date label must open its own close, even at its left or right edge.
            Axes(root, lines, scale, rows[0].Dates, X, (i, left, width) => Watch(i, left, 0, width, 32));
            // Prior first. The solid current line stays visible on exact overlaps.
            if (scale != null)
                for (int p = rows.Length - 1; p >= 0; p--)
                    for (int s = 0; s < names.Length; s++)
                        Trace(lines, rows[p].Values[s], scale, X, Colors[s], forecast || p > 0);
        }

        private static void Trace(PlotLines lines, decimal?[] values, ChartScale scale, Func<int, float> x,
            Color32 ink, bool dashed)
        {
            var points = new Vector2?[values.Length];
            for (int i = 0; i < values.Length; i++)
            {
                if (!values[i].HasValue) continue;
                var point = new Vector2(x(i), Bottom + scale.Position(values[i].Value) * (Top - Bottom));
                points[i] = point;
                if (i > 0 && points[i - 1].HasValue)
                    lines.Line(points[i - 1].Value, point, dashed ? 2.6f : 3, ink, dashed);
            }
            foreach (var point in points)
                if (point.HasValue) lines.Point(point.Value, ink, dashed);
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
            string[] names, bool forecast, bool margins, bool bars)
        {
            const int dates = 274;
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
                Label(root, names[s], x + 53, height - 16, slot - 59, TextAlignmentOptions.MidlineLeft, Colors[s]);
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
