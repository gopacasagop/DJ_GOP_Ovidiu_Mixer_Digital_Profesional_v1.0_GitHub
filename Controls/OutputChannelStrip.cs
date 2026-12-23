using System;
using System.Drawing;
using System.Windows.Forms;
using DJGopMixer.Audio;
using DJGopMixer.Forms;
using DJGopMixer.Models;

namespace DJGopMixer.Controls
{
    public class OutputChannelStrip : Panel
    {
        private readonly AudioEngine _engine;
        public AudioDeviceInfo Device { get; }
        private readonly OutputCardSettings _cfg;

        private readonly StudioVuMeter _vuL;
        private readonly StudioVuMeter _vuR;
        private readonly StudioFader _fader;
        private readonly Label _lblVol;
        private readonly Button _btnMute;
        private readonly Button _btnEqToggle;
        private readonly Button _btnDuckToggle;
        private readonly ComboBox _cmbDuckPct;
        private readonly Button _btnApps;
        private readonly Panel _statusLed;

        public OutputChannelStrip(AudioEngine engine, AudioDeviceInfo device, int index)
        {
            _engine = engine;
            Device = device;
            _cfg = engine.Settings.GetOrCreateOutput(device.Id);

            Width = 128;
            Height = 355;
            Margin = new Padding(4);
            BackColor = device.IsActive ? Color.FromArgb(20, 27, 42) : Color.FromArgb(14, 17, 24);
            BorderStyle = BorderStyle.FixedSingle;

            // Header bar
            var header = new Panel
            {
                Dock = DockStyle.Top,
                Height = 42,
                BackColor = device.IsActive ? Color.FromArgb(12, 17, 28) : Color.FromArgb(18, 20, 26)
            };

            _statusLed = new Panel
            {
                Size = new Size(8, 8),
                Location = new Point(6, 6),
                BackColor = device.IsActive ? Color.FromArgb(34, 197, 94) : Color.FromArgb(100, 116, 139)
            };

            var lblIdx = new Label
            {
                Text = $"OUT {index + 1}" + (device.IsActive ? "" : " (INACTIV)"),
                Location = new Point(18, 3),
                Size = new Size(102, 14),
                Font = new Font("Consolas", 7f, FontStyle.Bold),
                ForeColor = device.IsActive ? Color.FromArgb(56, 189, 248) : Color.FromArgb(148, 163, 184)
            };

            var lblName = new Label
            {
                Text = device.Name,
                Location = new Point(4, 17),
                Size = new Size(118, 22),
                Font = new Font("Segoe UI", 7.2f, FontStyle.Bold),
                ForeColor = device.IsActive ? Color.White : Color.FromArgb(100, 116, 139),
                AutoEllipsis = true
            };
            var tt = new ToolTip();
            tt.SetToolTip(lblName, device.Name);

            header.Controls.Add(_statusLed);
            header.Controls.Add(lblIdx);
            header.Controls.Add(lblName);
            Controls.Add(header);

            // EQ row
            _btnEqToggle = MakeSmallBtn(_cfg.EqEnabled ? "EQ: ON" : "EQ: OFF", 6, 48, 72, 22);
            StyleEqBtn();
            _btnEqToggle.Enabled = device.IsActive;
            _btnEqToggle.Click += (s, e) =>
            {
                _cfg.EqEnabled = !_cfg.EqEnabled;
                StyleEqBtn();
                _engine.UpdateOutputEq(device.Id);
            };

            var btnEqEdit = MakeSmallBtn("⚙", 82, 48, 38, 22);
            btnEqEdit.Enabled = device.IsActive;
            btnEqEdit.Click += (s, e) =>
            {
                using var f = new EqForm(_engine, device.Id, device.Name);
                f.ShowDialog(FindForm());
                StyleEqBtn();
            };

            // Ducking row
            _btnDuckToggle = MakeSmallBtn(_cfg.DuckingEnabled ? "DUCK: ON" : "DUCK: OFF", 6, 74, 62, 22);
            StyleDuckBtn();
            _btnDuckToggle.Enabled = device.IsActive;
            _btnDuckToggle.Click += (s, e) =>
            {
                _cfg.DuckingEnabled = !_cfg.DuckingEnabled;
                StyleDuckBtn();
                _engine.SaveSettings();
            };

            _cmbDuckPct = new ComboBox
            {
                Location = new Point(70, 74),
                Size = new Size(50, 22),
                DropDownStyle = ComboBoxStyle.DropDownList,
                BackColor = Color.FromArgb(15, 23, 42),
                ForeColor = Color.FromArgb(253, 224, 71),
                Font = new Font("Consolas", 7.5f, FontStyle.Bold),
                Enabled = device.IsActive
            };
            int[] pcts = { 5, 10, 15, 20, 25, 30, 35 };
            foreach (int p in pcts) _cmbDuckPct.Items.Add($"{p}%");
            int selIdx = Array.IndexOf(pcts, _cfg.DuckingTargetPercent);
            _cmbDuckPct.SelectedIndex = selIdx >= 0 ? selIdx : 2;
            _cmbDuckPct.SelectedIndexChanged += (s, e) =>
            {
                if (_cmbDuckPct.SelectedIndex >= 0)
                {
                    _cfg.DuckingTargetPercent = pcts[_cmbDuckPct.SelectedIndex];
                    _engine.SaveSettings();
                }
            };

            // Fader + Stereo VU Meters (L / R on both sides)
            int meterY = 104;
            int meterH = 165;
            _vuL = new StudioVuMeter { Location = new Point(22, meterY), Height = meterH, ChannelLabel = "L" };
            _fader = new StudioFader
            {
                Location = new Point(44, meterY),
                Height = meterH,
                AccentColor = Color.FromArgb(34, 211, 238),
                Enabled = device.IsActive,
                Value = device.IsActive ? engine.GetDeviceVolume(device.Id, true) : 0f
            };
            _vuR = new StudioVuMeter { Location = new Point(90, meterY), Height = meterH, ChannelLabel = "R" };

            _fader.ValueChanged += (s, v) =>
            {
                _lblVol.Text = $"{(int)Math.Round(v * 100)}%";
                _engine.SetDeviceVolume(device.Id, true, v);
            };

            // Volume % readout
            _lblVol = new Label
            {
                Text = device.IsActive ? $"{(int)Math.Round(_fader.Value * 100)}%" : "--%",
                Location = new Point(6, 272),
                Size = new Size(114, 16),
                TextAlign = ContentAlignment.MiddleCenter,
                Font = new Font("Consolas", 8.5f, FontStyle.Bold),
                ForeColor = Color.FromArgb(103, 232, 249)
            };

            // Mute button
            _btnMute = MakeSmallBtn("MUTE", 6, 292, 114, 24);
            _btnMute.Enabled = device.IsActive;
            UpdateMuteStyle(device.IsActive && engine.GetDeviceMute(device.Id, true));
            _btnMute.Click += (s, e) =>
            {
                bool cur = _engine.GetDeviceMute(device.Id, true);
                _engine.SetDeviceMute(device.Id, true, !cur);
                UpdateMuteStyle(!cur);
            };

            // Apps button
            _btnApps = MakeSmallBtn("🎵 Aplicații (0)", 6, 321, 114, 24);
            _btnApps.Enabled = device.IsActive;
            _btnApps.BackColor = Color.FromArgb(16, 48, 42);
            _btnApps.ForeColor = Color.FromArgb(110, 231, 183);
            _btnApps.Click += (s, e) =>
            {
                using var f = new AppSessionsForm(_engine, device.Id, device.Name);
                f.ShowDialog(FindForm());
            };

            Controls.Add(_btnEqToggle);
            Controls.Add(btnEqEdit);
            Controls.Add(_btnDuckToggle);
            Controls.Add(_cmbDuckPct);
            Controls.Add(_vuL);
            Controls.Add(_fader);
            Controls.Add(_vuR);
            Controls.Add(_lblVol);
            Controls.Add(_btnMute);
            Controls.Add(_btnApps);
        }

        public void UpdateLiveMeters(int tickCounter)
        {
            if (!Device.IsActive) return;
            var (l, r) = _engine.GetPeakLevels(Device.Id, true);
            _vuL.SetLevel(l);
            _vuR.SetLevel(r);

            bool ducked = _engine.IsOutputDucked(Device.Id);
            _statusLed.BackColor = ducked ? Color.FromArgb(250, 204, 21) : Color.FromArgb(34, 197, 94);

            if (tickCounter % 25 == 0)
            {
                int count = _engine.GetActiveAppCount(Device.Id);
                _btnApps.Text = $"🎵 Aplicații ({count})";
                UpdateMuteStyle(_engine.GetDeviceMute(Device.Id, true));
            }
        }

        private void StyleEqBtn()
        {
            _btnEqToggle.Text = _cfg.EqEnabled ? "EQ: ON" : "EQ: OFF";
            _btnEqToggle.BackColor = _cfg.EqEnabled ? Color.FromArgb(8, 145, 178) : Color.FromArgb(30, 41, 59);
        }

        private void StyleDuckBtn()
        {
            _btnDuckToggle.Text = _cfg.DuckingEnabled ? "DUCK: ON" : "DUCK: OFF";
            _btnDuckToggle.BackColor = _cfg.DuckingEnabled ? Color.FromArgb(180, 83, 9) : Color.FromArgb(30, 41, 59);
        }

        private void UpdateMuteStyle(bool muted)
        {
            _btnMute.Text = muted ? "🔇 MUTED" : "🔊 MUTE";
            _btnMute.BackColor = muted ? Color.FromArgb(185, 28, 28) : Color.FromArgb(35, 46, 66);
        }

        private static Button MakeSmallBtn(string text, int x, int y, int w, int h)
        {
            return new Button
            {
                Text = text,
                Location = new Point(x, y),
                Size = new Size(w, h),
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(30, 41, 59),
                ForeColor = Color.White,
                Font = new Font("Segoe UI", 7.2f, FontStyle.Bold)
            };
        }
    }
}
