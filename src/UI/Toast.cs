using System;
using System.Drawing;
using System.Windows.Forms;

namespace KeyFlow
{
    /// 다른 창(게임)을 쓰는 동안 화면 위쪽에 잠깐 뜨는 알림.
    /// 포커스를 뺏지 않고, 클릭은 아래 창으로 통과하고, 화면 캡처(이미지 찾기)에는 찍히지 않음.
    class Toast : Form
    {
        readonly Timer timer = new Timer();
        readonly Font font; readonly int pad;
        string text = ""; Color color;

        public Toast(Font font, int pad)
        {
            this.font = font; this.pad = pad;
            FormBorderStyle = FormBorderStyle.None; StartPosition = FormStartPosition.Manual; ShowInTaskbar = false;
            AutoScaleMode = AutoScaleMode.None; DoubleBuffered = true; BackColor = Color.FromArgb(24, 27, 33); Opacity = 0.94;
            timer.Tick += (s, e) => { timer.Stop(); Hide(); };
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= 0x08000000 | 0x80 | 0x20 | 0x8;   // NOACTIVATE | TOOLWINDOW | TRANSPARENT(클릭 통과) | TOPMOST
                return cp;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            try { Native.SetWindowDisplayAffinity(Handle, 0x11); } catch { }   // 화면 캡처에서 제외 (Windows 10 2004 이상)
        }

        public void Say(string msg, Color c, Rectangle screen, int ms)
        {
            text = msg; color = c;
            var sz = TextRenderer.MeasureText(msg, font);
            int w = Math.Min(sz.Width + pad * 2, screen.Width * 2 / 3), h = sz.Height + pad;
            Bounds = new Rectangle(screen.Left + (screen.Width - w) / 2, screen.Top + pad * 2, w, h);
            if (!Visible) Show();
            Invalidate();
            timer.Stop(); timer.Interval = ms; timer.Start();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            using (var b = new SolidBrush(color)) e.Graphics.FillRectangle(b, 0, 0, Math.Max(3, pad / 4), Height);
            TextRenderer.DrawText(e.Graphics, text, font, new Rectangle(pad, 0, Width - pad * 2, Height), color,
                TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) timer.Dispose();
            base.Dispose(disposing);
        }
    }
}
