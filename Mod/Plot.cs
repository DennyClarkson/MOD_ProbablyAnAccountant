using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ProbablyAccountant
{
    // The graph is one masked UI mesh. Only the date columns receive pointer events.
    internal sealed class PlotLines : MaskableGraphic
    {
        private readonly List<(Vector2 a, Vector2 b, float width, Color32 color)> lines =
            new List<(Vector2, Vector2, float, Color32)>();

        internal void Line(Vector2 a, Vector2 b, float width, Color32 ink, bool dashed = false)
        {
            if (!dashed) { lines.Add((a, b, width, ink)); return; }
            Vector2 direction = (b - a).normalized;
            float length = (b - a).magnitude;
            for (float i = 0; i < length; i += 13)
                lines.Add((a + direction * i, a + direction * Mathf.Min(i + 8, length), width, ink));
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

    internal static class Plot
    {
        private const int Width = 850, Height = 300;
        private const float Left = 92, Right = 792, Bottom = 38;
        private static readonly Color32 Paper = new Color32(246, 237, 212, 255);
        private static readonly Color32 Ink = new Color32(55, 46, 45, 255);
        private static readonly Color32 Grid = new Color32(199, 186, 159, 255);
        private static readonly Color32 Flag = new Color32(154, 68, 24, 235);
        private static readonly Color32[] Colors =
        {
            new Color32(14, 104, 102, 255), new Color32(168, 58, 41, 255),
            new Color32(57, 70, 145, 255), new Color32(143, 93, 0, 255),
            new Color32(120, 55, 116, 255), new Color32(71, 104, 27, 255)
        };

        // Fixed page footprint in the reader. The caller passes aligned, localized series.
        public static void Draw(CustomUIBuilder b, string[] dates, string[] names, decimal?[][] values,
            bool[] forecast, string[] markers, Action<int> onClick)
        {
            var root = Node(b.CurrentContainer, "CSA.Chart", 0, 0, Width, Height);
            var size = root.gameObject.AddComponent<LayoutElement>();
            size.minWidth = size.preferredWidth = Width;
            size.minHeight = size.preferredHeight = Height;
            root.gameObject.AddComponent<Image>().color = Paper;
            var layer = Node(root, "Lines", 0, 0, Width, Height);
            layer.pivot = Vector2.zero;
            layer.anchoredPosition = Vector2.zero;
            var lines = layer.gameObject.AddComponent<PlotLines>();
            lines.raycastTarget = false;
            int n = dates.Length;
            int series = names.Length;
            float top = series > 3 ? 226 : 249;
            float X(int i) => n <= 1 ? (Left + Right) / 2 : Left + (Right - Left) * i / (n - 1);
            bool Has(int s, int i) => s < values.Length && values[s] != null && i < values[s].Length && values[s][i].HasValue;
            bool Predicted(int s) => forecast != null && s < forecast.Length && forecast[s];
            double low = double.PositiveInfinity, high = double.NegativeInfinity;
            for (int s = 0; s < series; s++)
            {
                float slot = (Width - 20f) / Math.Min(series, 3);
                float x = 15 + slot * (s % 3), y = Height - 18 - 23 * (s / 3);
                lines.Line(new Vector2(x, y), new Vector2(x + 32, y), 3, Colors[s % Colors.Length], Predicted(s));
                Label(root, names[s], x + 39, y - 11, slot - 46, 22, TextAlignmentOptions.MidlineLeft);
                for (int i = 0; i < n; i++)
                {
                    if (!Has(s, i)) continue;
                    double v = (double)values[s][i].Value;
                    low = Math.Min(low, v);
                    high = Math.Max(high, v);
                }
            }
            bool empty = double.IsInfinity(low);
            if (empty)
            {
                Label(root, L.T("none"), Left, (top + Bottom) / 2 - 12, Right - Left, 24, TextAlignmentOptions.Center);
            }
            else
            {
                if (low == high)
                {
                    double margin = low == 0 ? 1 : Math.Abs(low) * .1;
                    low -= margin;
                    high += margin;
                }
                double step = TickStep((high - low) / 4);
                low = Math.Floor(low / step) * step;
                high = Math.Ceiling(high / step) * step;
                int intervals = (int)Math.Round((high - low) / step);
                for (int tick = 0; tick <= intervals; tick++)
                {
                    double v = low + step * tick;
                    bool zero = Math.Abs(v) < step * .0001;
                    float y = Bottom + tick * (top - Bottom) / intervals;
                    lines.Line(new Vector2(Left, y), new Vector2(Right, y), zero ? 1.6f : 1, zero ? Ink : Grid);
                    Label(root, zero ? "0" : v.ToString("G6", CultureInfo.InvariantCulture),
                        2, y - 10, Left - 10, 20, TextAlignmentOptions.MidlineRight);
                }
            }
            lines.Line(new Vector2(Left, Bottom), new Vector2(Left, top), 1, Ink);
            lines.Line(new Vector2(Left, Bottom), new Vector2(Right, Bottom), 1, Ink);
            int labels = Math.Min(7, n);
            for (int k = 0; k < labels; k++)
            {
                int i = labels == 1 ? 0 : Mathf.RoundToInt(k * (n - 1f) / (labels - 1));
                float x = X(i);
                lines.Line(new Vector2(x, Bottom), new Vector2(x, Bottom - 5), 1, Ink);
                Label(root, dates[i], x - 52, 5, 104, 24, TextAlignmentOptions.Center);
            }
            for (int i = 0; i < n; i++)
            {
                string marker = markers != null && i < markers.Length ? markers[i] : null;
                var tip = new StringBuilder(dates[i]);
                bool active = !string.IsNullOrWhiteSpace(marker);
                float x = X(i);
                if (active)
                {
                    lines.Line(new Vector2(x, Bottom), new Vector2(x, top + 4), 1, Flag, true);
                    lines.Line(new Vector2(x, top + 4), new Vector2(x + 9, top + 4), 6, Flag);
                    tip.AppendLine().Append(marker);
                }
                for (int s = 0; s < series; s++)
                {
                    if (!Has(s, i)) continue;
                    active = true;
                    tip.AppendLine().Append(names[s]).Append("  ")
                        .Append(values[s][i].Value.ToString("G29", CultureInfo.InvariantCulture));
                }
                if (!active) continue;
                float step = n == 1 ? 32 : (Right - Left) / (n - 1);
                float from = i == 0 ? x - 12 : x - step / 2;
                float until = i == n - 1 ? x + 12 : x + step / 2;
                AddHitArea(root, i, from, until - from, top + 10, tip.ToString(), onClick);
            }
            if (empty) return;
            for (int s = 0; s < series; s++)
            {
                Color32 ink = Colors[s % Colors.Length];
                Vector2? previous = null;
                for (int i = 0; i < n; i++)
                {
                    // Preserve gaps. Never bridge missing periods or turn them into a zero.
                    if (!Has(s, i)) { previous = null; continue; }
                    float fraction = (float)(((double)values[s][i].Value - low) / (high - low));
                    var point = new Vector2(X(i), Bottom + fraction * (top - Bottom));
                    if (previous.HasValue) lines.Line(previous.Value, point, 2.4f, ink, Predicted(s));
                    var radius = Predicted(s) ? new Vector2(2.6f, 2.6f) : new Vector2(3.5f, 0);
                    lines.Line(point - radius, point + radius, 7, ink);
                    previous = point;
                }
            }
        }

        private static double TickStep(double raw)
        {
            double power = Math.Pow(10, Math.Floor(Math.Log10(raw)));
            double ratio = raw / power;
            return power * (ratio <= 1 ? 1 : ratio <= 2 ? 2 : ratio <= 2.5 ? 2.5 : ratio <= 5 ? 5 : 10);
        }

        private static void AddHitArea(RectTransform parent, int index, float left, float width, float height,
            string tooltip, Action<int> onClick)
        {
            var node = Node(parent, "Date", left, 0, width, height);
            var image = node.gameObject.AddComponent<Image>();
            image.color = new Color32(26, 88, 88, 50);
            var button = node.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            var colors = button.colors;
            colors.normalColor = colors.selectedColor = new Color32(255, 255, 255, 3);
            colors.highlightedColor = new Color32(255, 255, 255, 128);
            colors.pressedColor = Color.white;
            colors.fadeDuration = 0;
            button.colors = colors;
            node.gameObject.AddComponent<CustomUITooltipTrigger>().tooltipText = tooltip;
            button.onClick.AddListener(() => onClick?.Invoke(index));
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

        private static void Label(RectTransform parent, string value, float x, float y, float w, float h, TextAlignmentOptions align)
        {
            var label = Node(parent, "Label", x, y, w, h).gameObject.AddComponent<TextMeshProUGUI>();
            var sample = CustomUIManager.Instance.labelPrefab?.GetComponentInChildren<TextMeshProUGUI>(true);
            if (sample) label.font = sample.font;
            label.richText = false;
            label.color = Ink;
            label.alignment = align;
            label.raycastTarget = false;
            label.enableAutoSizing = true;
            label.fontSizeMax = 17;
            label.fontSizeMin = 11;
            ScriptFontSwap.Apply(label, value);
        }
    }
}
