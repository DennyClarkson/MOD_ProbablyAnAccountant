using TMPro;
using UnityEngine;
using static ProbablyAccountant.L;

namespace ProbablyAccountant
{
    internal static partial class Plot
    {
        // With a single observation there is no line to draw. Keep the same
        // dated reading table and use one shared zero axis for all metrics.
        private static void Bar(PlotLines lines, float a, float b, float y, float height, Color32 ink, bool prior)
        {
            float lo = Mathf.Min(a, b), hi = Mathf.Max(a, b);
            if (hi - lo < 2)
            {
                // A real zero remains selectable and visually distinct from
                // a gap. The printed amount is authoritative at subpixel sizes.
                lines.Point(new Vector2(b, y), ink, prior);
                return;
            }
            if (!prior)
            {
                lines.Rule(lo, y, hi, ink, height);
                return;
            }
            float inset = height / 2 - 1.5f;
            lines.Rule(lo, y - inset, hi, ink, 3);
            lines.Rule(lo, y + inset, hi, ink, 3);
            lines.Post(lo, y - inset, y + inset, ink, 3);
            lines.Post(hi, y - inset, y + inset, ink, 3);
        }

        private static void Bars(RectTransform root, PlotLines lines, ChartScale scale, PlotRow[] rows, string[] names)
        {
            const float left = 218, right = Width - 58, start = 266;
            bool pair = rows.Length == 2;
            lines.Rule(1, 1, Width - 1, Edge, 2);
            if (scale == null)
            {
                // In particular, no turnover or margin without the required
                // sales data. Do not paint a row of apparent zeroes.
                Label(root, T("chartNoValue"), 14, 201, Width - 28, TextAlignmentOptions.Center, Paper.Ink);
                for (int p = 0; p < rows.Length; p++)
                {
                    var row = rows[p];
                    float y = 155 - p * 47;
                    string note = row.Notes[0];
                    string reason = row.Unavailable ?? T("chartNoValue");
                    string date = p == 0 ? row.Dates[0] : T("chartPrior", row.Dates[0]);
                    Label(root, date, 31, y, 220, TextAlignmentOptions.MidlineLeft, Paper.Sea);
                    Label(root, reason, 261, y, Width - 284, TextAlignmentOptions.MidlineLeft, Paper.Ink);
                    var link = Hit(root, 16, y - 21, Width - 32, 42, row.Open[0]);
                    link.gameObject.AddComponent<CustomUITooltipTrigger>().tooltipText = note ?? reason;
                }
                return;
            }

            float X(decimal value) => left + (right - left) * scale.Position(value);
            float zero = X(0);
            int ticks = scale.Labels.Length;
            float step = (right - left) / (ticks - 1);
            float width = Mathf.Min(step - 3, 115);
            for (int i = 0; i < ticks; i++)
            {
                float x = left + step * i;
                bool origin = scale.Labels[i] == "0";
                lines.Post(x, Bottom - 4, start, origin ? Edge : Grid, origin ? 2.5f : 1.5f);
                Label(root, scale.Labels[i], x - width / 2, 18, width, TextAlignmentOptions.Center, Paper.Ink, true);
            }
            lines.Rule(left, Bottom, right, Edge, 1.5f);
            float band = (start - Bottom) / names.Length;
            float pitch = Mathf.Min(pair ? 55 : 65, band / rows.Length);
            float thickness = Mathf.Min(38, pitch * .62f);
            for (int s = 0; s < names.Length; s++)
            {
                float center = start - (s + .5f) * band;
                if (s > 0) lines.Rule(5, start - s * band, Width - 5, Grid, 1.5f);
                Label(root, names[s], 12, center, left - 26, TextAlignmentOptions.MidlineLeft, Colors[s]);
                for (int p = 0; p < rows.Length; p++)
                {
                    var row = rows[p];
                    var value = row.Values[s][0];
                    float y = pair ? center + (p == 0 ? .5f : -.5f) * pitch : center;
                    if (value.HasValue) Bar(lines, zero, X(value.Value), y, thickness, Colors[s], p != 0);
                    string date = p == 0 ? row.Dates[0] : T("chartPrior", row.Dates[0]);
                    string note = row.Notes[0];
                    var hit = Hit(root, left - 12, y - pitch / 2, right - left + 24, pitch, row.Open[0]);
                    hit.gameObject.AddComponent<CustomUITooltipTrigger>().tooltipText =
                        date + " · " + names[s] + "  " + Number(value) + (string.IsNullOrEmpty(note) ? "" : "\n" + note);
                }
            }
        }
    }
}
