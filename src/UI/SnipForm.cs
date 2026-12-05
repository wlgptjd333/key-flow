using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace KeyFlow
{
    class SnipForm : Form
    {
        public Bitmap Shot;
        public Rectangle Sel;     // 화면 전체 기준 픽셀 좌표 (가상 화면 원점 기준)
        public Rectangle Virtual;
        Point start; bool dragging;
        readonly Color accent; readonly Font font;

        public SnipForm(Color accent, Font font)
        {
            this.accent = accent; this.font = font;
            Virtual = SystemInformation.VirtualScreen;
            Shot = new Bitmap(Virtual.Width, Virtual.Height, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(Shot)) g.CopyFromScreen(Virtual.Left, Virtual.Top, 0, 0, Virtual.Size, CopyPixelOperation.SourceCopy);
            FormBorderStyle = FormBorderStyle.None; StartPosition = FormStartPosition.Manual; Bounds = Virtual;
            TopMost = true; ShowInTaskbar = false; DoubleBuffered = true; Cursor = Cursors.Cross; KeyPreview = true;
            AutoScaleMode = AutoScaleMode.None;
            KeyDown += (s, e) => { if (e.KeyCode == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); } };
            MouseDown += (s, e) => { if (e.Button == MouseButtons.Left) { dragging = true; start = e.Location; Sel = Rectangle.Empty; Invalidate(); } else { DialogResult = DialogResult.Cancel; Close(); } };
            MouseMove += (s, e) =>
            {
                if (!dragging) return;
                Sel = Rectangle.FromLTRB(Math.Min(start.X, e.X), Math.Min(start.Y, e.Y), Math.Max(start.X, e.X), Math.Max(start.Y, e.Y));
                Invalidate();
            };
            MouseUp += (s, e) =>
            {
                if (!dragging) return;
                dragging = false;
                if (Sel.Width >= 4 && Sel.Height >= 4) { DialogResult = DialogResult.OK; Close(); }
            };
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.DrawImage(Shot, 0, 0);
            using (var dim = new SolidBrush(Color.FromArgb(130, 0, 0, 0)))
            {
                using (var region = new Region(new Rectangle(0, 0, Width, Height)))
                {
                    if (Sel.Width > 0) region.Exclude(Sel);
                    g.FillRegion(dim, region);
                }
            }
            if (Sel.Width > 0)
            {
                using (var pen = new Pen(accent, 2)) g.DrawRectangle(pen, Sel);
                string size = Sel.Width + " × " + Sel.Height;
                TextRenderer.DrawText(g, size, font, new Point(Sel.Left, Math.Max(0, Sel.Top - font.Height - 6)), Color.White);
            }
            string hint = "찾을 부분을 드래그해서 선택하세요  ·  Esc / 오른쪽 클릭 = 취소";
            var sz = TextRenderer.MeasureText(hint, font);
            Native.POINT cur; Native.GetCursorPos(out cur);
            var scr = Screen.FromPoint(new Point(cur.X, cur.Y)).Bounds;
            var box = new Rectangle(scr.Left - Virtual.Left + (scr.Width - sz.Width) / 2 - 16, scr.Top - Virtual.Top + 24, sz.Width + 32, sz.Height + 16);
            using (var b = new SolidBrush(Color.FromArgb(230, 24, 27, 33))) g.FillRectangle(b, box);
            TextRenderer.DrawText(g, hint, font, new Point(box.Left + 16, box.Top + 8), Color.White);
        }

        public Bitmap Crop()
        {
            var bmp = new Bitmap(Sel.Width, Sel.Height, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bmp)) g.DrawImage(Shot, new Rectangle(0, 0, Sel.Width, Sel.Height), Sel, GraphicsUnit.Pixel);
            return bmp;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && Shot != null) { Shot.Dispose(); Shot = null; }
            base.Dispose(disposing);
        }
    }

}
