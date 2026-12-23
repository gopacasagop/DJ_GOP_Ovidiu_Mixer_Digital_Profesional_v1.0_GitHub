using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;
using NAudio.Dsp;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;
using DJGopMixer.Models;

namespace DJGopMixer.Audio
{
    /// <summary>
    /// 10-band Peaking EQ stereo sample provider (processed on routed audio per output bus).
    /// </summary>
    public class TenBandEqSampleProvider : ISampleProvider
    {
        public static readonly float[] Frequencies = { 31f, 62f, 125f, 250f, 500f, 1000f, 2000f, 4000f, 8000f, 16000f };
        private readonly ISampleProvider _source;
        private readonly BiQuadFilter[,] _filters; // [channel, band]
        private readonly float[] _gains = new float[10];
        private readonly object _lock = new();
        public bool Enabled { get; set; }

        public WaveFormat WaveFormat => _source.WaveFormat;

        public TenBandEqSampleProvider(ISampleProvider source)
        {
            _source = source;
            int ch = Math.Max(1, source.WaveFormat.Channels);
            _filters = new BiQuadFilter[ch, 10];
            UpdateFilters();
        }

        public void SetBands(float[] bands)
        {
            lock (_lock)
            {
                for (int i = 0; i < 10 && i < bands.Length; i++)
                    _gains[i] = Math.Clamp(bands[i], -12f, 12f);
                UpdateFilters();
            }
        }

        private void UpdateFilters()
        {
            int ch = _filters.GetLength(0);
            float sr = _source.WaveFormat.SampleRate;
            for (int c = 0; c < ch; c++)
            {
                for (int b = 0; b < 10; b++)
                {
                    _filters[c, b] = BiQuadFilter.PeakingEQ(sr, Frequencies[b], 1.4f, _gains[b]);
                }
            }
        }

        public int Read(float[] buffer, int offset, int count)
        {
            int read = _source.Read(buffer, offset, count);
            if (!Enabled || read <= 0) return read;

            lock (_lock)
            {
                int ch = _filters.GetLength(0);
                for (int i = 0; i < read; i++)
                {
                    int c = i % ch;
                    float s = buffer[offset + i];
                    for (int b = 0; b < 10; b++)
                    {
                        if (Math.Abs(_gains[b]) > 0.05f)
                            s = _filters[c, b].Transform(s);
                    }
                    buffer[offset + i] = Math.Clamp(s, -1f, 1f);
                }
            }
            return read;
        }
    }

    internal class OutputRouteBus : IDisposable
    {
        public string DeviceId { get; }
        public WasapiOut? Output { get; private set; }
        public MixingSampleProvider Mixer { get; }
        public TenBandEqSampleProvider Eq { get; }
        public ConcurrentDictionary<string, ISampleProvider> Inputs { get; } = new();
        private bool _disposed;

        public OutputRouteBus(MMDevice device)
        {
            DeviceId = device.ID;
            var format = WaveFormat.CreateIeeeFloatWaveFormat(48000, 2);
            Mixer = new MixingSampleProvider(format) { ReadFully = true };
            Eq = new TenBandEqSampleProvider(Mixer);
            Output = new WasapiOut(device, AudioClientShareMode.Shared, true, 40);
            Output.Init(Eq);
            Output.Play();
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            try { Output?.Stop(); } catch { }
            try { Output?.Dispose(); } catch { }
            Output = null;
        }
    }

    internal class InputCaptureNode : IDisposable
    {
        public string DeviceId { get; }
        public WasapiCapture Capture { get; }
        public ConcurrentDictionary<string, BufferedWaveProvider> TargetBuffers { get; } = new();
        public float DigitalGainLinear { get; set; } = 1.0f;
        private bool _disposed;

        public InputCaptureNode(MMDevice device)
        {
            DeviceId = device.ID;
            Capture = new WasapiCapture(device);
            Capture.DataAvailable += OnDataAvailable;
            Capture.StartRecording();
        }

        private void OnDataAvailable(object? sender, WaveInEventArgs e)
        {
            if (e.BytesRecorded <= 0 || _disposed) return;
            foreach (var kv in TargetBuffers)
            {
                try
                {
                    kv.Value.AddSamples(e.Buffer, 0, e.BytesRecorded);
                }
                catch { }
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            try
            {
                Capture.DataAvailable -= OnDataAvailable;
                Capture.StopRecording();
                Capture.Dispose();
            }
            catch { }
            TargetBuffers.Clear();
        }
    }

    public class AudioEngine : IDisposable
    {
        private readonly MMDeviceEnumerator _enumerator = new();
        private readonly Dictionary<string, MMDevice> _outputDevices = new();
        private readonly Dictionary<string, MMDevice> _inputDevices = new();
        private readonly ConcurrentDictionary<string, OutputRouteBus> _routeBuses = new();
        private readonly ConcurrentDictionary<string, InputCaptureNode> _captureNodes = new();
        private readonly ConcurrentDictionary<string, VolumeSampleProvider> _routeGainNodes = new();

        // Ducking state per output
        private readonly ConcurrentDictionary<string, float> _outputBaseVolumes = new();
        private readonly ConcurrentDictionary<string, float> _outputCurrentDuckFactor = new();
        private DateTime _lastMicVoiceUtc = DateTime.MinValue;
        public bool IsMicTalking { get; private set; }

        public MixerAppSettings Settings { get; private set; }
        private readonly string _settingsPath;

        public AudioEngine()
        {
            string appDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "DJ_GOP_Ovidiu_Mixer");
            Directory.CreateDirectory(appDir);
            _settingsPath = Path.Combine(appDir, "mixer_settings.json");
            Settings = LoadSettings();
        }

        public MixerAppSettings LoadSettings()
        {
            try
            {
                if (File.Exists(_settingsPath))
                {
                    string json = File.ReadAllText(_settingsPath);
                    var loaded = JsonSerializer.Deserialize<MixerAppSettings>(json);
                    if (loaded != null) return loaded;
                }
            }
            catch { }
            return new MixerAppSettings();
        }

        public void SaveSettings()
        {
            try
            {
                var opts = new JsonSerializerOptions { WriteIndented = true };
                File.WriteAllText(_settingsPath, JsonSerializer.Serialize(Settings, opts));
            }
            catch { }
        }

        public (List<AudioDeviceInfo> Outputs, List<AudioDeviceInfo> Inputs) RefreshDevices(bool includeUnplugged)
        {
            DisposeDeviceRefs();

            var stateMask = includeUnplugged
                ? (DeviceState.Active | DeviceState.Unplugged)
                : DeviceState.Active;

            var outputs = new List<AudioDeviceInfo>();
            var inputs = new List<AudioDeviceInfo>();

            try
            {
                var renderCol = _enumerator.EnumerateAudioEndPoints(DataFlow.Render, stateMask);
                foreach (var dev in renderCol)
                {
                    if (outputs.Count >= 10)
                    {
                        dev.Dispose();
                        continue;
                    }
                    _outputDevices[dev.ID] = dev;
                    bool isActive = dev.State == DeviceState.Active;
                    if (isActive && !_outputBaseVolumes.ContainsKey(dev.ID))
                    {
                        try { _outputBaseVolumes[dev.ID] = dev.AudioEndpointVolume.MasterVolumeLevelScalar; }
                        catch { _outputBaseVolumes[dev.ID] = 1.0f; }
                    }
                    _outputCurrentDuckFactor.TryAdd(dev.ID, 1.0f);

                    outputs.Add(new AudioDeviceInfo
                    {
                        Id = dev.ID,
                        Name = dev.FriendlyName,
                        IsActive = isActive,
                        IsOutput = true
                    });
                }
            }
            catch { }

            try
            {
                var capCol = _enumerator.EnumerateAudioEndPoints(DataFlow.Capture, stateMask);
                foreach (var dev in capCol)
                {
                    _inputDevices[dev.ID] = dev;
                    bool isActive = dev.State == DeviceState.Active;
                    var cat = ClassifyInput(dev.FriendlyName);
                    var info = new AudioDeviceInfo
                    {
                        Id = dev.ID,
                        Name = dev.FriendlyName,
                        IsActive = isActive,
                        IsOutput = false,
                        Category = cat
                    };

                    if (isActive && cat == InputDeviceCategory.Microphone)
                    {
                        TryReadHardwareBoost(dev, info);
                    }

                    inputs.Add(info);
                }
            }
            catch { }

            // Sort inputs: Microphones first, then Line-In/AUX, then Stereo Mix, then Other
            inputs = inputs.OrderBy(i => i.Category).ThenBy(i => i.Name).ToList();

            // Restore saved routes
            RebuildAllRoutes();

            return (outputs, inputs);
        }

        private static InputDeviceCategory ClassifyInput(string name)
        {
            string lower = name.ToLowerInvariant();
            if (lower.Contains("stereo mix") || lower.Contains("what u hear") || lower.Contains("wave out") || lower.Contains("loopback"))
                return InputDeviceCategory.StereoMix;
            if (lower.Contains("line in") || lower.Contains("line-in") || lower.Contains("aux") || lower.Contains("intrare linie") || lower.Contains("line "))
                return InputDeviceCategory.LineInAux;
            if (lower.Contains("mic") || lower.Contains("microfon") || lower.Contains("headset"))
                return InputDeviceCategory.Microphone;
            return InputDeviceCategory.Other;
        }

        // Reflection-safe access to NAudio DeviceTopology hardware Mic Boost
        private static object? FindBoostVolumeLevel(MMDevice dev)
        {
            try
            {
                var topoProp = dev.GetType().GetProperty("DeviceTopology");
                var topo = topoProp?.GetValue(dev);
                if (topo == null) return null;

                var getConn = topo.GetType().GetMethod("GetConnector");
                var conn = getConn?.Invoke(topo, new object[] { 0 });
                if (conn == null) return null;

                var visited = new HashSet<object>();
                var queue = new Queue<object>();

                var connectedTo = conn.GetType().GetProperty("ConnectedTo")?.GetValue(conn);
                var startPart = connectedTo?.GetType().GetProperty("Part")?.GetValue(connectedTo);
                if (startPart != null) queue.Enqueue(startPart);

                while (queue.Count > 0)
                {
                    var part = queue.Dequeue();
                    if (!visited.Add(part)) continue;

                    string? partName = part.GetType().GetProperty("Name")?.GetValue(part) as string;
                    if (partName != null && (partName.Contains("Boost", StringComparison.OrdinalIgnoreCase) ||
                                             partName.Contains("Amplif", StringComparison.OrdinalIgnoreCase)))
                    {
                        var volLevel = part.GetType().GetProperty("AudioVolumeLevel")?.GetValue(part);
                        if (volLevel != null) return volLevel;
                    }

                    var enumIncoming = part.GetType().GetMethod("EnumPartsIncoming");
                    var partsList = enumIncoming?.Invoke(part, null);
                    if (partsList != null)
                    {
                        var countProp = partsList.GetType().GetProperty("Count");
                        var getPart = partsList.GetType().GetMethod("get_Item");
                        int count = (int)(countProp?.GetValue(partsList) ?? 0);
                        for (int i = 0; i < count; i++)
                        {
                            var child = getPart?.Invoke(partsList, new object[] { i });
                            if (child != null) queue.Enqueue(child);
                        }
                    }
                }
            }
            catch { }
            return null;
        }

        private static void TryReadHardwareBoost(MMDevice dev, AudioDeviceInfo info)
        {
            try
            {
                var volLevel = FindBoostVolumeLevel(dev);
                if (volLevel == null) return;

                var getRange = volLevel.GetType().GetMethod("GetLevelRange");
                var getLevel = volLevel.GetType().GetMethod("GetLevel");
                if (getRange != null && getLevel != null)
                {
                    object[] args = { (uint)0, 0f, 0f, 0f };
                    getRange.Invoke(volLevel, args);
                    info.HasHardwareBoost = true;
                    info.HardwareBoostMinDb = (float)args[1];
                    info.HardwareBoostMaxDb = (float)args[2];
                    info.HardwareBoostStepDb = Math.Max(1f, (float)args[3]);
                    info.HardwareBoostCurrentDb = (float)(getLevel.Invoke(volLevel, new object[] { (uint)0 }) ?? 0f);
                }
            }
            catch
            {
                info.HasHardwareBoost = false;
            }
        }

        public bool SetHardwareBoost(string inputId, float db)
        {
            if (!_inputDevices.TryGetValue(inputId, out var dev) || dev.State != DeviceState.Active)
                return false;
            try
            {
                var volLevel = FindBoostVolumeLevel(dev);
                if (volLevel == null) return false;
                var chProp = volLevel.GetType().GetProperty("ChannelCount");
                int ch = (int)(chProp?.GetValue(volLevel) ?? 1);
                var setLevel = volLevel.GetType().GetMethod("SetLevel");
                for (uint c = 0; c < ch; c++)
                {
                    setLevel?.Invoke(volLevel, new object[] { c, db });
                }
                return true;
            }
            catch
            {
                return false;
            }
        }

        public float GetDeviceVolume(string deviceId, bool isOutput)
        {
            if (isOutput)
            {
                if (_outputBaseVolumes.TryGetValue(deviceId, out float bv))
                    return bv;
            }
            var dict = isOutput ? _outputDevices : _inputDevices;
            if (dict.TryGetValue(deviceId, out var dev) && dev.State == DeviceState.Active)
            {
                try { return dev.AudioEndpointVolume.MasterVolumeLevelScalar; } catch { }
            }
            return 0f;
        }

        public void SetDeviceVolume(string deviceId, bool isOutput, float scalar)
        {
            scalar = Math.Clamp(scalar, 0f, 1f);
            if (isOutput)
            {
                _outputBaseVolumes[deviceId] = scalar;
                float duck = _outputCurrentDuckFactor.GetValueOrDefault(deviceId, 1.0f);
                scalar *= duck;
            }
            var dict = isOutput ? _outputDevices : _inputDevices;
            if (dict.TryGetValue(deviceId, out var dev) && dev.State == DeviceState.Active)
            {
                try { dev.AudioEndpointVolume.MasterVolumeLevelScalar = Math.Clamp(scalar, 0f, 1f); } catch { }
            }
        }

        public bool GetDeviceMute(string deviceId, bool isOutput)
        {
            var dict = isOutput ? _outputDevices : _inputDevices;
            if (dict.TryGetValue(deviceId, out var dev) && dev.State == DeviceState.Active)
            {
                try { return dev.AudioEndpointVolume.Mute; } catch { }
            }
            return false;
        }

        public void SetDeviceMute(string deviceId, bool isOutput, bool mute)
        {
            var dict = isOutput ? _outputDevices : _inputDevices;
            if (dict.TryGetValue(deviceId, out var dev) && dev.State == DeviceState.Active)
            {
                try { dev.AudioEndpointVolume.Mute = mute; } catch { }
            }
        }

        public (float Left, float Right) GetPeakLevels(string deviceId, bool isOutput)
        {
            var dict = isOutput ? _outputDevices : _inputDevices;
            if (dict.TryGetValue(deviceId, out var dev) && dev.State == DeviceState.Active)
            {
                try
                {
                    var meter = dev.AudioMeterInformation;
                    if (meter.PeakValues.Count >= 2)
                        return (meter.PeakValues[0], meter.PeakValues[1]);
                    float m = meter.MasterPeakValue;
                    return (m, m);
                }
                catch { }
            }
            return (0f, 0f);
        }

        /// <summary>
        /// Called periodically (~30-40ms) from UI timer to process microphone auto-ducking.
        /// </summary>
        public void ProcessDuckingTick()
        {
            float maxMic = 0f;
            foreach (var kv in _inputDevices)
            {
                var dev = kv.Value;
                if (dev.State != DeviceState.Active) continue;
                if (ClassifyInput(dev.FriendlyName) != InputDeviceCategory.Microphone) continue;
                try
                {
                    if (dev.AudioEndpointVolume.Mute) continue;
                    float pk = dev.AudioMeterInformation.MasterPeakValue;
                    if (pk > maxMic) maxMic = pk;
                }
                catch { }
            }

            bool voiceNow = maxMic >= Settings.DuckingMicThreshold;
            if (voiceNow) _lastMicVoiceUtc = DateTime.UtcNow;

            bool shouldDuck = voiceNow || (DateTime.UtcNow - _lastMicVoiceUtc).TotalMilliseconds < 450;
            IsMicTalking = shouldDuck;

            foreach (var kv in _outputDevices)
            {
                string id = kv.Key;
                var dev = kv.Value;
                if (dev.State != DeviceState.Active) continue;

                var cfg = Settings.GetOrCreateOutput(id);
                float targetFactor = (shouldDuck && cfg.DuckingEnabled)
                    ? Math.Clamp(cfg.DuckingTargetPercent / 100f, 0.05f, 0.35f)
                    : 1.0f;

                float current = _outputCurrentDuckFactor.GetValueOrDefault(id, 1.0f);
                float speed = targetFactor < current ? 0.35f : 0.12f; // fast attack, smooth release
                float next = current + (targetFactor - current) * speed;
                if (Math.Abs(next - targetFactor) < 0.005f) next = targetFactor;

                if (Math.Abs(next - current) > 0.001f)
                {
                    _outputCurrentDuckFactor[id] = next;
                    float baseVol = _outputBaseVolumes.GetValueOrDefault(id, 1.0f);
                    try
                    {
                        dev.AudioEndpointVolume.MasterVolumeLevelScalar = Math.Clamp(baseVol * next, 0f, 1f);
                    }
                    catch { }
                }
            }
        }

        public bool IsOutputDucked(string outputId)
        {
            return _outputCurrentDuckFactor.GetValueOrDefault(outputId, 1.0f) < 0.98f;
        }

        public void SetInputDigitalBoost(string inputId, float db)
        {
            var cfg = Settings.GetOrCreateInput(inputId);
            cfg.DigitalBoostDb = Math.Clamp(db, 0f, 20f);
            float lin = (float)Math.Pow(10.0, cfg.DigitalBoostDb / 20.0);
            foreach (var kv in _routeGainNodes)
            {
                if (kv.Key.StartsWith(inputId + "->", StringComparison.Ordinal))
                {
                    kv.Value.Volume = lin;
                }
            }
            SaveSettings();
        }

        public void SetInputRoutes(string inputId, List<string> targetOutputIds)
        {
            var cfg = Settings.GetOrCreateInput(inputId);
            cfg.RoutedOutputIds = targetOutputIds.Distinct().ToList();
            SaveSettings();
            RebuildAllRoutes();
        }

        public void UpdateOutputEq(string outputId)
        {
            var cfg = Settings.GetOrCreateOutput(outputId);
            if (_routeBuses.TryGetValue(outputId, out var bus))
            {
                bus.Eq.Enabled = cfg.EqEnabled;
                bus.Eq.SetBands(cfg.EqBands);
            }
            SaveSettings();
        }

        private void RebuildAllRoutes()
        {
            StopAllRouting();

            foreach (var kv in Settings.Inputs)
            {
                string inputId = kv.Key;
                var inCfg = kv.Value;
                if (inCfg.RoutedOutputIds.Count == 0) continue;
                if (!_inputDevices.TryGetValue(inputId, out var inDev) || inDev.State != DeviceState.Active) continue;

                var validTargets = inCfg.RoutedOutputIds
                    .Where(oid => _outputDevices.TryGetValue(oid, out var od) && od.State == DeviceState.Active)
                    .ToList();
                if (validTargets.Count == 0) continue;

                try
                {
                    var capNode = new InputCaptureNode(inDev);
                    _captureNodes[inputId] = capNode;
                    float linGain = (float)Math.Pow(10.0, Math.Clamp(inCfg.DigitalBoostDb, 0f, 20f) / 20.0);

                    foreach (string outId in validTargets)
                    {
                        var outDev = _outputDevices[outId];
                        var bus = _routeBuses.GetOrAdd(outId, id =>
                        {
                            var b = new OutputRouteBus(outDev);
                            var oCfg = Settings.GetOrCreateOutput(id);
                            b.Eq.Enabled = oCfg.EqEnabled;
                            b.Eq.SetBands(oCfg.EqBands);
                            return b;
                        });

                        var buf = new BufferedWaveProvider(capNode.Capture.WaveFormat)
                        {
                            DiscardOnBufferOverflow = true,
                            BufferDuration = TimeSpan.FromMilliseconds(200)
                        };
                        capNode.TargetBuffers[outId] = buf;

                        ISampleProvider sp = buf.ToSampleProvider();
                        if (sp.WaveFormat.Channels == 1)
                            sp = new MonoToStereoSampleProvider(sp);
                        else if (sp.WaveFormat.Channels > 2)
                            sp = new MultiplexingSampleProvider(new[] { sp }, 2);

                        if (sp.WaveFormat.SampleRate != 48000)
                            sp = new WdlResamplingSampleProvider(sp, 48000);

                        var volSp = new VolumeSampleProvider(sp) { Volume = linGain };
                        _routeGainNodes[$"{inputId}->{outId}"] = volSp;
                        bus.Inputs[inputId] = volSp;
                        bus.Mixer.AddMixerInput(volSp);
                    }
                }
                catch { }
            }
        }

        private void StopAllRouting()
        {
            foreach (var kv in _captureNodes) kv.Value.Dispose();
            _captureNodes.Clear();
            foreach (var kv in _routeBuses) kv.Value.Dispose();
            _routeBuses.Clear();
            _routeGainNodes.Clear();
        }

        public List<AppSessionInfo> GetAppSessions(string outputId)
        {
            var list = new List<AppSessionInfo>();
            if (!_outputDevices.TryGetValue(outputId, out var dev) || dev.State != DeviceState.Active)
                return list;

            try
            {
                var sessions = dev.AudioSessionManager.Sessions;
                for (int i = 0; i < sessions.Count; i++)
                {
                    var s = sessions[i];
                    if (s.State == AudioSessionState.AudioSessionStateExpired) continue;

                    string name = s.DisplayName;
                    int pid = (int)s.GetProcessID;
                    if (s.IsSystemSoundsSession)
                    {
                        name = "Sunete de sistem Windows";
                    }
                    else if (string.IsNullOrWhiteSpace(name) || name.StartsWith("@"))
                    {
                        try
                        {
                            using var proc = Process.GetProcessById(pid);
                            name = string.IsNullOrWhiteSpace(proc.MainWindowTitle)
                                ? proc.ProcessName
                                : $"{proc.ProcessName} ({proc.MainWindowTitle})";
                        }
                        catch
                        {
                            name = $"Aplicație PID {pid}";
                        }
                    }

                    list.Add(new AppSessionInfo
                    {
                        ProcessId = pid,
                        DisplayName = name,
                        Volume = s.SimpleAudioVolume.Volume,
                        Mute = s.SimpleAudioVolume.Mute,
                        IsSystemSounds = s.IsSystemSoundsSession,
                        IsActive = s.State == AudioSessionState.AudioSessionStateActive
                    });
                }
            }
            catch { }
            return list;
        }

        public int GetActiveAppCount(string outputId)
        {
            if (!_outputDevices.TryGetValue(outputId, out var dev) || dev.State != DeviceState.Active)
                return 0;
            try
            {
                int count = 0;
                var sessions = dev.AudioSessionManager.Sessions;
                for (int i = 0; i < sessions.Count; i++)
                {
                    if (sessions[i].State != AudioSessionState.AudioSessionStateExpired)
                        count++;
                }
                return count;
            }
            catch { return 0; }
        }

        public void SetAppSessionVolume(string outputId, int pid, bool isSystem, float volume)
        {
            if (!_outputDevices.TryGetValue(outputId, out var dev) || dev.State != DeviceState.Active) return;
            try
            {
                var sessions = dev.AudioSessionManager.Sessions;
                for (int i = 0; i < sessions.Count; i++)
                {
                    var s = sessions[i];
                    if ((isSystem && s.IsSystemSoundsSession) || (!isSystem && (int)s.GetProcessID == pid))
                    {
                        s.SimpleAudioVolume.Volume = Math.Clamp(volume, 0f, 1f);
                    }
                }
            }
            catch { }
        }

        public void SetAppSessionMute(string outputId, int pid, bool isSystem, bool mute)
        {
            if (!_outputDevices.TryGetValue(outputId, out var dev) || dev.State != DeviceState.Active) return;
            try
            {
                var sessions = dev.AudioSessionManager.Sessions;
                for (int i = 0; i < sessions.Count; i++)
                {
                    var s = sessions[i];
                    if ((isSystem && s.IsSystemSoundsSession) || (!isSystem && (int)s.GetProcessID == pid))
                    {
                        s.SimpleAudioVolume.Mute = mute;
                    }
                }
            }
            catch { }
        }

        private void DisposeDeviceRefs()
        {
            foreach (var kv in _outputDevices) try { kv.Value.Dispose(); } catch { }
            _outputDevices.Clear();
            foreach (var kv in _inputDevices) try { kv.Value.Dispose(); } catch { }
            _inputDevices.Clear();
        }

        public void Dispose()
        {
            StopAllRouting();
            DisposeDeviceRefs();
            _enumerator.Dispose();
        }
    }
}
