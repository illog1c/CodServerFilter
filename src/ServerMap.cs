using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace CodServerFilter
{
    internal sealed class ServerMap : Control
    {
        private ServerLocation[] locations = new ServerLocation[0];
        private MapRegion region;
        private readonly Font markerFont = ScreenLayout.Typeface("Consolas", 10.5f, FontStyle.Bold);
        private ServerLocation hovered;
        private ServerLocation selected;
        private GraphicsPath land, borders;

        internal event Action<ServerLocation> SelectionRequested;

        internal void ShowRegion(MapRegion value, ServerLocation[] servers)
        {
            region = value;
            locations = servers;
            hovered = selected = null;
            Cursor = Cursors.Default;
            ClearGeometry();
            AccessibleName = value.Name + " server map";
            Invalidate();
        }

        internal ServerMap()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        internal ServerLocation Selected
        {
            get { return selected; }
            set { selected = value; Invalidate(); }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            var bounds = ClientRectangle;
            if (region == null || bounds.Width < 2 || bounds.Height < 2) return;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.SetClip(new Rectangle(1, 1, bounds.Width - 2, bounds.Height - 2));
            using (var sea = new LinearGradientBrush(bounds, Color.FromArgb(13, 23, 36),
                Color.FromArgb(20, 38, 56), LinearGradientMode.Vertical))
                g.FillRectangle(sea, bounds);

            var glowBounds = new RectangleF(-bounds.Width * 0.18f, bounds.Height * 0.18f,
                bounds.Width * 1.26f, bounds.Height * 1.32f);
            Glow(g, glowBounds, Color.FromArgb(110, 31, 98, 148));

            float scale = ScaleFactor;
            using (var grid = new Pen(Color.FromArgb(23, 126, 181, 219)))
            {
                for (float x = 20 * scale; x < bounds.Width; x += 34 * scale)
                    g.DrawLine(grid, x, 0, x, bounds.Height);
                for (float y = 16 * scale; y < bounds.Height; y += 34 * scale)
                    g.DrawLine(grid, 0, y, bounds.Width, y);
            }

            if (land == null)
            {
                land = BuildPath(region.Land, true);
                borders = BuildPath(region.Borders, false);
            }
            using (var fill = new SolidBrush(Color.FromArgb(98, 56, 97, 134)))
            using (var halo = new Pen(Color.FromArgb(35, 91, 177, 229), 3.3f * scale))
            using (var outline = new Pen(Color.FromArgb(205, 103, 163, 205), 1f * scale))
            {
                g.FillPath(fill, land);
                g.DrawPath(halo, land);
                g.DrawPath(outline, land);
                if (borders.PointCount > 0)
                    using (var stateLine = new Pen(Color.FromArgb(140, 101, 154, 189), .75f * scale))
                        g.DrawPath(stateLine, borders);
            }

            foreach (var location in locations)
                if (location != selected && location != hovered) DrawMarker(g, location, false);
            if (selected != null) DrawMarker(g, selected, true);
            if (hovered != null && hovered != selected) DrawMarker(g, hovered, false);
            if (hovered != null || selected != null) DrawTag(g, hovered ?? selected);

            g.ResetClip();
            using (var border = new Pen(Color.FromArgb(53, 89, 117)))
                g.DrawRectangle(border, 0, 0, bounds.Width - 1, bounds.Height - 1);
        }

        private void ClearGeometry()
        {
            if (land != null) { land.Dispose(); land = null; }
            if (borders != null) { borders.Dispose(); borders = null; }
        }

        protected override void OnResize(EventArgs e)
        {
            ClearGeometry();
            base.OnResize(e);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            var hit = FindLocation(e.Location);
            if (hit == hovered) return;
            hovered = hit;
            Cursor = hit == null ? Cursors.Default : Cursors.Hand;
            Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            hovered = null;
            Cursor = Cursors.Default;
            Invalidate();
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (e.Button != MouseButtons.Left) return;
            var location = FindLocation(e.Location);
            var handler = SelectionRequested;
            if (location != null && handler != null) handler(location);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                ClearGeometry();
                markerFont.Dispose();
            }
            base.Dispose(disposing);
        }

        private float ScaleFactor { get { return ClientSize.Width / 496f; } }

        private GraphicsPath BuildPath(float[][][] outlines, bool close)
        {
            var path = new GraphicsPath(FillMode.Winding);
            foreach (var polygon in outlines)
            {
                var screen = new PointF[polygon.Length];
                for (int i = 0; i < polygon.Length; i++) screen[i] = GetPosition(polygon[i]);
                path.StartFigure();
                if (close) path.AddPolygon(screen);
                else path.AddLines(screen);
            }
            return path;
        }

        private PointF GetPosition(float[] point)
        {
            return new PointF(point[0] * ClientSize.Width, point[1] * ClientSize.Height);
        }

        private ServerLocation FindLocation(Point point)
        {
            ServerLocation nearest = null;
            float radius = 13f * ScaleFactor;
            float distance = radius * radius;
            foreach (var location in locations)
            {
                var position = GetPosition(location.Point);
                float dx = position.X - point.X;
                float dy = position.Y - point.Y;
                float squared = dx * dx + dy * dy;
                if (squared >= distance) continue;
                nearest = location;
                distance = squared;
            }
            return nearest;
        }

        private void DrawMarker(Graphics g, ServerLocation location, bool isSelected)
        {
            var position = GetPosition(location.Point);
            float scale = ScaleFactor;
            bool emphasized = isSelected || location == hovered;
            float glow = (emphasized ? 22f : 15f) * scale;
            Glow(g, Around(position, glow), Color.FromArgb(emphasized ? 216 : 163, 58, 179, 255));
            if (emphasized)
            {
                using (var ring = new Pen(Color.FromArgb(122, 216, 255), 1f * scale))
                    g.DrawEllipse(ring, Around(position, 8.5f * scale));
            }
            using (var core = new SolidBrush(emphasized ? Color.FromArgb(209, 247, 255) : Color.FromArgb(104, 214, 255)))
                g.FillEllipse(core, Around(position, (emphasized ? 4.2f : 3.3f) * scale));
        }

        private void DrawTag(Graphics g, ServerLocation location)
        {
            var position = GetPosition(location.Point);
            var textSize = TextRenderer.MeasureText(g, location.Name, markerFont, new Size(0, 0), TextFormatFlags.NoPadding);
            float scale = ScaleFactor;
            int width = textSize.Width + (int)(18 * scale);
            int height = textSize.Height + (int)(8 * scale);
            int gap = (int)(15 * scale);
            int x = (int)position.X, y = (int)position.Y;
            var options = new[] {
                new Rectangle(x + gap, y - height / 2, width, height),
                new Rectangle(x - gap - width, y - height / 2, width, height),
                new Rectangle(x - width / 2, y + gap, width, height),
                new Rectangle(x - width / 2, y - height - gap, width, height)
            };
            var tag = options[0];
            int best = Int32.MaxValue;
            foreach (var option in options)
            {
                if (!ClientRectangle.Contains(option)) continue;
                int score = option.Left < 164 * scale && option.Top < 52 * scale ? 10 : 0;
                var margin = Rectangle.Inflate(option, gap / 2, gap / 2);
                foreach (var other in locations)
                    if (other != location && margin.Contains(Point.Round(GetPosition(other.Point)))) score++;
                if (score < best) { best = score; tag = option; }
            }
            using (var line = new Pen(Color.FromArgb(88, 161, 206)))
            using (var panel = new SolidBrush(Color.FromArgb(247, 13, 32, 52)))
            using (var edge = new Pen(Color.FromArgb(77, 142, 183)))
            {
                g.DrawLine(line, position.X, position.Y, Math.Max(tag.Left, Math.Min(tag.Right, x)),
                    Math.Max(tag.Top, Math.Min(tag.Bottom, y)));
                g.FillRectangle(panel, tag);
                g.DrawRectangle(edge, tag);
            }
            TextRenderer.DrawText(g, location.Name, markerFont, tag, Color.FromArgb(236, 248, 255),
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }

        private static RectangleF Around(PointF center, float radius)
        {
            return new RectangleF(center.X - radius, center.Y - radius, radius * 2, radius * 2);
        }

        private static void Glow(Graphics g, RectangleF bounds, Color center)
        {
            using (var path = new GraphicsPath())
            {
                path.AddEllipse(bounds);
                using (var brush = new PathGradientBrush(path))
                {
                    brush.CenterColor = center;
                    brush.SurroundColors = new[] { Color.FromArgb(0, center.R, center.G, center.B) };
                    g.FillPath(brush, path);
                }
            }
        }
    }
}
