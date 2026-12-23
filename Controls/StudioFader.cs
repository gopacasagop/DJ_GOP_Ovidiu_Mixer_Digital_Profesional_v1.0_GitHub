using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace DJGopMixer.Controls
{
    /// <summary>
    /// Custom vertical linear mixer fader with metallic studio cap and dB ticks.
    /// </summary>
    public class StudioFader : Control
    {
        private float _value = 1.0f; // 0..1
        private bool _dragging;
        public event EventHandler<float>? ValueChanged;
        public Color AccentColor { get; set; } = Color.FromArgb(34, 211, 238);

        public float Value
        {
            get => _value;
            set
            {
                float clamped = Math.Clamp(value, 0f, 1f);
                if (Math.Abs(clamped - _value) > 0.0005f)
                {
                    _value = clamped;
                    Invalidate();
                }
            }
        }

        public StudioFader()
        {
            DoubleBuffered = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
            Width = 38;
            Height = 160;
            Cursor = Cursors.Hand;
        }

        private float YToValue(int y)
        {
            int capH = 22;
            int top = capH / 2 + 4;
            int bottom = Height - capH / 2 - 14;
            int span = Math.Max(1, bottom - top);
            return Math.Clamp(1f - (y - top) / (float)span, 0f, 1f);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (!Enabled) return;
            if (e.Button == MouseButtons.Left)
            {
                _dragging = true;
                SetFromUser(YToValue(e.Y));
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_dragging && Enabled)
            {
                SetFromUser(YToValue(e.Y));
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            _dragging = false;
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (!Enabled) return;
            float delta = e.Delta > 0 ? 0.03f : -0.03f;
            SetFromUser(_value + delta);
        }

        protected override void OnDoubleClick(EventArgs e)
        {
            base.OnDoubleClick(e);
            if (!Enabled) return;
            SetFromUser(1.0f);
        }

        private void SetFromUser(float v)
        {
            v = Math.Clamp(v, 0f, 1f);
            if (Math.Abs(v - _value) > 0.0005f)
            {
                _value = v;
                Invalidate();
                ValueChanged?.Invoke(this, _value);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Parent?.BackColor ?? Color.FromArgb(18, 24, 38));

            int capH = 22;
            int capW = 28;
            int top = capH / 2 + 4;
            int bottom = Height - capH / 2 - 14;
            int span = Math.Max(1, bottom - top);
            int cx = Width / 2;

            // Tick marks
            using var tickPen = new Pen(Color.FromArgb(65, 82, 108), 1);
            for (int i = 0; i <= 10; i++)
            {
                int ty = top + (int)(span * (i / 10f));
                int len = (i % 2 == 0) ? 7 : 4;
                g.DrawLine(tickPen, cx - 5 - len, ty, cx - 5, ty);
                g.DrawLine(tickPen, cx + 5, ty, cx + 5 + len, ty);
            }

            // Slot groove
            var slotRect = new Rectangle(cx - 3, top - 2, 6, span + 4);
            using var slotBrush = new SolidBrush(Color.FromArgb(6, 9, 15));
            g.FillRectangle(slotBrush, slotRect);
            using var slotBorder = new Pen(Color.FromArgb(40, 52, 72));
            g.DrawRectangle(slotBorder, slotRect);

            // Active fill from bottom
            int capY = top + (int)(span * (1f - _value));
            if (Enabled && _value > 0.01f)
            {
                using var fillBrush = new SolidBrush(Color.FromArgb(160, AccentColor));
                g.FillRectangle(fillBrush, cx - 2, capY, 4, bottom - capY + 1);
            }

            // Fader cap
            var capRect = new Rectangle(cx - capW / 2, capY - capH / 2, capW, capH);
            using var capGrad = new LinearGradientBrush(
                capRect,
                Enabled ? Color.FromArgb(100, 116, 139) : Color.FromArgb(45, 55, 72),
                Enabled ? Color.FromArgb(30, 41, 59) : Color.FromArgb(20, 26, 36),
                LinearGradientMode.Vertical);
            g.FillRectangle(capGrad, capRect);
            using var capPen = new Pen(Enabled ? Color.FromArgb(148, 163, 184) : Color.FromArgb(55, 65, 81));
            g.DrawRectangle(capPen, capRect);

            // Center line on cap
            using var linePen = new Pen(Enabled ? AccentColor : Color.FromArgb(75, 85, 99), 2);
            g.DrawLine(linePen, capRect.Left + 3, capY, capRect.Right - 3, capY);
        }
    }
}
