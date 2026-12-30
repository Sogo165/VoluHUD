// Shared surface painting helpers: rounded paths, classic flat translucent dark surface and
// a soft dark drop shadow around the media card and volume bar.
using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace VoluHUD
{
    public static class Surface
    {
        public static GraphicsPath Rounded(RectangleF r, float radius)
        {
            float d = radius * 2f;
            GraphicsPath p = new GraphicsPath();
            if (d <= 0) { p.AddRectangle(r); return p; }
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        // Soft dark drop shadow around the surface (drawn in the window's outer coordinate space, before the content
        // offset). The surface area itself is excluded from the shadow, otherwise the stacked shadow layers would
        // darken the translucent surface.
        public static void PaintShadow(Graphics g, RectangleF rect, float radius, double hoverFx)
        {
            double fx = hoverFx < 0 ? 0 : (hoverFx > 1 ? 1 : hoverFx);
            GraphicsState state = g.Save();
            using (GraphicsPath hole = Rounded(new RectangleF(rect.X + 0.5f, rect.Y + 0.5f, rect.Width - 1f, rect.Height - 1f), radius))
                g.SetClip(hole, CombineMode.Exclude);
            int layers = 8;
            for (int i = layers; i >= 1; i--)
            {
                float grow = i * 1.0f;
                double fall = 1.0 - i / (layers + 1.0);
                int a = (int)((24.0 + 8.0 * fx) * fall * fall);
                if (a <= 0) continue;
                using (GraphicsPath gp = Rounded(new RectangleF(rect.X - grow, rect.Y - grow + 1.5f, rect.Width + 2f * grow, rect.Height + 2f * grow), radius + grow))
                using (SolidBrush gb = new SolidBrush(Color.FromArgb(Math.Min(255, a), 0, 0, 0)))
                    g.FillPath(gb, gp);
            }
            g.Restore(state);
        }

        // Fills the rounded surface and draws its edge. "compact" = media card / volume bar (more translucent),
        // false = Settings, About and dialog windows (slightly denser so the controls stay readable).
        // Coordinates are the surface's own logical pixels (card: 0..CardW after the Pad translate).
        public static void FillSurface(Graphics g, RectangleF rect, float radius, double hoverFx, bool compact)
        {
            double fx = hoverFx < 0 ? 0 : (hoverFx > 1 ? 1 : hoverFx);
            using (GraphicsPath path = Rounded(rect, radius))
            {
                // classic flat translucent dark surface
                using (SolidBrush bg = new SolidBrush(Color.FromArgb(compact ? 212 : 226, 34, 34, 39)))
                    g.FillPath(bg, path);
                using (Pen pen = new Pen(Color.FromArgb(Math.Min(255, (int)(36 + 30 * fx)), 255, 255, 255), 1f))
                    g.DrawPath(pen, path);
            }
        }

        // Neutral gray for controls, tracks, dividers and hover fills.
        public static Color Gray(int v)
        {
            return Color.FromArgb(v, v, v);
        }
    }
}
