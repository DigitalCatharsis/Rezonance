using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace Resonance.Scenario
{
    [DefaultExecutionOrder(-100)]
    public sealed class ScenarioBootstrap : MonoBehaviour
    {
        public static ScenarioBootstrap Instance { get; private set; }

        [Header("Scenario data (Resources paths)")]
        [SerializeField] private string _scenarioFolder = "Rezonance/scenario";
        [Tooltip("Оставить пустым для автоопределения: берётся TextAsset с полем content[]")]
        [SerializeField] private string _scenarioAssetName = "";
        [SerializeField] private string _registryAssetName = "";

        [Header("Presentation")]
        [SerializeField] private string _displayName = "RESONANCE · ACT I · DEMO";
        [Tooltip("Сразу показать главное меню вместо автостарта сцены")]
        [SerializeField] private bool _mainMenuOnStart = true;

        public VnRuntime Runtime { get; private set; }
        public ScenarioProgram Program { get; private set; }
        public ScenarioResources Resources2 { get; private set; }
        public VnView View { get; private set; }
        public List<string> LoadErrors { get; } = new List<string>();
        public string GameTitle => _displayName;
        public string ScenarioLabel { get; private set; }

        void Awake()
        {
            Instance = this;
            VnPerf.Start("scenario_bootstrap");
            ScenarioSettings.Load();
            EnsureEventSystem();
            VnPerf.Mark("settings+eventsystem");
            LoadAndStart();
            VnPerf.Mark("load_and_start_total");
        }

        public void RestartGame()
        {
            if (View != null && Program != null && Resources2 != null)
            {
                Runtime = new VnRuntime(Program);
                Runtime.OnFinished += () => Debug.Log("[ScenarioBootstrap] scenario finished");
                View.ResetStage();
                View.Bind(Runtime, Resources2, _displayName);
                Runtime.Start(Program.EntryPoint);
                return;
            }
            Runtime = null;
            LoadAndStart();
        }

        /// <summary>Новая игра: чистый прогон текущего загруженного сценария.</summary>
        public void StartNewGame()
        {
            // Drop detached mode runtimes before binding a fresh novel runtime. Preserve
            // named save slots; only transient autosaves/sidecars and campaign meta reset.
            VnUi.MainMenuContinueOverride = null;
            VnUi.MainMenuCancelOverride = null;
            Resonance.Combat.CombatSession.AbandonFromMainMenu();
            Resonance.Expedition.ExpeditionView.AbandonForNewGame();
            Resonance.State.GameStateMeta.ResetForNewGame();
            ScenarioSaves.Delete(-1);
            RestartGame();
        }

        void LoadAndStart()
        {
            LoadErrors.Clear();
            var assets = Resources.LoadAll<TextAsset>(_scenarioFolder);
            VnPerf.Mark("resources_loadall_scenario");
            TextAsset scenarioAsset = null;
            TextAsset registryAsset = null;

            foreach (var a in assets)
            {
                if (string.IsNullOrEmpty(a.text)) continue;
                bool isRegistry = a.name.Contains("RESOURCE_REGISTRY");
                if (!string.IsNullOrEmpty(_registryAssetName) && a.name == _registryAssetName) registryAsset = a;
                if (!string.IsNullOrEmpty(_scenarioAssetName) && a.name == _scenarioAssetName) scenarioAsset = a;
                if (registryAsset == null && isRegistry) registryAsset = a;
            }
            var candidates = new List<TextAsset>();
            foreach (var a in assets)
            {
                if (scenarioAsset != null) break;
                if (a.name.Contains("VALIDATION") || a.name.Contains("RESOURCE_REGISTRY")) continue;
                if (a.text != null && a.text.Contains("\"content\"")) candidates.Add(a);
            }
            if (candidates.Count > 0) scenarioAsset = candidates[0];
            if (!string.IsNullOrEmpty(_scenarioAssetName) && scenarioAsset == null)
                Debug.LogError("[ScenarioBootstrap] _scenarioAssetName='" + _scenarioAssetName +
                    "' not found under Resources/" + _scenarioFolder);
            else if (string.IsNullOrEmpty(_scenarioAssetName) && candidates.Count > 1)
            {
                var names = new List<string>();
                foreach (var c in candidates) names.Add(c.name);
                Debug.LogError("[ScenarioBootstrap] НЕСКОЛЬКО сценариев в Resources/" + _scenarioFolder +
                    " (" + string.Join(", ", names.ToArray()) + ") — выбран первый '" + candidates[0].name +
                    "'. Задайте _scenarioAssetName явно, иначе загрузка неоднозначна.");
            }

            if (scenarioAsset == null)
            {
                LoadErrors.Add("No scenario TextAsset found under Resources/" + _scenarioFolder);
                Debug.LogError("[ScenarioBootstrap] " + LoadErrors[0]);
                return;
            }

            JsonValue root;
            try
            {
                root = JsonValue.Parse(scenarioAsset.text);
            }
            catch (System.Exception e)
            {
                LoadErrors.Add("Scenario JSON parse failed: " + e.Message);
                Debug.LogError("[ScenarioBootstrap] " + LoadErrors[0]);
                return;
            }
            VnPerf.Mark("scenario_json_parse");

            Program = ScenarioCompiler.Compile(root);
            VnPerf.Mark("scenario_compile");
            // version evidence in the console: the JSON header pins the md master's sha256
            {
                int hdr = scenarioAsset.text.IndexOf("source.sha256");
                string tail = "no sha header";
                if (hdr >= 0)
                {
                    string raw = scenarioAsset.text.Substring(hdr, System.Math.Min(hdr + 110, scenarioAsset.text.Length) - hdr);
                    tail = raw.Replace("\n", " ").Replace("\r", " ").Replace(" ", "");
                }
                Debug.Log("[ScenarioBootstrap] scenario='" + scenarioAsset.name + "' " + tail);
            }
            foreach (var err in Program.Errors) LoadErrors.Add(err);
            if (Program.Errors.Count > 0)
                Debug.LogWarning("[ScenarioBootstrap] compiler notes: " + string.Join(" | ", Program.Errors));

            Resources2 = new ScenarioResources();
            if (registryAsset != null) Resources2.LoadRegistry(registryAsset);
            else Debug.LogWarning("[ScenarioBootstrap] resource registry not found; portraits/frames/sounds will be skipped");
            VnPerf.Mark("registry_load");

            var go = new GameObject("VnView", typeof(RectTransform));
            go.transform.SetParent(transform, false);
            View = go.AddComponent<VnView>();
            View.Build();
            VnPerf.Mark("vnview_build");

            Runtime = new VnRuntime(Program);
            Runtime.OnFinished += () => Debug.Log("[ScenarioBootstrap] scenario finished");
            View.Bind(Runtime, Resources2, _displayName);
            ScenarioLabel = scenarioAsset.name;
            if (_mainMenuOnStart)
            {
                var ui = UnityEngine.Object.FindAnyObjectByType<VnUi>();
                if (ui != null) ui.OpenMainMenu();
                else Runtime.Start(Program.EntryPoint);
            }
            else
                Runtime.Start(Program.EntryPoint);
            VnPerf.Mark("bind_and_start");
        }

        void EnsureEventSystem()
        {
            if (UnityEngine.Object.FindAnyObjectByType<EventSystem>() != null) return;
            var es = new GameObject("EventSystem");
            es.transform.SetParent(transform, false);
            es.AddComponent<EventSystem>();
            es.AddComponent<InputSystemUIInputModule>();
        }

        // ---------- helpers for automated verification ----------

        public void TestAdvance(int times)
        {
            for (int i = 0; i < times; i++)
                if (Runtime.Stage == VnStage.AwaitingAdvance || Runtime.Stage == VnStage.AwaitingCard)
                    Runtime.Advance();
        }

        public bool TestSelectChoice(string choiceId)
        {
            if (Runtime.Stage != VnStage.AwaitingChoice || Runtime.Current == null) return false;
            foreach (var ch in Runtime.Current.Choices)
                if (ch.Id == choiceId)
                {
                    Runtime.SelectChoice(ch);
                    return true;
                }
            return false;
        }
    }
}
