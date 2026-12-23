using System;
using System.Collections.Generic;

namespace DJGopMixer.Models
{
    public class EqPreset
    {
        public string Name { get; set; } = "Preset";
        public float[] Bands { get; set; } = new float[10];
    }

    public class OutputCardSettings
    {
        public bool EqEnabled { get; set; } = false;
        public float[] EqBands { get; set; } = new float[10];
        public int ActivePresetIndex { get; set; } = -1;
        public List<EqPreset> Presets { get; set; } = CreateDefaultPresets();

        public bool DuckingEnabled { get; set; } = false;
        public int DuckingTargetPercent { get; set; } = 15; // 5, 10, 15, 20, 25, 30, 35

        public static List<EqPreset> CreateDefaultPresets()
        {
            return new List<EqPreset>
            {
                new EqPreset { Name = "Preset 1", Bands = new float[10] },
                new EqPreset { Name = "Preset 2", Bands = new float[] { 5, 4, 2, 0, 0, 0, 1, 2, 2, 2 } },
                new EqPreset { Name = "Preset 3", Bands = new float[] { 4, 3, 1, 0, -1, 1, 3, 4, 4, 3 } },
                new EqPreset { Name = "Preset 4", Bands = new float[] { -2, -1, 1, 3, 4, 3, 1, 0, -1, -2 } },
                new EqPreset { Name = "Preset 5", Bands = new float[] { 5, 4, 1, -2, -1, 2, 4, 5, 5, 4 } }
            };
        }
    }

    public class InputCardSettings
    {
        public List<string> RoutedOutputIds { get; set; } = new List<string>();
        public float DigitalBoostDb { get; set; } = 0f; // 0 to +20 dB
    }

    public class MixerAppSettings
    {
        public bool ShowUnplugged { get; set; } = true;
        public float DuckingMicThreshold { get; set; } = 0.08f; // 0.02 to 0.50
        public Dictionary<string, OutputCardSettings> Outputs { get; set; } = new();
        public Dictionary<string, InputCardSettings> Inputs { get; set; } = new();

        public OutputCardSettings GetOrCreateOutput(string deviceId)
        {
            if (!Outputs.TryGetValue(deviceId, out var cfg))
            {
                cfg = new OutputCardSettings();
                Outputs[deviceId] = cfg;
            }
            if (cfg.EqBands == null || cfg.EqBands.Length != 10)
                cfg.EqBands = new float[10];
            if (cfg.Presets == null || cfg.Presets.Count < 5)
            {
                cfg.Presets = OutputCardSettings.CreateDefaultPresets();
            }
            return cfg;
        }

        public InputCardSettings GetOrCreateInput(string deviceId)
        {
            if (!Inputs.TryGetValue(deviceId, out var cfg))
            {
                cfg = new InputCardSettings();
                Inputs[deviceId] = cfg;
            }
            cfg.RoutedOutputIds ??= new List<string>();
            return cfg;
        }
    }

    public enum InputDeviceCategory
    {
        Microphone,
        LineInAux,
        StereoMix,
        Other
    }

    public class AudioDeviceInfo
    {
        public string Id { get; set; } = "";
        public string Name { get; set; } = "";
        public bool IsActive { get; set; }
        public bool IsOutput { get; set; }
        public InputDeviceCategory Category { get; set; } = InputDeviceCategory.Other;
        public bool HasHardwareBoost { get; set; }
        public float HardwareBoostMinDb { get; set; }
        public float HardwareBoostMaxDb { get; set; }
        public float HardwareBoostStepDb { get; set; }
        public float HardwareBoostCurrentDb { get; set; }
    }

    public class AppSessionInfo
    {
        public int ProcessId { get; set; }
        public string DisplayName { get; set; } = "";
        public float Volume { get; set; }
        public bool Mute { get; set; }
        public bool IsSystemSounds { get; set; }
        public bool IsActive { get; set; }
    }
}
