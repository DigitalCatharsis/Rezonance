using System.Collections.Generic;
using UnityEngine;

namespace Resonance.Scenario
{
    public sealed class ResourceEntry
    {
        public string Id;
        public string Type;      // portrait | frame | sound | gameplay_integration
        public string Label;
        public string Path;      // project-relative (Assets/Rezonance/...) as produced by converter
        public string Status;
        public string SpeakerId;
        public string Emotion;
    }

    public sealed class ScenarioResources
    {
        readonly Dictionary<string, ResourceEntry> _byId = new Dictionary<string, ResourceEntry>();
        readonly Dictionary<string, ResourceEntry> _bySpeakerEmotion = new Dictionary<string, ResourceEntry>();
        readonly Dictionary<string, Object> _assetCache = new Dictionary<string, Object>();

        public IReadOnlyDictionary<string, ResourceEntry> Entries => _byId;

        public static string ResourcesRoot => "Rezonance/scenario/";

        public void LoadRegistry(TextAsset registryAsset)
        {
            _byId.Clear();
            _bySpeakerEmotion.Clear();
            if (registryAsset == null) return;
            var root = JsonValue.Parse(registryAsset.text);
            var resources = root.GetArray("resources");
            if (resources == null) return;
            foreach (var r in resources)
            {
                var e = new ResourceEntry
                {
                    Id = r.GetString("resource_id"),
                    Type = r.GetString("type"),
                    Label = r.GetString("label"),
                    Path = r.GetString("path"),
                    Status = r.GetString("status"),
                    SpeakerId = r.GetString("speaker_id"),
                    Emotion = r.GetString("emotion")
                };
                if (string.IsNullOrEmpty(e.Id)) continue;
                _byId[e.Id] = e;
                if (e.Type == "portrait" && !string.IsNullOrEmpty(e.SpeakerId) && !string.IsNullOrEmpty(e.Emotion))
                    _bySpeakerEmotion[SpeakerKey(e.SpeakerId, e.Emotion)] = e;
            }
        }

        public static string SpeakerKey(string speakerId, string emotion) => speakerId + "|" + emotion;

        public Sprite GetPortrait(string speakerId, string emotion, string portraitResourceId)
        {
            ResourceEntry explicitEntry = null;
            ResourceEntry emotionEntry = null;
            string requestedEmotion = string.IsNullOrEmpty(emotion) ? "neutral" : emotion;
            if (!string.IsNullOrEmpty(portraitResourceId)) _byId.TryGetValue(portraitResourceId, out explicitEntry);
            if (!string.IsNullOrEmpty(speakerId))
                _bySpeakerEmotion.TryGetValue(SpeakerKey(speakerId, requestedEmotion), out emotionEntry);

            bool explicitTargetsAnotherSpeaker = explicitEntry != null && !string.IsNullOrEmpty(explicitEntry.SpeakerId) &&
                !string.IsNullOrEmpty(speakerId) && explicitEntry.SpeakerId != speakerId;
            bool explicitEmotionMismatch = explicitEntry != null && !string.IsNullOrEmpty(explicitEntry.Emotion) &&
                !string.Equals(explicitEntry.Emotion, requestedEmotion, System.StringComparison.OrdinalIgnoreCase);
            ResourceEntry entry = emotionEntry != null && (explicitEntry == null || explicitTargetsAnotherSpeaker || explicitEmotionMismatch)
                ? emotionEntry : explicitEntry ?? emotionEntry;
            if (entry == null && !string.IsNullOrEmpty(speakerId))
                _bySpeakerEmotion.TryGetValue(SpeakerKey(speakerId, "neutral"), out entry);

            string tex = TryLoadTexturePath(entry, speakerId, emotion);
            return tex == null ? null : LoadSprite(tex);
        }

        string TryLoadTexturePath(ResourceEntry entry, string speakerId, string emotion)
        {
            var candidates = new List<string>();
            if (entry != null)
            {
                if (!string.IsNullOrEmpty(entry.Path)) candidates.Add(ResourcesRoot + StripExt(entry.Path));
                if (!string.IsNullOrEmpty(entry.Id))
                    candidates.Add(ResourcesRoot + "Placeholders/Characters/" + entry.Id);
            }
            if (!string.IsNullOrEmpty(speakerId))
            {
                candidates.Add(ResourcesRoot + "Placeholders/Characters/PORTRAIT_" + speakerId + "_" + (emotion ?? "neutral"));
                candidates.Add(ResourcesRoot + "Placeholders/Characters/PORTRAIT_" + speakerId + "_neutral");
            }
            foreach (var c in candidates)
            {
                if (AssetExists(c)) return c;
            }
            return null;
        }

        public Sprite GetFrame(string frameId)
        {
            if (string.IsNullOrEmpty(frameId)) return null;
            if (!_byId.TryGetValue(frameId, out var e)) return null;
            string p = ResourcesRoot + StripExt(e.Path);
            if (AssetExists(p)) return LoadSprite(p);
            return null;
        }

        Sprite LoadSprite(string resourcesPath)
        {
            if (_assetCache.TryGetValue(resourcesPath, out var cached) && cached is Sprite hit) return hit;
            var sprite = Resources.Load<Sprite>(resourcesPath);
            if (sprite == null)
            {
                var tex = Resources.Load<Texture2D>(resourcesPath);
                if (tex != null)
                    sprite = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
            }
            if (sprite != null) _assetCache[resourcesPath] = sprite;
            return sprite;
        }

        public AudioClip GetSound(string soundId)
        {
            if (string.IsNullOrEmpty(soundId)) return null;
            if (!_byId.TryGetValue(soundId, out var e)) return null;
            string p = ResourcesRoot + StripExt(e.Path);
            if (AssetExists(p)) return Load<AudioClip>(p);
            return null;
        }

        static string StripExt(string path)
        {
            if (string.IsNullOrEmpty(path)) return string.Empty;
            int dot = path.LastIndexOf('.');
            return dot > 0 ? path.Substring(0, dot) : path;
        }

        static string StripPrefix(string path)
        {
            const string ph = "Placeholders/";
            return path.StartsWith(ph) ? path.Substring(ph.Length) : path;
        }

        bool AssetExists(string resourcesPath)
        {
            if (_assetCache.TryGetValue(resourcesPath, out var cached) && cached != null) return true;
            var asset = Resources.Load<Object>(resourcesPath);
            if (asset == null) return false;
            _assetCache[resourcesPath] = asset;
            return true;
        }

        T Load<T>(string resourcesPath) where T : Object
        {
            if (_assetCache.TryGetValue(resourcesPath, out var cached) && cached is T typed) return typed;
            var asset = Resources.Load<T>(resourcesPath);
            if (asset != null) _assetCache[resourcesPath] = asset;
            return asset;
        }
    }
}
