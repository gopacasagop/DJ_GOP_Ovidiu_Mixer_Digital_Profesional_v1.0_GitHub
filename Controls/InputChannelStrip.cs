using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using DJGopMixer.Audio;
using DJGopMixer.Models;

namespace DJGopMixer.Controls
{
    public class InputChannelStrip : Panel
    {
        private readonly AudioEngine _engine;
        public AudioDeviceInfo Device { get; }
        private readonly List<AudioDeviceInfo> _availableOutputs;
        private readonly InputCardSettings _cfg;

        private readonly StudioVuMeter _vuL;
        private readonly StudioVuMeter _vuR;
        private readonly StudioFader _fader;
        private readonly Label _lblVol;
        private readonly Button _btnMute;
        private readonly Button _btnRoute;

        public InputChannelStrip(AudioEngine engine, AudioDeviceInfo device, List<AudioDeviceInfo> availableOutputs)
        {
            _engine = engine;
            Device = device;
            _availableOutputs = availableOutputs;
            _cfg = engine.Settings.GetOrCreateInput(device.Id);

            Width = 132;
            Height = 315;
            Margin = new Padding(4);
            BackColor = device.IsActive ? Color.FromArgb(24, 22, 38) : Color.FromArgb(14, 16, 22);
            BorderStyle = BorderStyle.FixedSingle;

            Color accent = device.Category switch
            {
                InputDeviceCategory.Microphone => Color.FromArgb(244, 63, 94),
                InputDeviceCategory.LineInAux => Color.FromArgb(251, 191, 36),
                InputDeviceCategory.StereoMix => Color.FromArgb(168, 85, 247),
                _ => Color.FromArgb(148, 163, 184)
            };

            string badgeText = device.Category switch
            {
                InputDeviceCategory.Microphone => "🎙 MIC",
                InputDeviceCategory.LineInAux => "🔌 LINE / AUX",
                InputDeviceCategory.StereoMix => "🔀 STEREO MIX",
                _ => "🎛 INTRARE"
            };

            // Header
            var header = new Panel
            {
                Dock = DockStyle.Top,
                Height = 42,
                BackColor = Color.FromArgb(12, 14, 24)
            };

            var lblBadge = new Label
            {
                Text = badgeText + (device.IsActive ? "" : " • NECONECTAT"),
                Location = new Point(4, 3),
                Size = new Size(122, 14),
                Font = new Font("Consolas", 6.8f, FontStyle.Bold),
                ForeColor = device.IsActive ? accent : Color.FromArgb(100, 116, 139)
            };

            var lblName = new Label
            {
                Text = device.Name,
                Location = new Point(4, 17),
                Size = new Size(122, 22),
                Font = new Font("Segoe UI", 7.2f, FontStyle.Bold),
                ForeColor = device.IsActive ? Color.White : Color.FromArgb(100, 116, 139),
                AutoEllipsis = true
            };
            new ToolTip().SetToolTip(lblName, device.Name);

            header.Controls.Add(lblBadge);
            header.Controls.Add(lblName);
            Controls.Add(header);

            // Boost control (for microphones)
            if (device.Category == InputDeviceCategory.Microphone)
            {
                var lblBoost = new Label
                {
                    Text = device.HasHardwareBoost
                        ? $"HW Boost: +{device.HardwareBoostCurrentDb:0} dB"
                        : $"Gain: +{_cfg.DigitalBoostDb:0} dB",
                    Location = new Point(4, 45),
                    Size = new Size(122, 13),
                    TextAlign = ContentAlignment.MiddleCenter,
                    Font = new Font("Consolas", 6.8f),
                    ForeColor = Color.FromArgb(253, 164, 175)
                };

                var btnBoost = new Button
                {
                    Text = device.HasHardwareBoost ? "⚡ Boost HW +" : "⚡ Gain +5dB",
                    Location = new Point(6, 59),
                    Size = new Size(118, 20),
                    FlatStyle = FlatStyle.Flat,
                    BackColor = Color.FromArgb(65, 22, 36),
                    ForeColor = Color.White,
                    Font = new Font("Segoe UI", 6.8f, FontStyle.Bold),
                    Enabled = device.IsActive
                };
                btnBoost.Click += (s, e) =>
                {
                    if (device.HasHardwareBoost)
                    {
                        float next = device.HardwareBoostCurrentDb + device.HardwareBoostStepDb;
                        if (next > device.HardwareBoostMaxDb) next = device.HardwareBoostMinDb;
                        if (_engine.SetHardwareBoost(device.Id, next))
                        {
                            device.HardwareBoostCurrentDb = next;
                            lblBoost.Text = $"HW Boost: +{next:0} dB";
                        }
                    }
                    else
                    {
                        float next = _cfg.DigitalBoostDb + 5f;
                        if (next > 20f) next = 0f;
                        _engine.SetInputDigitalBoost(device.Id, next);
                        lblBoost.Text = $"Gain: +{next:0} dB";
                    }
                };
                Controls.Add(lblBoost);
                Controls.Add(btnBoost);
            }
            else
            {
                var lblState = new Label
                {
                    Text = device.IsActive ? "● Jack conectat" : "○ Fără jack",
                    Location = new Point(4, 54),
                    Size = new Size(122, 18),
                    TextAlign = ContentAlignment.MiddleCenter,
                    Font = new Font("Segoe UI", 7.2f, FontStyle.Italic),
                    ForeColor = device.IsActive ? Color.FromArgb(74, 222, 128) : Color.FromArgb(100, 116, 139)
                };
                Controls.Add(lblState);
            }

            // Fader + Stereo VU Meters (L/R)
            int meterY = 84;
            int meterH = 148;
            _vuL = new StudioVuMeter { Location = new Point(24, meterY), Height = meterH, ChannelLabel = "L" };
            _fader = new StudioFader
            {
                Location = new Point(46, meterY),
                Height = meterH,
                AccentColor = accent,
                Enabled = device.IsActive,
                Value = device.IsActive ? engine.GetDeviceVolume(device.Id, false) : 0f
            };
            _vuR = new StudioVuMeter { Location = new Point(92, meterY), Height = meterH, ChannelLabel = "R" };

            _fader.ValueChanged += (s, v) =>
            {
                _lblVol.Text = $"{(int)Math.Round(v * 100)}%";
                _engine.SetDeviceVolume(device.Id, false, v);
            };

            _lblVol = new Label
            {
                Text = device.IsActive ? $"{(int)Math.Round(_fader.Value * 100)}%" : "--%",
                Location = new Point(6, 234),
                Size = new Size(118, 16),
                TextAlign = ContentAlignment.MiddleCenter,
                Font = new Font("Consolas", 8.5f, FontStyle.Bold),
                ForeColor = accent
            };

            _btnMute = new Button
            {
                Location = new Point(6, 253),
                Size = new Size(118, 24),
                FlatStyle = FlatStyle.Flat,
                ForeColor = Color.White,
                Font = new Font("Segoe UI", 7.2f, FontStyle.Bold),
                Enabled = device.IsActive
            };
            UpdateMuteStyle(device.IsActive && engine.GetDeviceMute(device.Id, false));
            _btnMute.Click += (s, e) =>
            {
                bool cur = _engine.GetDeviceMute(device.Id, false);
                _engine.SetDeviceMute(device.Id, false, !cur);
                UpdateMuteStyle(!cur);
            };

            // Route button
            _btnRoute = new Button
            {
                Location = new Point(6, 281),
                Size = new Size(118, 24),
                FlatStyle = FlatStyle.Flat,
                ForeColor = Color.White,
                Font = new Font("Segoe UI", 7.2f, FontStyle.Bold),
                Enabled = device.IsActive
            };
            UpdateRouteBtnText();
            _btnRoute.Click += (s, e) => ShowRouteMenu();

            Controls.Add(_vuL);
            Controls.Add(_fader);
            Controls.Add(_vuR);
            Controls.Add(_lblVol);
            Controls.Add(_btnMute);
            Controls.Add(_btnRoute);
        }

        private void ShowRouteMenu()
        {
            var menu = new ContextMenuStrip
            {
                BackColor = Color.FromArgb(18, 24, 38),
                ForeColor = Color.White
            };

            var activeOuts = _availableOutputs.Where(o => o.IsActive).ToList();
            if (activeOuts.Count == 0)
            {
                menu.Items.Add("Nicio placă de ieșire activă").Enabled = false;
            }
            else
            {
                var header = new ToolStripMenuItem("Trimite sunetul către:") { Enabled = false };
                menu.Items.Add(header);
                menu.Items.Add(new ToolStripSeparator());

                foreach (var o in activeOuts)
                {
                    bool isChecked = _cfg.RoutedOutputIds.Contains(o.Id);
                    var item = new ToolStripMenuItem(o.Name) { Checked = isChecked };
                    string outId = o.Id;
                    item.Click += (s, e) =>
                    {
                        var list = new List<string>(_cfg.RoutedOutputIds);
                        if (list.Contains(outId)) list.Remove(outId);
                        else list.Add(outId);
                        _engine.SetInputRoutes(Device.Id, list);
                        UpdateRouteBtnText();
                    };
                    menu.Items.Add(item);
                }

                menu.Items.Add(new ToolStripSeparator());
                var clear = new ToolStripMenuItem("✕ Oprește toate rutările");
                clear.Click += (s, e) =>
                {
                    _engine.SetInputRoutes(Device.Id, new List<string>());
                    UpdateRouteBtnText();
                };
                menu.Items.Add(clear);
            }

            menu.Show(_btnRoute, new Point(0, _btnRoute.Height));
        }

        private void UpdateRouteBtnText()
        {
            int n = _cfg.RoutedOutputIds.Count;
            _btnRoute.Text = n > 0 ? $"→ Rutat ({n})" : "→ Rutează...";
            _btnRoute.BackColor = n > 0 ? Color.FromArgb(126, 34, 206) : Color.FromArgb(30, 41, 59);
        }

        private void UpdateMuteStyle(bool muted)
        {
            _btnMute.Text = muted ? "🔇 OFF (MUTED)" : "🎙 ON";
            _btnMute.BackColor = muted ? Color.FromArgb(185, 28, 28) : Color.FromArgb(22, 101, 52);
        }

        public void UpdateLiveMeters(int tickCounter)
        {
            if (!Device.IsActive) return;
            var (l, r) = _engine.GetPeakLevels(Device.Id, false);
            _vuL.SetLevel(l);
            _vuR.SetLevel(r);
            if (tickCounter % 25 == 0)
            {
                UpdateMuteStyle(_engine.GetDeviceMute(Device.Id, false));
            }
        }
    }
}
