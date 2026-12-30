// "Glass" appearance (iOS-like frosted glass look): translucent cool tint, fine frost grain, top sheen,
// crisp white edge highlight and a soft dark drop shadow instead of the old bright lavender glow.
// Glass.Enabled = false draws a simple flat translucent surface (no frost, no sheen) with the same neutral edge/shadow.
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace VoluHUD
{
    public static class Glass
    {
        public static bool Enabled = true; // set from settings (Glass=on|off)

        static volatile Bitmap grain = null;
        static readonly object grainLock = new object();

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

        // 96x96 noise tile with subtle white/black frost speckles (alpha 4..16); generated once and reused.
        static Bitmap Grain()
        {
            if (grain != null) return grain;
            lock (grainLock)
            {
                if (grain != null) return grain;
                Bitmap b = new Bitmap(96, 96, PixelFormat.Format32bppArgb);
                Random rnd = new Random(712367);
                for (int y = 0; y < 96; y++)
                {
                    for (int x = 0; x < 96; x++)
                    {
                        int v = rnd.Next(0, 100);
                        if (v < 40) b.SetPixel(x, y, Color.FromArgb(rnd.Next(4, 17), 255, 255, 255));
                        else if (v < 80) b.SetPixel(x, y, Color.FromArgb(rnd.Next(4, 13), 0, 0, 0));
                        else b.SetPixel(x, y, Color.Transparent);
                    }
                }
                grain = b;
                return grain;
            }
        }

        // Soft dark drop shadow around the surface (drawn in the window's outer coordinate space, before the content
        // offset). Replaces the old lavender halo so the HUD no longer looks luminous. The surface area itself is
        // excluded from the shadow, otherwise the stacked shadow layers would darken the translucent glass.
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
                int a = (int)(((Enabled ? 30.0 : 24.0) + (Enabled ? 12.0 : 8.0) * fx) * fall * fall);
                if (a <= 0) continue;
                using (GraphicsPath gp = Rounded(new RectangleF(rect.X - grow, rect.Y - grow + 1.5f, rect.Width + 2f * grow, rect.Height + 2f * grow), radius + grow))
                using (SolidBrush gb = new SolidBrush(Color.FromArgb(Math.Min(255, a), 0, 0, 0)))
                    g.FillPath(gb, gp);
            }
            g.Restore(state);
        }

        // Fills the rounded surface and draws its edge. "compact" = media card / volume bar (more translucent),
        // false = settings panel (slightly denser so the controls stay readable).
        // Coordinates are the surface's own logical pixels (card: 0..CardW after the Pad translate).
        public static void FillSurface(Graphics g, RectangleF rect, float radius, double hoverFx, bool compact)
        {
            double fx = hoverFx < 0 ? 0 : (hoverFx > 1 ? 1 : hoverFx);
            using (GraphicsPath path = Rounded(rect, radius))
            {
                if (Enabled)
                {
                    int aTop = compact ? 212 : 226;
                    int aBot = compact ? 194 : 212;
                    using (LinearGradientBrush bg = new LinearGradientBrush(
                        new RectangleF(rect.X, rect.Y - 1f, rect.Width, rect.Height + 2f),
                        Color.FromArgb(aTop, 27, 29, 41), Color.FromArgb(aBot, 35, 30, 50), 90f))
                        g.FillPath(bg, path);

                    // frost grain (tiled, very low alpha)
                    using (TextureBrush tb = new TextureBrush(Grain(), WrapMode.Tile))
                    {
                        tb.TranslateTransform((float)Math.Round(rect.X), (float)Math.Round(rect.Y));
                        g.FillPath(tb, path);
                    }

                    // specular sheen from the top (slightly stronger on hover)
                    int sa = (int)(30 + 14 * fx);
                    using (LinearGradientBrush sheen = new LinearGradientBrush(
                        new RectangleF(rect.X, rect.Y, rect.Width, Math.Max(8f, rect.Height * 0.55f)),
                        Color.FromArgb(sa, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), 90f))
                        g.FillPath(sheen, path);

                    // crisp neutral glass edge + brighter inner highlight along the top edge
                    int ba = Math.Min(255, (int)(52 + 42 * fx));
                    using (Pen pen = new Pen(Color.FromArgb(ba, 255, 255, 255), 1f)) g.DrawPath(pen, path);
                    RectangleF ir = new RectangleF(rect.X + 1f, rect.Y + 1f, rect.Width - 2f, rect.Height - 2f);
                    using (GraphicsPath ip = Rounded(ir, Math.Max(0f, radius - 1f)))
                    using (LinearGradientBrush lb = new LinearGradientBrush(
                        new RectangleF(rect.X, rect.Y, rect.Width, Math.Max(8f, rect.Height)),
                        Color.FromArgb(84, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), 90f))
                    using (Pen pen = new Pen(lb, 1f))
                        g.DrawPath(pen, ip);
                }
                else
                {
                    // plain translucent surface: flat dark fill (same base translucency as glass), no frost/sheen
                    using (SolidBrush bg = new SolidBrush(Color.FromArgb(compact ? 212 : 226, 34, 34, 39)))
                        g.FillPath(bg, path);
                    using (Pen pen = new Pen(Color.FromArgb(Math.Min(255, (int)(36 + 30 * fx)), 255, 255, 255), 1f))
                        g.DrawPath(pen, path);
                }
            }
        }

        // Subtle white-ish translucent control fill (hover buttons, option pills, tracks) for the glass look;
        // in plain mode returns the original flat dark gray (same gray value for R/G/B).
        public static Color Tint(int alphaGlass, int grayPlain)
        {
            return Enabled ? Color.FromArgb(alphaGlass, 255, 255, 255) : Color.FromArgb(grayPlain, grayPlain, grayPlain);
        }
    }
}
