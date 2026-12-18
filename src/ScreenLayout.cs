using System;
using System.Drawing;
using System.Windows.Forms;

namespace CodServerFilter
{
    // The executable is system-DPI aware. Apply a single scale to pixel bounds,
    // fonts and custom drawing, including on screens with a short working area.
    internal static class ScreenLayout
    {
        internal const int Width = 764;
        internal const int Height = 516;
        internal static readonly float Factor = ReadScale();

        private static float ReadScale()
        {
            using (var desktop = Graphics.FromHwnd(IntPtr.Zero))
                return Fit(desktop.DpiX, Screen.FromPoint(Cursor.Position).WorkingArea.Size);
        }

        internal static float Fit(float dpi, Size area)
        {
            float available = Math.Min((area.Width - 20f) / Width, (area.Height - 20f) / Height);
            return Math.Max(0.5f, Math.Min(dpi / 96f, available));
        }

        internal static Font Typeface(string face, float points, FontStyle style = FontStyle.Regular)
        {
            return new Font(face, points * 96f / 72f * Factor, style, GraphicsUnit.Pixel);
        }

        internal static void Finish(Form form)
        {
            if (Factor != 1f) form.Scale(new SizeF(Factor, Factor));
            form.ResumeLayout(true);
        }
    }
}
