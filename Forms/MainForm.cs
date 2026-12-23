using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using DJGopMixer.Audio;
using DJGopMixer.Controls;

namespace DJGopMixer.Forms
{
    public class MainForm : Form
    {
        private readonly AudioEngine _engine = new();
        private readonly FlowLayoutPanel _inputsRack;
        private readonly FlowLayoutPanel _outputsRack;
        private readonly Button _btnShowUnplugged;
        private readonly Label _lblStatus;
        private readonly Label _lblMicTalk;
        private readonly System.Windows.Forms.Timer _meterTimer;

        private readonly List<InputChannelStrip> _inputStrips = new();
        private readonly List<OutputChannelStrip> _outputStrips = new();
        private int _tickCounter;

        // Win32 window dragging
        private const int WM_NCLBUTTONDOWN = 0xA1;
        private const int HTCAPTION = 0x2;
        [DllImport("user32.dll")] private static extern bool ReleaseCapture();
        [DllImport("user32.dll")] private static extern int SendMessage(IntPtr hWnd, int Msg, int wParam, int lParam);

        public MainForm()
        {
            Text = "DJ GOP Ovidiu Mixer Digital Profesional";
            Size = new Size(1380, 820);
            MinimumSize = new Size(960, 680);
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.None;
            BackColor = Color.FromArgb(10, 14, 22);
            ForeColor = Color.White;
            DoubleBuffered = true;

            // Custom Title Bar
            var titleBar = new Panel
            {
                Dock = DockStyle.Top,
                Height = 46,
                BackColor = Color.FromArgb(8, 11, 18),
                Padding = new Padding(12, 0, 6, 0)
            };
            titleBar.MouseDown += DragWindow;

            var lblTitle = new Label
            {
                Text = "🎛 DJ GOP Ovidiu Mixer Digital Profesional",
                AutoSize = true,
                Location = new Point(14, 6),
                Font = new Font("Segoe UI", 12.5f, FontStyle.Bold),
                ForeColor = Color.FromArgb(56, 189, 248)
            };
            lblTitle.MouseDown += DragWindow;

            var lblCredit = new Label
            {
                Text = "Creat și dezvoltat de GOP Ovidiu • Decembrie 2026 • Nativ Windows (WASAPI)",
                AutoSize = true,
                Location = new Point(16, 27),
                Font = new Font("Segoe UI", 7.5f, FontStyle.Regular),
                ForeColor = Color.FromArgb(148, 163, 184)
            };
            lblCredit.MouseDown += DragWindow;

            var winBtns = new FlowLayoutPanel
            {
                Dock = DockStyle.Right,
                Width = 126,
                FlowDirection = FlowDirection.RightToLeft,
                Padding = new Padding(0, 8, 4, 0)
            };

            var btnClose = MakeWinBtn("✕", Color.FromArgb(185, 28, 28));
            btnClose.Click += (s, e) => Close();
            var btnMax = MakeWinBtn("▢", Color.FromArgb(30, 41, 59));
            btnMax.Click += (s, e) => WindowState = WindowState == FormWindowState.Maximized ? FormWindowState.Normal : FormWindowState.Maximized;
            var btnMin = MakeWinBtn("—", Color.FromArgb(30, 41, 59));
            btnMin.Click += (s, e) => WindowState = FormWindowState.Minimized;

            winBtns.Controls.Add(btnClose);
            winBtns.Controls.Add(btnMax);
            winBtns.Controls.Add(btnMin);

            titleBar.Controls.Add(lblTitle);
            titleBar.Controls.Add(lblCredit);
            titleBar.Controls.Add(winBtns);
            Controls.Add(titleBar);

            // Toolbar
            var toolbar = new FlowLayoutPanel
            {
                Dock = DockStyle.Top,
                Height = 38,
                BackColor = Color.FromArgb(15, 21, 34),
                Padding = new Padding(10, 5, 10, 4)
            };

            _btnShowUnplugged = MakeToolBtn("", 225);
            StyleUnpluggedBtn();
            _btnShowUnplugged.Click += (s, e) =>
            {
                _engine.Settings.ShowUnplugged = !_engine.Settings.ShowUnplugged;
                _engine.SaveSettings();
                StyleUnpluggedBtn();
                ReloadMixer();
            };

            var btnRefresh = MakeToolBtn("🔄 Reîncarcă plăcile", 145);
            btnRefresh.Click += (s, e) => ReloadMixer();

            var btnWinRec = MakeToolBtn("🎙 Setări Recording Windows", 175);
            btnWinRec.Click += (s, e) => { try { System.Diagnostics.Process.Start("control", "mmsys.cpl,,1"); } catch { } };

            var lblThresh = new Label
            {
                Text = "Prag Mic Ducking:",
                AutoSize = true,
                Padding = new Padding(14, 6, 4, 0),
                ForeColor = Color.FromArgb(203, 213, 225),
                Font = new Font("Segoe UI", 8f)
            };

            var cmbThresh = new ComboBox
            {
                Width = 78,
                DropDownStyle = ComboBoxStyle.DropDownList,
                BackColor = Color.FromArgb(15, 23, 42),
                ForeColor = Color.White,
                Font = new Font("Segoe UI", 8f),
                Margin = new Padding(0, 3, 10, 0)
            };
            cmbThresh.Items.AddRange(new object[] { "Sensibil", "Normal", "Mediu", "Tare" });
            cmbThresh.SelectedIndex = 1;
            cmbThresh.SelectedIndexChanged += (s, e) =>
            {
                float[] vals = { 0.04f, 0.08f, 0.15f, 0.25f };
                _engine.Settings.DuckingMicThreshold = vals[cmbThresh.SelectedIndex];
                _engine.SaveSettings();
            };

            _lblMicTalk = new Label
            {
                Text = "● MIC: LINIȘTE",
                AutoSize = true,
                Padding = new Padding(10, 6, 10, 0),
                Font = new Font("Consolas", 8.5f, FontStyle.Bold),
                ForeColor = Color.FromArgb(100, 116, 139)
            };

            toolbar.Controls.Add(_btnShowUnplugged);
            toolbar.Controls.Add(btnRefresh);
            toolbar.Controls.Add(btnWinRec);
            toolbar.Controls.Add(lblThresh);
            toolbar.Controls.Add(cmbThresh);
            toolbar.Controls.Add(_lblMicTalk);
            Controls.Add(toolbar);
            toolbar.BringToFront();

            // Status bar
            var statusBar = new Panel
            {
                Dock = DockStyle.Bottom,
                Height = 24,
                BackColor = Color.FromArgb(8, 11, 18),
                Padding = new Padding(10, 0, 10, 0)
            };
            _lblStatus = new Label
            {
                Text = "Pregătit.",
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft,
                Font = new Font("Segoe UI", 7.8f),
                ForeColor = Color.FromArgb(148, 163, 184)
            };
            statusBar.Controls.Add(_lblStatus);
            Controls.Add(statusBar);

            // Split container: Top = Inputs/Recording, Bottom = Outputs (max 10)
            var split = new SplitContainer
            {
                Dock = DockStyle.Fill,
                Orientation = Orientation.Horizontal,
                SplitterDistance = 350,
                SplitterWidth = 5,
                BackColor = Color.FromArgb(30, 41, 59)
            };

            // Top section header + rack
            var lblInHdr = new Label
            {
                Text = "  ▲ INTRĂRI / RECORDING (Microfoane, Line-In / AUX, Stereo Mix)",
                Dock = DockStyle.Top,
                Height = 24,
                TextAlign = ContentAlignment.MiddleLeft,
                Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
                ForeColor = Color.FromArgb(251, 191, 36),
                BackColor = Color.FromArgb(16, 20, 34)
            };
            _inputsRack = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                AutoScroll = true,
                WrapContents = false,
                BackColor = Color.FromArgb(12, 16, 26),
                Padding = new Padding(6)
            };
            split.Panel1.Controls.Add(_inputsRack);
            split.Panel1.Controls.Add(lblInHdr);

            // Bottom section header + rack
            var lblOutHdr = new Label
            {
                Text = "  ▼ IEȘIRI / PLĂCI DE SUNET (maxim 10 plăci detectate)",
                Dock = DockStyle.Top,
                Height = 24,
                TextAlign = ContentAlignment.MiddleLeft,
                Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
                ForeColor = Color.FromArgb(56, 189, 248),
                BackColor = Color.FromArgb(14, 22, 36)
            };
            _outputsRack = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                AutoScroll = true,
                WrapContents = false,
                BackColor = Color.FromArgb(10, 14, 24),
                Padding = new Padding(6)
            };
            split.Panel2.Controls.Add(_outputsRack);
            split.Panel2.Controls.Add(lblOutHdr);

            Controls.Add(split);
            split.BringToFront();

            // Live VU-meter & ducking timer (~30 FPS)
            _meterTimer = new System.Windows.Forms.Timer { Interval = 33 };
            _meterTimer.Tick += (s, e) =>
            {
                _tickCounter++;
                _engine.ProcessDuckingTick();
                _lblMicTalk.Text = _engine.IsMicTalking ? "● MIC: DUCKING ACTIV" : "● MIC: LINIȘTE";
                _lblMicTalk.ForeColor = _engine.IsMicTalking ? Color.FromArgb(250, 204, 21) : Color.FromArgb(100, 116, 139);

                foreach (var strip in _inputStrips) strip.UpdateLiveMeters(_tickCounter);
                foreach (var strip in _outputStrips) strip.UpdateLiveMeters(_tickCounter);
            };

            Load += (s, e) =>
            {
                ReloadMixer();
                _meterTimer.Start();
            };

            FormClosing += (s, e) =>
            {
                _meterTimer.Stop();
                _engine.SaveSettings();
                _engine.Dispose();
            };
        }

        private void DragWindow(object? sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                ReleaseCapture();
                SendMessage(Handle, WM_NCLBUTTONDOWN, HTCAPTION, 0);
            }
        }

        private void StyleUnpluggedBtn()
        {
            bool on = _engine.Settings.ShowUnplugged;
            _btnShowUnplugged.Text = on ? "🔌 Afișare neconectate: ON" : "🔌 Afișare neconectate: OFF";
            _btnShowUnplugged.BackColor = on ? Color.FromArgb(14, 116, 144) : Color.FromArgb(30, 41, 59);
        }

        private void ReloadMixer()
        {
            _inputsRack.SuspendLayout();
            _outputsRack.SuspendLayout();
            _inputsRack.Controls.Clear();
            _outputsRack.Controls.Clear();
            _inputStrips.Clear();
            _outputStrips.Clear();

            var (outputs, inputs) = _engine.RefreshDevices(_engine.Settings.ShowUnplugged);

            foreach (var inp in inputs)
            {
                var strip = new InputChannelStrip(_engine, inp, outputs);
                _inputStrips.Add(strip);
                _inputsRack.Controls.Add(strip);
            }

            for (int i = 0; i < outputs.Count; i++)
            {
                var strip = new OutputChannelStrip(_engine, outputs[i], i);
                _outputStrips.Add(strip);
                _outputsRack.Controls.Add(strip);
            }

            _inputsRack.ResumeLayout();
            _outputsRack.ResumeLayout();

            _lblStatus.Text = $"Detectate: {outputs.Count} plăci de ieșire (max 10) • {inputs.Count} dispozitive de intrare/recording.";
        }

        private static Button MakeWinBtn(string text, Color bg)
        {
            return new Button
            {
                Text = text,
                Size = new Size(36, 26),
                FlatStyle = FlatStyle.Flat,
                BackColor = bg,
                ForeColor = Color.White,
                Font = new Font("Segoe UI", 9f, FontStyle.Bold),
                Margin = new Padding(2, 0, 2, 0)
            };
        }

        private static Button MakeToolBtn(string text, int w)
        {
            return new Button
            {
                Text = text,
                Size = new Size(w, 26),
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(30, 41, 59),
                ForeColor = Color.White,
                Font = new Font("Segoe UI", 8f, FontStyle.Bold),
                Margin = new Padding(0, 0, 6, 0)
            };
        }
    }
}
