using System;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

namespace Resonance.Scenario
{
    public sealed class ScenarioSettings
    {
        public float TextSpeedCps = 42f;     // characters per second; <=4 means instant
        public float MasterVolume = 1f;
        public float MusicVolume = 0.8f;
        public float AmbienceVolume = 0.7f;
        public float SfxVolume = 0.9f;
        public float VoiceVolume = 1f;
        public bool Fullscreen = true;
        public string Language = "ru";       // "ru" | "en"
        public bool SkipEverything = false;  // Ctrl: false = skip only seen lines, true = skip all until a choice

        public static ScenarioSettings Current { get; private set; }

        static string Path2 => System.IO.Path.Combine(Application.persistentDataPath, "Rezonance", "settings.json");

        public static void Load()
        {
            Current = new ScenarioSettings();
            try
            {
                if (!File.Exists(Path2)) return;
                var root = JsonValue.Parse(File.ReadAllText(Path2));
                Current.TextSpeedCps = Num(root, "textSpeed", Current.TextSpeedCps);
                Current.MasterVolume = Num(root, "master", Current.MasterVolume);
                Current.MusicVolume = Num(root, "music", Current.MusicVolume);
                Current.AmbienceVolume = Num(root, "ambience", Current.AmbienceVolume);
                Current.SfxVolume = Num(root, "sfx", Current.SfxVolume);
                Current.VoiceVolume = Num(root, "voice", Current.VoiceVolume);
                Current.Fullscreen = root.Get("fullscreen") == null || root.Get("fullscreen").Kind != JsonKind.Bool
                                     || root.Get("fullscreen").Bool;
                string lang = root.GetString("language");
                if (!string.IsNullOrEmpty(lang)) Current.Language = lang.Trim().ToLowerInvariant();
                var skipAll = root.Get("skipAll");
                if (skipAll != null && skipAll.Kind == JsonKind.Bool) Current.SkipEverything = skipAll.Bool;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[ScenarioSettings] load failed, using defaults: " + e.Message);
            }
        }

        public void Persist()
        {
            try
            {
                Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path2));
                var sb = new StringBuilder();
                sb.Append('{')
                  .Append("\"textSpeed\":").Append(F(TextSpeedCps)).Append(',')
                  .Append("\"master\":").Append(F(MasterVolume)).Append(',')
                  .Append("\"music\":").Append(F(MusicVolume)).Append(',')
                  .Append("\"ambience\":").Append(F(AmbienceVolume)).Append(',')
                  .Append("\"sfx\":").Append(F(SfxVolume)).Append(',')
                  .Append("\"voice\":").Append(F(VoiceVolume)).Append(',')
                  .Append("\"fullscreen\":").Append(Fullscreen ? "true" : "false").Append(',')
                  .Append("\"skipAll\":").Append(SkipEverything ? "true" : "false").Append(',')
                  .Append("\"language\":\"").Append(Language).Append('"')
                  .Append('}');
                File.WriteAllText(Path2, sb.ToString());
            }
            catch (Exception e)
            {
                Debug.LogWarning("[ScenarioSettings] persist failed: " + e.Message);
            }
        }

        static float Num(JsonValue root, string key, float fallback)
        {
            var v = root.Get(key);
            return v != null && v.Kind == JsonKind.Number ? (float)v.Number : fallback;
        }

        static string F(float v) => v.ToString("R", CultureInfo.InvariantCulture);

        /// <summary>UI-string switch for the RU/EN toggle. Scenario text itself is never translated.</summary>
        public static string T(string ru, string en)
        {
            return Current != null && Current.Language == "en" ? en : ru;
        }
    }
}
