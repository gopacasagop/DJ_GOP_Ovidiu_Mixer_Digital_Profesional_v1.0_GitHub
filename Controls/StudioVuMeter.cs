using System;
using System.Drawing;
using System.Windows.Forms;

namespace DJGopMixer.Controls
{
    /// <summary>
    /// Vertical Studio VU-Meter bar with exact color bands:
    /// Bottom 60% Green, 20% Yellow, 10% Orange, 10% Red + Peak Hold.
    /// </summary>
    public class StudioVuMeter : Control
    {
        private float _level;
        private float _peak;
        private int _peakHoldTicks;
        public string ChannelLabel { get; set; } = "L";

        private const int SegmentCount = 30;
        private static readonly Color ColGreen = Color.FromArgb(34, 197, 94);
        private static readonly Color ColYellow = Color.FromArgb(234, 179, 8);
        private static readonly Color ColOrange = Color.FromArgb(249, 115, 22);
        private static readonly Color ColRed = Color.FromArgb(239, 68, 68);

        private static readonly Color ColGreenOff = Color.FromArgb(14, 42, 24);
        private static readonly Color ColYellowOff = Color.FromArgb(46, 38, 10);
        private static readonly Color ColOrangeOff = Color.FromArgb(50, 26, 10);
        private static readonly Color ColRedOff = Color.FromArgb(52, 16, 16);

        public StudioVuMeter()
        {
            DoubleBuffered = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
            Width = 14;
            Height = 160;
            BackColor = Color.FromArgb(10, 14, 22);
        }

        public void SetLevel(float value)
        {
            value = Math.Clamp(value, 0f, 1f);
            // Smooth falloff
            if (value >= _level)
                _level = value;
            else
                _level = Math.Max(value, _level - 0.045f);

            if (_level >= _peak)
            {
                _peak = _level;
                _peakHoldTicks = 18;
            }
            else if (_peakHoldTicks > 0)
            {
                _peakHoldTicks--;
            }
            else
            {
                _peak = Math.Max(0f, _peak - 0.025f);
            }

            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Color.FromArgb(8, 11, 18));

            using var borderPen = new Pen(Color.FromArgb(35, 48, 68));
            g.DrawRectangle(borderPen, 0, 0, Width - 1, Height - 1);

            int padTop = 3;
            int padBottom = 14;
            int availH = Math.Max(10, Height - padTop - padBottom);
            int gap = 1;
            float segH = Math.Max(1f, (availH - (SegmentCount - 1) * gap) / (float)SegmentCount);

            int peakIdx = (int)Math.Floor(_peak * SegmentCount) - 1;

            for (int i = 0; i < SegmentCount; i++)
            {
                float ratio = (i + 1) / (float)SegmentCount; // 0 (bottom) to 1 (top)
                bool lit = ratio <= _level + 0.001f;
                bool isPeak = (_peak > 0.02f && i == peakIdx);

                Color cOn, cOff;
                if (ratio <= 0.60f) { cOn = ColGreen; cOff = ColGreenOff; }
                else if (ratio <= 0.80f) { cOn = ColYellow; cOff = ColYellowOff; }
                else if (ratio <= 0.90f) { cOn = ColOrange; cOff = ColOrangeOff; }
                else { cOn = ColRed; cOff = ColRedOff; }

                float y = padTop + availH - (i + 1) * segH - i * gap;
                using var brush = new SolidBrush(isPeak ? Color.White : (lit ? cOn : cOff));
                g.FillRectangle(brush, 2, y, Width - 4, segH);
            }

            // Channel label (L / R)
            using var font = new Font("Segoe UI", 6.5f, FontStyle.Bold);
            using var txtBrush = new SolidBrush(Color.FromArgb(148, 163, 184));
            var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            g.DrawString(ChannelLabel, font, txtBrush, new RectangleF(0, Height - 13, Width, 12), sf);
        }
    }
}
