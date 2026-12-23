using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;
using Resonance.Art;

namespace Resonance.Scenario
{
    public sealed class VnView : MonoBehaviour
    {
        const float RefW = 1920f;
        const float RefH = 1080f;

        static readonly Color BgColor = new Color32(10, 13, 18, 255);
        static readonly Color PanelColor = new Color32(16, 20, 27, 235);
        static readonly Color AccentColor = new Color32(127, 209, 255, 255);
        static readonly Color TextColor = new Color32(226, 232, 240, 255);
        static readonly Color NarrationColor = new Color32(168, 178, 194, 255);
        static readonly Color DimColor = new Color32(176, 180, 192, 255);

        static readonly Dictionary<string, Color> SpeakerColors = new Dictionary<string, Color>(StringComparer.OrdinalIgnoreCase)
        {
            { "ИРЕНА", new Color32(232, 168, 124, 255) },
            { "ГЛОРИЯ", new Color32(197, 138, 241, 255) },
            { "ВЫ", new Color32(216, 222, 233, 255) },
            { "РЕМ", new Color32(143, 214, 148, 255) },
            { "САЛЬВАТОР", new Color32(120, 200, 220, 255) },
            { "НЕЗНАКОМЕЦ", new Color32(120, 200, 220, 255) },
        };

        Canvas _canvas;
        RectTransform _root;
        Image _background;
        Image _backdrop;          // persistent full-screen frame/background
        CanvasGroup _backdropGroup;
        Image _vignette;
        Button _advanceZone;

        RectTransform _portraitHolder;
        sealed class PortraitSlot
        {
            public string Key;
            public RectTransform Rt;
            public Image Img;
            public CanvasGroup Group;
            public float Cx;           // current animated horizontal anchor (0..1)
            public float TargetCx;
            public float Cy;
            public float TargetScale = 1f;
            public string SpriteKey;
            public Coroutine Anim;
        }
        readonly Dictionary<string, PortraitSlot> _slots = new Dictionary<string, PortraitSlot>();
        string _activeKey;

        RectTransform _dialoguePanel;
        RectTransform _hudBar;
        TextMeshProUGUI _nameText;
        TextMeshProUGUI _contentText;
        TextMeshProUGUI _hintText;
        CanvasGroup _dialogueGroup;

        RectTransform _menuPanel;
        VerticalLayoutGroup _menuLayout;

        RectTransform _cardPanel;
        TextMeshProUGUI _cardTitle;
        TextMeshProUGUI _cardSub;

        RectTransform _frameOverlay;
        Image _frameImage;
        TextMeshProUGUI _frameCaption;
        CanvasGroup _frameGroup;

        RectTransform _gameplayModal;
        TextMeshProUGUI _gameplayInfo;
        Button _gameplayDone;

        RectTransform _endPanel;

        TextMeshProUGUI _statusText;
        TextMeshProUGUI _toastText;

        TMP_FontAsset _font;
        Resonance.Combat.BattleViewController _battle;   // novel-hosted COMBAT overlay (Stage G2)
        VnRuntime _runtime;
        VnUi _ui;
        ScenarioResources _resources;
        AudioSource _audio;
        AudioSource _musicSource;
        AudioSource _ambienceSource;
        Coroutine _frameRoutine;
        Coroutine _toastRoutine;
        Coroutine _typeRoutine;
        Coroutine _backdropRoutine;
        string _currentBackdropId;
        bool _devMode;
        bool _rollbackMode;
        bool _devJump;            // true while a dev checkpoint replay is fast-forwarding (suppresses GP starts)
        GameObject _rollbackButton;
        float _typeCps = 42f;
        AudioClip _blipClip;
        int _blipCounter;
        string _typedPlain;

        public static VnView Instance { get; private set; }

        void Awake()
        {
            Instance = this;
            Resonance.Scenario.VnPerf.MarkOnce("vnview_awake");
        }

        // spec v2 §2 — frame probes: bisect the wake→first-visible-frame gap (Start / render boundary)
        void Start()
        {
            Resonance.Scenario.VnPerf.MarkOnce("vnview_start");
            StartCoroutine(PerfRenderProbe());
        }

        System.Collections.IEnumerator PerfRenderProbe()
        {
            // spec v2 §2: is the startup lag one long stall or a run of heavy frames?
            for (int i = 0; i < 12; i++)
            {
                yield return new UnityEngine.WaitForEndOfFrame();
                Resonance.Scenario.VnPerf.Mark("rendered_f" + i + "_fc" + Time.frameCount);
            }
        }

        void LateUpdate()
        {
            Resonance.Scenario.VnPerf.MarkOnce("vnview_first_lateupdate");
        }

        public void Build()
        {
            _font = Resources.Load<TMP_FontAsset>("Rezonance/fonts/ScenarioArial SDF");
            if (_font == null) _font = TMP_Settings.defaultFontAsset;

            _canvas = GetComponentInParent<Canvas>();
            if (_canvas == null)
            {
                var canvasGo = new GameObject("VnCanvas");
                _canvas = canvasGo.AddComponent<Canvas>();
                _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                _canvas.sortingOrder = 10;
                var scaler = canvasGo.AddComponent<CanvasScaler>();
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(RefW, RefH);
                scaler.matchWidthOrHeight = 0.5f;
                canvasGo.AddComponent<GraphicRaycaster>();
                transform.SetParent(canvasGo.transform, false);
            }
            _root = (RectTransform)transform;
            _root.anchorMin = Vector2.zero;
            _root.anchorMax = Vector2.one;
            _root.offsetMin = Vector2.zero;
            _root.offsetMax = Vector2.zero;

            _audio = gameObject.AddComponent<AudioSource>();
            _audio.playOnAwake = false;
            _audio.spatialBlend = 0f;
            _audio.volume = 0.75f;
            _musicSource = gameObject.AddComponent<AudioSource>();
            _musicSource.playOnAwake = false;
            _musicSource.loop = true;
            _musicSource.spatialBlend = 0f;
            _ambienceSource = gameObject.AddComponent<AudioSource>();
            _ambienceSource.playOnAwake = false;
            _ambienceSource.loop = true;
            _ambienceSource.spatialBlend = 0f;
            _blipClip = BuildBlipClip();

            _background = CreateImage("Background", _root, Color.white);
            _background.color = BgColor;
            Stretch(FullRect(_background.rectTransform));
            _background.raycastTarget = true;
            _advanceZone = _background.gameObject.AddComponent<Button>();
            _advanceZone.transition = Selectable.Transition.None;
            _advanceZone.onClick.AddListener(OnAdvanceClick);

            var backdropGo = new GameObject("Backdrop", typeof(RectTransform));
            backdropGo.transform.SetParent(_root, false);
            _backdrop = backdropGo.AddComponent<Image>();
            _backdrop.color = Color.white;
            _backdrop.enabled = false;
            _backdrop.raycastTarget = false;
            _backdropGroup = backdropGo.AddComponent<CanvasGroup>();
            _backdropGroup.alpha = 0f;
            _backdropGroup.blocksRaycasts = false;
            FullRect(_backdrop.rectTransform);

            _vignette = CreateImage("Vignette", _root, Color.white);
            _vignette.sprite = Sprite.Create(BuildVignette(), new Rect(0, 0, 256, 256), new Vector2(0.5f, 0.5f));
            _vignette.type = Image.Type.Sliced;
            Stretch(_vignette.rectTransform);

            BuildPortrait();
            BuildDialogue();
            BuildMenu();
            BuildCard();
            BuildFrameOverlay();
            BuildGameplayModal();
            BuildEndPanel();
            BuildHud();
        }

        void BuildPortrait()
        {
            // Cast band: full-width container; each visible member gets its own slot
            // positioned by the script's position key (far_left…far_right, extensible).
            var holder = new GameObject("PortraitHolder", typeof(RectTransform));
            holder.transform.SetParent(_root, false);
            _portraitHolder = (RectTransform)holder.transform;
            FullRect(_portraitHolder);
        }

        // Normalized cx across the band and base depth scale per position key.
        static void PositionAnchor(string pos, out float cx, out float scale)
        {
            switch (pos)
            {
                case "far_left": cx = 0.11f; scale = 0.80f; break;
                case "left": cx = 0.31f; scale = 0.90f; break;
                case "right": cx = 0.69f; scale = 0.90f; break;
                case "far_right": cx = 0.89f; scale = 0.80f; break;
                default: cx = 0.50f; scale = 1.00f; break; // center and any unknown layout key
            }
        }

        PortraitSlot GetOrCreateSlot(string key)
        {
            if (_slots.TryGetValue(key, out var existing)) return existing;
            var go = new GameObject("Portrait_" + key, typeof(RectTransform));
            go.transform.SetParent(_portraitHolder, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.62f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(560f, 820f);
            var group = go.AddComponent<CanvasGroup>();
            group.alpha = 0f;
            group.interactable = false;
            group.blocksRaycasts = false;
            var img = go.AddComponent<Image>();
            img.preserveAspect = true;
            img.raycastTarget = false;
            var slot = new PortraitSlot { Key = key, Rt = rt, Img = img, Group = group, Cx = 0.5f, Cy = 0.62f };
            _slots[key] = slot;
            return slot;
        }

        void PlacePortraitOnBaseline(PortraitSlot slot)
        {
            if (slot == null || slot.Rt == null || _root == null) return;
            float canvasH = _root.rect.height > 1f ? _root.rect.height : RefH;
            // Compensate for the depth scale around the RectTransform center so every
            // portrait's visible frame keeps the same footline above the dialogue panel.
            slot.Cy = Mathf.Clamp01(0.30f + slot.Rt.rect.height * slot.Rt.localScale.y * 0.5f / canvasH);
            slot.Rt.anchorMin = slot.Rt.anchorMax = new Vector2(slot.Cx, slot.Cy);
        }

        void FitPortraitToArtwork(PortraitSlot slot)
        {
            if (slot == null || slot.Img == null || slot.Img.sprite == null || _root == null) return;
            float canvasW = _root.rect.width > 1f ? _root.rect.width : RefW;
            float canvasH = _root.rect.height > 1f ? _root.rect.height : RefH;
            float aspect = slot.Img.sprite.rect.width / Mathf.Max(1f, slot.Img.sprite.rect.height);
            // Reserve the bottom band for dialogue. Fit the actual artwork ratio into a
            // predictable stage envelope instead of squeezing every image into 560x820.
            float maxW = Mathf.Min(760f, canvasW * 0.42f);
            float maxH = Mathf.Min(790f, canvasH * 0.74f);
            float w = Mathf.Min(maxW, maxH * aspect);
            float h = w / Mathf.Max(0.01f, aspect);
            slot.Rt.sizeDelta = new Vector2(w, h);
            PlacePortraitOnBaseline(slot);
        }

        void ApplyPortraitSprite(PortraitSlot slot, string speakerId, string emotion, string portraitResourceId)
        {
            string key = (portraitResourceId ?? string.Empty) + "|" + (speakerId ?? string.Empty) + "|" + (emotion ?? "neutral");
            if (slot.SpriteKey == key) return;
            var sprite = _resources != null ? _resources.GetPortrait(speakerId, emotion, portraitResourceId) : null;
            if (sprite == null) return;
            slot.Img.sprite = sprite;
            slot.SpriteKey = key;
        }

        /// <summary>Brings the portrait layer in line with the runtime composition;
        /// speakers outside the composition never create slots.</summary>
        void ReconcileCast(string activeSpeakerId)
        {
            if (_runtime == null) return;
            var cast = _runtime.Cast;
            var live = new HashSet<string>();
            for (int i = 0; i < cast.Count; i++)
            {
                var m = cast[i];
                string key = m.SpeakerId ?? m.Speaker;
                if (string.IsNullOrEmpty(key) || !m.Visible || !live.Add(key)) continue;
                PositionAnchor(m.Position, out float cx, out float baseScale);
                bool active = key == activeSpeakerId;
                var slot = GetOrCreateSlot(key);
                slot.TargetCx = cx;
                slot.TargetScale = baseScale * (active ? 1.06f : 1f);
                // Portraits stay fully opaque; a non-speaking member is dimmed by tint
                // instead of CanvasGroup alpha, which would let the backdrop bleed through.
                ApplyPortraitSprite(slot, m.SpeakerId, m.Emotion, m.PortraitResourceId);
                FitPortraitToArtwork(slot);
                slot.Img.color = active ? Color.white : DimColor;
                if (slot.Anim != null) StopCoroutine(slot.Anim);
                slot.Anim = StartCoroutine(SlotAnim(slot, 1f));
            }
            _activeKey = activeSpeakerId != null && live.Contains(activeSpeakerId) ? activeSpeakerId : null;

            var stale = new List<string>();
            foreach (var kv in _slots)
                if (!live.Contains(kv.Key)) stale.Add(kv.Key);
            foreach (var key in stale)
            {
                var slot = _slots[key];
                _slots.Remove(key);
                if (slot.Anim != null) StopCoroutine(slot.Anim);
                StartCoroutine(SlotOut(slot));
            }

            // Depth: smaller (farther) portraits first; the speaking one always on top.
            var order = new List<PortraitSlot>(_slots.Count);
            foreach (var kv in _slots) order.Add(kv.Value);
            order.Sort((a, b) => a.TargetScale.CompareTo(b.TargetScale));
            foreach (var s in order)
                if (s.Key != _activeKey) s.Rt.SetAsLastSibling();
            if (_activeKey != null && _slots.TryGetValue(_activeKey, out var top)) top.Rt.SetAsLastSibling();
        }

        IEnumerator SlotAnim(PortraitSlot slot, float alphaTarget)
        {
            const float dur = 0.25f;
            float t = 0f;
            float a0 = slot.Group.alpha;
            float x0 = slot.Cx;
            float s0 = slot.Rt.localScale.x;
            while (t < dur)
            {
                t += Time.deltaTime;
                float k = Mathf.Clamp01(t / dur);
                k = k * k * (3f - 2f * k);
                slot.Group.alpha = Mathf.Lerp(a0, alphaTarget, k);
                slot.Cx = Mathf.Lerp(x0, slot.TargetCx, k);
                slot.Rt.localScale = Vector3.one * Mathf.Lerp(s0, slot.TargetScale, k);
                PlacePortraitOnBaseline(slot);
                yield return null;
            }
            slot.Group.alpha = alphaTarget;
            slot.Cx = slot.TargetCx;
            slot.Rt.localScale = Vector3.one * slot.TargetScale;
            PlacePortraitOnBaseline(slot);
            slot.Anim = null;
        }

        IEnumerator SlotOut(PortraitSlot slot)
        {
            const float dur = 0.2f;
            float t = 0f;
            float a0 = slot.Group.alpha;
            while (t < dur)
            {
                t += Time.deltaTime;
                slot.Group.alpha = Mathf.Lerp(a0, 0f, Mathf.Clamp01(t / dur));
                yield return null;
            }
            if (slot.Rt != null) Destroy(slot.Rt.gameObject);
        }

        void BuildDialogue()
        {
            var panel = new GameObject("DialoguePanel", typeof(RectTransform));
            panel.transform.SetParent(_root, false);
            _dialoguePanel = (RectTransform)panel.transform;
            _dialoguePanel.anchorMin = new Vector2(0.03f, 0.02f);
            _dialoguePanel.anchorMax = new Vector2(0.97f, 0.30f);
            _dialoguePanel.offsetMin = Vector2.zero;
            _dialoguePanel.offsetMax = Vector2.zero;
            var bg = panel.AddComponent<Image>();
            bg.color = PanelColor;
            _dialogueGroup = panel.AddComponent<CanvasGroup>();
            var adv = panel.AddComponent<Button>();
            adv.transition = Selectable.Transition.None;
            adv.onClick.AddListener(OnAdvanceClick);

            var border = CreateImage("Border", _dialoguePanel, AccentColor * 0.6f);
            border.rectTransform.anchorMin = new Vector2(0, 1);
            border.rectTransform.anchorMax = new Vector2(1, 1);
            border.rectTransform.offsetMin = new Vector2(0, -3);
            border.rectTransform.offsetMax = new Vector2(0, 0);

            _nameText = CreateText("Name", _dialoguePanel, 36, TextAnchor.MiddleLeft);
            var nameRt = _nameText.rectTransform;
            nameRt.anchorMin = new Vector2(0.02f, 0.82f);
            nameRt.anchorMax = new Vector2(0.60f, 1.0f);
            nameRt.offsetMin = Vector2.zero;
            nameRt.offsetMax = Vector2.zero;

            _contentText = CreateText("Content", _dialoguePanel, 33, TextAnchor.UpperLeft);
            var contentRt = _contentText.rectTransform;
            contentRt.anchorMin = new Vector2(0.02f, 0.08f);
            contentRt.anchorMax = new Vector2(0.98f, 0.80f);
            contentRt.offsetMin = Vector2.zero;
            contentRt.offsetMax = Vector2.zero;

            _hintText = CreateText("Hint", _dialoguePanel, 26, TextAnchor.LowerRight);
            var hintRt = _hintText.rectTransform;
            hintRt.anchorMin = new Vector2(0.75f, 0.0f);
            hintRt.anchorMax = new Vector2(0.99f, 0.12f);
            hintRt.offsetMin = Vector2.zero;
            hintRt.offsetMax = Vector2.zero;
            _hintText.text = "клик / пробел >";
            _hintText.color = new Color(1, 1, 1, 0.35f);
            _hintText.fontStyle = FontStyles.Italic;
        }

        void BuildMenu()
        {
            var panel = new GameObject("MenuPanel", typeof(RectTransform));
            panel.transform.SetParent(_root, false);
            _menuPanel = (RectTransform)panel.transform;
            _menuPanel.anchorMin = new Vector2(0.20f, 0.28f);
            _menuPanel.anchorMax = new Vector2(0.80f, 0.86f);
            _menuPanel.offsetMin = Vector2.zero;
            _menuPanel.offsetMax = Vector2.zero;
            _menuLayout = panel.AddComponent<VerticalLayoutGroup>();
            _menuLayout.spacing = 14;
            _menuLayout.childForceExpandWidth = true;
            _menuLayout.childControlWidth = true;
            _menuLayout.childForceExpandHeight = false;
            _menuLayout.childControlHeight = true;
            _menuLayout.padding = new RectOffset(10, 10, 10, 10);
            var fit = panel.AddComponent<ContentSizeFitter>();
            fit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            panel.SetActive(false);
        }

        void BuildCard()
        {
            var panel = new GameObject("TitleCard", typeof(RectTransform));
            panel.transform.SetParent(_root, false);
            _cardPanel = (RectTransform)panel.transform;
            Stretch(FullRect(_cardPanel));
            var bg = panel.AddComponent<Image>();
            bg.color = new Color(0.02f, 0.03f, 0.05f, 0.94f);
            var cardAdv = panel.AddComponent<Button>();
            cardAdv.transition = Selectable.Transition.None;
            cardAdv.onClick.AddListener(OnAdvanceClick);

            _cardTitle = CreateText("CardTitle", _cardPanel, 64, TextAnchor.MiddleCenter);
            _cardTitle.rectTransform.anchorMin = new Vector2(0.04f, 0.45f);
            _cardTitle.rectTransform.anchorMax = new Vector2(0.96f, 0.65f);
            _cardTitle.rectTransform.offsetMin = Vector2.zero;
            _cardTitle.rectTransform.offsetMax = Vector2.zero;
            _cardTitle.fontStyle = FontStyles.Bold;
            _cardTitle.color = TextColor;
            _cardTitle.overflowMode = TextOverflowModes.Overflow;

            _cardSub = CreateText("CardSub", _cardPanel, 30, TextAnchor.MiddleCenter);
            _cardSub.rectTransform.anchorMin = new Vector2(0.1f, 0.35f);
            _cardSub.rectTransform.anchorMax = new Vector2(0.9f, 0.45f);
            _cardSub.rectTransform.offsetMin = Vector2.zero;
            _cardSub.rectTransform.offsetMax = Vector2.zero;
            _cardSub.color = AccentColor;
            _cardSub.fontStyle = FontStyles.Italic;

            var line = CreateImage("CardLine", _cardPanel, AccentColor);
            line.rectTransform.anchorMin = new Vector2(0.44f, 0.44f);
            line.rectTransform.anchorMax = new Vector2(0.56f, 0.445f);
            line.rectTransform.offsetMin = Vector2.zero;
            line.rectTransform.offsetMax = Vector2.zero;

            panel.SetActive(false);
        }

        void BuildFrameOverlay()
        {
            var panel = new GameObject("FrameOverlay", typeof(RectTransform));
            panel.transform.SetParent(_root, false);
            _frameOverlay = (RectTransform)panel.transform;
            _frameOverlay.anchorMin = new Vector2(0.10f, 0.16f);
            _frameOverlay.anchorMax = new Vector2(0.90f, 0.50f);
            _frameOverlay.offsetMin = Vector2.zero;
            _frameOverlay.offsetMax = Vector2.zero;
            _frameGroup = panel.AddComponent<CanvasGroup>();
            _frameGroup.alpha = 0f;
            _frameGroup.blocksRaycasts = false;

            var shell = CreateImage("Shell", _frameOverlay, new Color(0f, 0f, 0f, 0.85f));
            FullRect(shell.rectTransform);

            _frameImage = CreateImage("FrameImage", _frameOverlay, Color.white);
            _frameImage.preserveAspect = true;
            var fr = _frameImage.rectTransform;
            fr.anchorMin = new Vector2(0.01f, 0.08f);
            fr.anchorMax = new Vector2(0.99f, 1f);
            fr.offsetMin = Vector2.zero;
            fr.offsetMax = Vector2.zero;

            _frameCaption = CreateText("FrameCaption", _frameOverlay, 22, TextAnchor.MiddleCenter);
            var cr = _frameCaption.rectTransform;
            cr.anchorMin = new Vector2(0.01f, 0f);
            cr.anchorMax = new Vector2(0.99f, 0.10f);
            cr.offsetMin = Vector2.zero;
            cr.offsetMax = Vector2.zero;
            _frameCaption.fontStyle = FontStyles.Italic;
            _frameCaption.color = NarrationColor;
            _frameCaption.overflowMode = TextOverflowModes.Overflow;
            _frameCaption.textWrappingMode = TMPro.TextWrappingModes.NoWrap;
        }

        void BuildGameplayModal()
        {
            var dim = new GameObject("GameplayModal", typeof(RectTransform));
            dim.transform.SetParent(_root, false);
            _gameplayModal = (RectTransform)dim.transform;
            Stretch(FullRect(_gameplayModal));
            var dimImg = dim.AddComponent<Image>();
            dimImg.color = new Color(0f, 0f, 0f, 0.82f);

            var panel = new GameObject("Panel", typeof(RectTransform));
            panel.transform.SetParent(_gameplayModal, false);
            var prt = (RectTransform)panel.transform;
            prt.anchorMin = new Vector2(0.28f, 0.30f);
            prt.anchorMax = new Vector2(0.72f, 0.70f);
            prt.offsetMin = Vector2.zero;
            prt.offsetMax = Vector2.zero;
            var pimg = panel.AddComponent<Image>();
            pimg.color = PanelColor;

            _gameplayInfo = CreateText("Info", prt, 32, TextAnchor.UpperLeft);
            _gameplayInfo.rectTransform.anchorMin = new Vector2(0.04f, 0.15f);
            _gameplayInfo.rectTransform.anchorMax = new Vector2(0.96f, 0.92f);
            _gameplayInfo.rectTransform.offsetMin = Vector2.zero;
            _gameplayInfo.rectTransform.offsetMax = Vector2.zero;
            _gameplayInfo.color = TextColor;

            var btnGo = new GameObject("CompleteButton", typeof(RectTransform));
            btnGo.transform.SetParent(prt, false);
            var brt = (RectTransform)btnGo.transform;
            brt.anchorMin = new Vector2(0.30f, 0.03f);
            brt.anchorMax = new Vector2(0.70f, 0.13f);
            brt.offsetMin = Vector2.zero;
            brt.offsetMax = Vector2.zero;
            _gameplayDone = btnGo.AddComponent<Button>();
            var bimg = btnGo.AddComponent<Image>();
            bimg.color = new Color(AccentColor.r, AccentColor.g, AccentColor.b, 0.18f);
            var bt = CreateText("Label", brt, 30, TextAnchor.MiddleCenter);
            FullRect(bt.rectTransform);
            bt.text = "Вернуть управление новелле";
            bt.color = AccentColor;
            bt.overflowMode = TextOverflowModes.Overflow;
            bt.textWrappingMode = TMPro.TextWrappingModes.NoWrap;
            _gameplayDone.onClick.AddListener(() => _runtime?.CompleteGameplay());

            dim.SetActive(false);
        }

        void BuildEndPanel()
        {
            var panel = new GameObject("EndPanel", typeof(RectTransform));
            panel.transform.SetParent(_root, false);
            _endPanel = (RectTransform)panel.transform;
            Stretch(FullRect(_endPanel));
            var bg = panel.AddComponent<Image>();
            bg.color = new Color(0.02f, 0.03f, 0.05f, 0.96f);

            var title = CreateText("EndTitle", _endPanel, 56, TextAnchor.MiddleCenter);
            title.rectTransform.anchorMin = new Vector2(0.1f, 0.55f);
            title.rectTransform.anchorMax = new Vector2(0.9f, 0.75f);
            title.rectTransform.offsetMin = Vector2.zero;
            title.rectTransform.offsetMax = Vector2.zero;
            title.text = "Фрагмент актa окончен";
            title.fontStyle = FontStyles.Bold;
            title.color = TextColor;

            var sub = CreateText("EndSub", _endPanel, 28, TextAnchor.MiddleCenter);
            sub.rectTransform.anchorMin = new Vector2(0.15f, 0.42f);
            sub.rectTransform.anchorMax = new Vector2(0.85f, 0.55f);
            sub.rectTransform.offsetMin = Vector2.zero;
            sub.rectTransform.offsetMax = Vector2.zero;
            sub.text = "Демо-сборка на новом сценарном рантайме: JSON из ScenarioConverter читается движком напрямую.";
            sub.color = NarrationColor;

            var btn = new GameObject("RestartButton", typeof(RectTransform));
            btn.transform.SetParent(_endPanel, false);
            var brt = (RectTransform)btn.transform;
            brt.anchorMin = new Vector2(0.42f, 0.28f);
            brt.anchorMax = new Vector2(0.58f, 0.36f);
            brt.offsetMin = Vector2.zero;
            brt.offsetMax = Vector2.zero;
            var b = btn.AddComponent<Button>();
            var bimg = btn.AddComponent<Image>();
            bimg.color = new Color(AccentColor.r, AccentColor.g, AccentColor.b, 0.18f);
            var bt = CreateText("Label", brt, 30, TextAnchor.MiddleCenter);
            FullRect(bt.rectTransform);
            bt.text = "Начать заново";
            bt.color = AccentColor;
            b.onClick.AddListener(Restart);

            panel.SetActive(false);
        }

        void BuildHud()
        {
            _statusText = CreateText("Status", _root, 22, TextAnchor.UpperLeft);
            _statusText.rectTransform.anchorMin = new Vector2(0.015f, 0.955f);
            _statusText.rectTransform.anchorMax = new Vector2(0.55f, 0.995f);
            _statusText.rectTransform.offsetMin = Vector2.zero;
            _statusText.rectTransform.offsetMax = Vector2.zero;
            _statusText.color = new Color(1, 1, 1, 0.45f);

            _toastText = CreateText("Toast", _root, 26, TextAnchor.MiddleRight);
            _toastText.rectTransform.anchorMin = new Vector2(0.30f, 0.90f);
            _toastText.rectTransform.anchorMax = new Vector2(0.70f, 0.95f);
            _toastText.rectTransform.offsetMin = Vector2.zero;
            _toastText.rectTransform.offsetMax = Vector2.zero;
            _toastText.color = AccentColor;
            _toastText.fontStyle = FontStyles.Italic;
            _toastText.alpha = 0;

            var hudBar = new GameObject("HudButtons", typeof(RectTransform));
            hudBar.transform.SetParent(_root, false);
            var hrt = (RectTransform)hudBar.transform;
            _hudBar = hrt;
            hrt.anchorMin = new Vector2(0.56f, 0.955f);
            hrt.anchorMax = new Vector2(0.985f, 0.995f);
            hrt.offsetMin = Vector2.zero;
            hrt.offsetMax = Vector2.zero;
            var layout = hudBar.AddComponent<HorizontalLayoutGroup>();
            layout.spacing = 10;
            layout.childForceExpandWidth = false;
            layout.childControlWidth = true;
            layout.childForceExpandHeight = true;

            CreateHudButton(hudBar.transform, "Menu", "Меню (Esc)", "Menu (Esc)", OpenPause);
            CreateHudButton(hudBar.transform, "Save", "Сохранить", "Save", () => { if (_ui != null) _ui.OpenSaveLoad(true); });
            CreateHudButton(hudBar.transform, "Backlog", "Бэклог", "Backlog", () => { if (_ui != null) _ui.OpenBacklog(); });
            CreateHudButton(hudBar.transform, "Skip", null, null, SkipModeLabel, ToggleSkipMode);
            CreateHudButton(hudBar.transform, "Rollback", null, null, RollbackLabel, ToggleRollback);
            _rollbackButton = hudBar.transform.Find("Rollback").gameObject;
            _rollbackButton.SetActive(false);
            CreateHudButton(hudBar.transform, "Settings", "Настройки", "Settings", () => { if (_ui != null) _ui.OpenSettings(); });

            var uiGo = new GameObject("VnUiLayer", typeof(RectTransform));
            _ui = uiGo.AddComponent<VnUi>();
            _ui.Build(_root, _font);
            _ui.OnStackChanged += () =>
            {
                bool menu = _ui.IsMainMenuOpen;
                _hudBar.gameObject.SetActive(!menu);
                _dialoguePanel.gameObject.SetActive(!menu);
                _portraitHolder.gameObject.SetActive(!menu);
                if (_statusText != null) _statusText.gameObject.SetActive(!menu);
            };
        }

        void OpenPause()
        {
            if (_ui != null && _runtime != null && _runtime.Stage != VnStage.Idle) _ui.OpenPause();
        }

        string SkipModeLabel()
        {
            bool all = ScenarioSettings.Current != null && ScenarioSettings.Current.SkipEverything;
            return all ? ScenarioSettings.T("Пропуск: всё", "Skip: all")
                       : ScenarioSettings.T("Пропуск: прочит.", "Skip: seen");
        }

        public void ToggleSkipMode()
        {
            var st = ScenarioSettings.Current;
            if (st == null) { ScenarioSettings.Load(); st = ScenarioSettings.Current; }
            st.SkipEverything = !st.SkipEverything;
            st.Persist();
            ApplyLanguage();
            ShowToast(SkipModeLabel());
        }

        float _skipTimer;

        sealed class HudLabel { public TextMeshProUGUI Text; public string Ru; public string En; public System.Func<string> Dynamic; }
        readonly List<HudLabel> _hudLabels = new List<HudLabel>();

        Button CreateHudButton(Transform parent, string name, string ru, string en, Action onClick)
        {
            return CreateHudButton(parent, name, ru, en, null, onClick);
        }

        Button CreateHudButton(Transform parent, string name, string ru, string en, System.Func<string> dynamicLabel, Action onClick)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var b = go.AddComponent<Button>();
            var img = go.AddComponent<Image>();
            img.color = new Color(1, 1, 1, 0.06f);
            var t = CreateText("Label", (RectTransform)go.transform, 22, TextAnchor.MiddleCenter);
            FullRect(t.rectTransform);
            t.text = dynamicLabel != null ? dynamicLabel() : ScenarioSettings.T(ru, en);
            t.color = new Color(1, 1, 1, 0.7f);
            _hudLabels.Add(new HudLabel { Text = t, Ru = ru, En = en, Dynamic = dynamicLabel });
            var le = go.AddComponent<LayoutElement>();
            le.preferredWidth = 140;
            b.onClick.AddListener(() => onClick());
            return b;
        }

        public void ApplyLanguage()
        {
            foreach (var h in _hudLabels)
                h.Text.text = h.Dynamic != null ? h.Dynamic() : ScenarioSettings.T(h.Ru, h.En);
        }

        public void Bind(VnRuntime runtime, ScenarioResources resources, string scenarioName)
        {
            _runtime = runtime;
            _resources = resources;

            runtime.OnHeading += ShowHeading;
            runtime.OnNarration += ShowNarration;
            runtime.OnLine += ShowLine;
            runtime.OnMenu += ShowMenu;
            runtime.OnFrameCue += ShowFrameCue;
            runtime.OnSoundCue += PlaySoundCue;
            runtime.OnAudioCommand += ApplyAudioCommand;
            runtime.OnTransition += OnTransition;
            runtime.OnGameplayEnter += ShowGameplayModal;
            runtime.OnGameplayReturn += delegate { _gameplayModal.gameObject.SetActive(false); };
            // GP preflight (Stage G2): every «бой»/«приключение» node must resolve to a real
            // configuration BEFORE the player reaches it; issues are logged loudly at bind time.
            Resonance.Combat.CombatSession.ResetForTesting();
            if (runtime.Program != null)
                foreach (var issue in Resonance.Combat.CombatSession.ValidateProgram(runtime.Program))
                    UnityEngine.Debug.LogError("[RESONANCE][ГЕЙМПЛЕЙ] " + issue);
            runtime.OnCastChanged += delegate { ReconcileCast(null); };
            runtime.OnFinished += () =>
            {
                _endPanel.gameObject.SetActive(true);
                _menuPanel.gameObject.SetActive(false);
            };
            runtime.OnHeading += delegate (Stmt s) { AutoSave(); };
            _scenarioName = scenarioName;
            _statusText.text = scenarioName;

            if (ScenarioSettings.Current == null) ScenarioSettings.Load();
            var st = ScenarioSettings.Current;
            _typeCps = st.TextSpeedCps;
            ApplyVolumes();
        }

        public void ApplyTextSpeed(float cps)
        {
            _typeCps = Mathf.Max(0f, cps);
            if (_typing) CompleteTyping();
        }

        public void ApplyVolumes()
        {
            var st = ScenarioSettings.Current;
            if (st == null || _audio == null) return;
            AudioListener.volume = st.MasterVolume;
            if (_musicSource != null) _musicSource.volume = st.MusicVolume;
            if (_ambienceSource != null) _ambienceSource.volume = st.AmbienceVolume;
            _audioSfxVolume = st.SfxVolume;
        }

        float _audioSfxVolume = 0.9f;

        void AutoSave()
        {
            if (_runtime == null || _runtime.Stage == VnStage.Idle) return;
            ScenarioSaves.Save(-1, _runtime, _scenarioName);
            Resonance.Combat.CombatSession.SaveBattleSidecar();
        }

        public void ResetStage()
        {
            StopAllCoroutines();
            _typeRoutine = null;
            _backdropRoutine = null;
            _frameRoutine = null;
            _toastRoutine = null;
            _runtime = null;
            if (_battle != null) _battle.Close();
            _battle = null;
            _typing = false;
            _backdrop.enabled = false;
            _backdropGroup.alpha = 0f;
            _currentBackdropId = null;
            foreach (var kv in _slots)
            {
                if (kv.Value.Anim != null) StopCoroutine(kv.Value.Anim);
                if (kv.Value.Img != null) kv.Value.Img.sprite = null;
                if (kv.Value.Rt != null) Destroy(kv.Value.Rt.gameObject);
            }
            _slots.Clear();
            _activeKey = null;
            _cardPanel.gameObject.SetActive(false);
            _menuPanel.gameObject.SetActive(false);
            _endPanel.gameObject.SetActive(false);
            _gameplayModal.gameObject.SetActive(false);
            _frameGroup.alpha = 0f;
            _nameText.text = string.Empty;
            _contentText.text = string.Empty;
            _contentText.maxVisibleCharacters = int.MaxValue;
            if (_audio != null) _audio.Stop();
            if (_musicSource != null) _musicSource.Stop();
            if (_ambienceSource != null) _ambienceSource.Stop();
            if (_ui != null) _ui.CloseAll();
        }

        // ------------------------- presentation -------------------------

        void ShowHeading(Stmt s)
        {
            _menuPanel.gameObject.SetActive(false);
            _gameplayModal.gameObject.SetActive(false);
            // Scene (##) and branch (###) headings are structural: no name card for the player.
            // Only act-level (single #) headings get a title card.
            if (s.Level <= 1)
            {
                _cardPanel.gameObject.SetActive(true);
                _dialogueGroup.alpha = 0.15f;
                ReconcileCast(null);
                _cardTitle.text = FormatInline(s.Text);
                _cardSub.text = string.Empty;
            }
            else
            {
                _cardPanel.gameObject.SetActive(false);
                FadeToBlack(0.35f);
            }
            UpdateStatus();
        }

        void OnTransition(Stmt s)
        {
            FadeToBlack(0.3f);
        }

        void ShowNarration(Stmt s)
        {
            _cardPanel.gameObject.SetActive(false);
            _menuPanel.gameObject.SetActive(false);
            _gameplayModal.gameObject.SetActive(false);
            _dialogueGroup.alpha = 1f;
            _nameText.text = "";
            _contentText.alignment = TMPro.TextAlignmentOptions.TopLeft;
            _contentText.fontStyle = FontStyles.Italic;
            _contentText.color = NarrationColor;
            ReconcileCast(null);
            TypeLine(FormatInline(s.Text), s.Text, null);
            UpdateStatus();
        }

        void ShowLine(Stmt s)
        {
            _cardPanel.gameObject.SetActive(false);
            _menuPanel.gameObject.SetActive(false);
            _gameplayModal.gameObject.SetActive(false);
            _dialogueGroup.alpha = 1f;

            string speaker = s.SpeakerNameDisplay ?? s.Speaker ?? "";
            var color = GetSpeakerColorStatic(speaker);
            _nameText.text = speaker;
            _nameText.color = color;
            _contentText.fontStyle = FontStyles.Normal;
            _contentText.alignment = TMPro.TextAlignmentOptions.TopLeft;
            _contentText.color = TextColor;

            // Active speaker highlight. Off-composition speakers (voices, unseen NPCs)
            // never add a portrait — the script owns the visual composition via cast commands.
            ReconcileCast(string.IsNullOrEmpty(s.SpeakerId) ? s.Speaker : s.SpeakerId);
            TypeLine(FormatInline(s.Text), s.Text, speaker);
            UpdateStatus();
        }

        static bool IsVoiceOnly(string speaker)
        {
            if (string.IsNullOrEmpty(speaker)) return false;
            string u = speaker.Trim().ToUpperInvariant();
            return u.StartsWith("ГОЛОС") || u == "ТЕРМИНАЛ" || u == "ЭКРАН";
        }

        void TypeLine(string rendered, string plain, string speaker)
        {
            if (_typeRoutine != null) StopCoroutine(_typeRoutine);
            _typedPlain = plain;
            _contentText.text = rendered;
            if (_typeCps <= 4f)
            {
                _contentText.maxVisibleCharacters = int.MaxValue;
                _typing = false;
                return;
            }
            _contentText.maxVisibleCharacters = 0;
            _typing = true;
            _blipCounter = 0;
            _typeRoutine = StartCoroutine(TypingRoutine(speaker != null));
        }

        bool _typing;

        IEnumerator TypingRoutine(bool voice)
        {
            float perChar = 1f / Mathf.Max(4f, _typeCps);
            float acc = 0f;
            int shown = 0;
            int total = _contentText.textInfo.characterCount;
            while (shown < total)
            {
                acc += Time.deltaTime;
                while (acc >= perChar && shown < total)
                {
                    acc -= perChar;
                    shown++;
                    _contentText.maxVisibleCharacters = shown;
                    if (voice && (++_blipCounter % 3 == 0)) PlayBlip();
                }
                yield return null;
                total = _contentText.textInfo.characterCount;
            }
            _contentText.maxVisibleCharacters = int.MaxValue;
            _typing = false;
            _typeRoutine = null;
        }

        void CompleteTyping()
        {
            if (_typeRoutine != null) { StopCoroutine(_typeRoutine); _typeRoutine = null; }
            _contentText.maxVisibleCharacters = int.MaxValue;
            _typing = false;
        }

        void PlayBlip()
        {
            if (_blipClip == null) return;
            _audio.pitch = 1f + (_blipCounter % 5) * 0.04f;
            _audio.PlayOneShot(_blipClip, 0.25f);
            _audio.pitch = 1f;
        }

        void ShowMenu(Stmt menu, List<ChoiceDef> choices, bool reopened)
        {
            _cardPanel.gameObject.SetActive(false);
            _dialogueGroup.alpha = 0.9f;
            _menuPanel.gameObject.SetActive(true);
            _gameplayModal.gameObject.SetActive(false);
            ReconcileCast(null);

            for (int i = _menuPanel.childCount - 1; i >= 0; i--)
                DestroyImmediate(_menuPanel.GetChild(i).gameObject);

            int index = 1;
            foreach (var ch in choices)
            {
                bool seen = _runtime.IsChoiceUsed(ch.Id);
                bool locked = seen && ch.Repeat == "один_раз";
                CreateChoiceButton(ch, seen, locked, index);
                index++;
            }
            UpdateStatus();
        }

        void CreateChoiceButton(ChoiceDef ch, bool seen, bool locked, int hotkey)
        {
            var go = new GameObject("Choice_" + ch.Id, typeof(RectTransform));
            go.transform.SetParent(_menuPanel, false);
            var img = go.AddComponent<Image>();
            img.sprite = UiArt.Get("BUTTON_FRAME_NEUTRAL_ROUNDED");
            img.type = Image.Type.Sliced;
            img.color = seen ? new Color(1, 1, 1, 0.12f) : Color.white;
            var b = go.AddComponent<Button>();
            if (locked) b.interactable = false;
            else b.onClick.AddListener(() => { if (StageLockMenu()) _runtime.SelectChoice(ch); });

            var bar = CreateImage("TypeBar", (RectTransform)go.transform, ChoiceColor(ch));
            bar.rectTransform.anchorMin = new Vector2(0, 0);
            bar.rectTransform.anchorMax = new Vector2(0.006f, 1);
            bar.rectTransform.offsetMin = Vector2.zero;
            bar.rectTransform.offsetMax = Vector2.zero;

            var t = CreateText("Label", (RectTransform)go.transform, 29, TextAnchor.MiddleLeft);
            t.rectTransform.anchorMin = new Vector2(0.02f, 0);
            t.rectTransform.anchorMax = new Vector2(0.985f, 1);
            t.rectTransform.offsetMin = Vector2.zero;
            t.rectTransform.offsetMax = Vector2.zero;
            string prefix = seen ? "<s>" : "";
            string suffix = seen ? "</s>" : "";
            t.text = "<color=#7FD1FF><size=70%>" + hotkey + "</size></color>  " + prefix + FormatInline(ch.Label) + suffix;
            t.color = seen ? new Color(1, 1, 1, 0.35f) : TextColor;

            var le = go.AddComponent<LayoutElement>();
            le.preferredHeight = 66;
        }

        bool StageLockMenu() => _runtime != null && _runtime.Stage == VnStage.AwaitingChoice;

        static Color ChoiceColor(ChoiceDef ch)
        {
            switch (ch.ChoiceType)
            {
                case "ВОПРОС": return new Color32(127, 209, 255, 255);
                case "ВОПРОС_ПОДМЕНЮ": return new Color32(150, 160, 255, 255);
                case "ВОПРОС_С_ПРОДВИЖЕНИЕМ": return new Color32(150, 210, 180, 255);
                case "ДЕЙСТВИЕ": return new Color32(232, 178, 124, 255);
                case "ПРОДВИЖЕНИЕ": return new Color32(143, 214, 148, 255);
                case "ФЛИРТ": return new Color32(236, 130, 170, 255);
                default: return new Color32(180, 180, 180, 255);
            }
        }

        void ShowFrameCue(Stmt s)
        {
            _cardPanel.gameObject.SetActive(false);
            _menuPanel.gameObject.SetActive(false);
            _gameplayModal.gameObject.SetActive(false);
            _dialogueGroup.alpha = 1f;
            _nameText.text = "";
            ReconcileCast(null);
            SetBackdrop(s.CueId);
            _contentText.alignment = TMPro.TextAlignmentOptions.TopLeft;
            _contentText.fontStyle = FontStyles.Italic;
            _contentText.color = NarrationColor;
            TypeLine(FormatInline(s.Description), s.Description, null);
            UpdateStatus();
        }

        void PlaySoundCue(Stmt s)
        {
            _cardPanel.gameObject.SetActive(false);
            _menuPanel.gameObject.SetActive(false);
            _gameplayModal.gameObject.SetActive(false);
            _dialogueGroup.alpha = 1f;
            _nameText.text = "";
            ReconcileCast(null);
            var clip = _resources != null ? _resources.GetSound(s.CueId) : null;
            if (clip != null) _audio.PlayOneShot(clip, _audioSfxVolume);
            _contentText.alignment = TMPro.TextAlignmentOptions.TopLeft;
            _contentText.fontStyle = FontStyles.Italic;
            _contentText.color = NarrationColor;
            TypeLine(FormatInline(s.Description), s.Description, null);
            UpdateStatus();
        }

        void ApplyAudioCommand(Stmt s)
        {
            if (_resources == null) return;
            AudioSource src = s.AudioChannel == "music" ? _musicSource
                             : s.AudioChannel == "ambience" ? _ambienceSource
                             : _audio;
            float fade = Mathf.Max(0.01f, s.AudioFadeInMs / 1000f);
            switch (s.AudioAction)
            {
                case "play":
                case "fade_in":
                case "crossfade":
                {
                    var clip = _resources.GetSound(s.AudioResource);
                    if (clip != null)
                    {
                        src.clip = clip;
                        src.volume = s.AudioVolume;
                        if (src == _audio) src.PlayOneShot(clip);
                        else { src.loop = s.AudioLoop; src.Play(); }
                        if (s.AudioAction != "play") StartCoroutine(FadeSource(src, s.AudioVolume, fade));
                    }
                    break;
                }
                case "stop":
                case "fade_out":
                    if (src == _audio) break;
                    StartCoroutine(FadeSource(src, 0f, Mathf.Max(0.01f, s.AudioFadeOutMs / 1000f), src));
                    break;
                case "set_volume":
                    src.volume = s.AudioVolume;
                    break;
            }
        }

        void SetBackdrop(string frameId)
        {
            if (string.IsNullOrEmpty(frameId)) return;
            if (frameId == _currentBackdropId && _backdrop.enabled && _backdropGroup.alpha > 0.5f) return;
            var sprite = _resources != null ? _resources.GetFrame(frameId) : null;
            _currentBackdropId = frameId;
            if (_backdropRoutine != null) StopCoroutine(_backdropRoutine);
            if (sprite == null)
            {
                _backdropRoutine = StartCoroutine(FadeBackdrop(0f, () => _backdrop.enabled = false));
                return;
            }
            _backdrop.sprite = sprite;
            _backdrop.enabled = true;
            _backdropRoutine = StartCoroutine(FadeBackdrop(1f, null));
        }

        IEnumerator FadeBackdrop(float target, System.Action onDone)
        {
            float start = _backdropGroup.alpha;
            float t = 0f;
            const float dur = 0.6f;
            while (t < dur)
            {
                t += Time.deltaTime;
                _backdropGroup.alpha = Mathf.Lerp(start, target, Mathf.Clamp01(t / dur));
                yield return null;
            }
            _backdropGroup.alpha = target;
            _backdropRoutine = null;
            if (onDone != null) onDone();
        }

        void FadeToBlack(float seconds)
        {
            if (_frameRoutine != null) StopCoroutine(_frameRoutine);
            _frameRoutine = StartCoroutine(BlackFlash(seconds));
        }

        IEnumerator BlackFlash(float half)
        {
            var cg = _vignette.gameObject.GetComponent<CanvasGroup>();
            if (cg == null) cg = _vignette.gameObject.AddComponent<CanvasGroup>();
            float t = 0f;
            while (t < half) { t += Time.deltaTime; cg.alpha = Mathf.Clamp01(t / half); yield return null; }
            cg.alpha = 1f;
            yield return new WaitForSeconds(0.15f);
            t = 0f;
            while (t < half) { t += Time.deltaTime; cg.alpha = 1f - Mathf.Clamp01(t / half); yield return null; }
            cg.alpha = 1f;
            _frameRoutine = null;
        }

        IEnumerator FadeSource(AudioSource src, float target, float dur, AudioSource stop = null)
        {
            float start = src.volume;
            float t = 0f;
            while (t < dur)
            {
                t += Time.deltaTime;
                src.volume = Mathf.Lerp(start, target, Mathf.Clamp01(t / dur));
                yield return null;
            }
            src.volume = target;
            if (stop != null && target <= 0.001f) stop.Stop();
        }

        void ShowGameplayModal(Stmt s)
        {
            // §10.1 dev checkpoint replay: the runtime is walking through GP nodes to rebuild
            // real scenario state — sessions must NOT launch; the jump loop rewinds past them.
            if (_devJump) return;
            // COMBAT mode intercept (Stage G2): author-declared «бой» hooks whose система maps
            // to a configured combat launch the real tactical battle via CombatSession
            // (host = novel). A failed start is shown explicitly — never a silent skip.
            if (s.GameMode == "бой")
            {
                if (Resonance.Combat.CombatSession.TryStartFromNovel(s, _runtime))
                {
                    _gameplayModal.gameObject.SetActive(false);
                    if (_battle == null) _battle = new Resonance.Combat.BattleViewController();
                    _battle.OnDefeatRetry = BattleDefeatRetry;   // §70
                    _battle.OnDefeatLoad = BattleDefeatLoad;     // §70
                    _battle.Open(_root, _font, OnNovelBattleFinished);
                    return;
                }
                UnityEngine.Debug.LogError("[RESONANCE][БОЙ] " + Resonance.Combat.CombatSession.LastError);
                _gameplayModal.gameObject.SetActive(true);
                _gameplayInfo.text = "<size=36><b>БОЙ НЕ ЗАПУЩЕН</b></size>\n\n<color=#E0736B>"
                    + (Resonance.Combat.CombatSession.LastError ?? "неизвестная ошибка инициализации боя")
                    + "</color>\n\n<size=80%>Узел " + s.CueId + ", система «" + (s.GameSystem ?? "—")
                    + "». Проверьте system_map и конфигурацию боя (60_combats.json). Кнопка возврата —"
                    + " аварийный выход без боя, а не прохождение сцены.</size>";
                return;
            }
            // EXPEDITION mode intercept: author-declared «приключение» hooks with a mapped
            // expedition id launch the real adventure mode instead of the placeholder.
            if (Resonance.Expedition.ExpeditionSession.TryResolveNovelHook(s, out string expCfgId))
            {
                var view = Resonance.Expedition.ExpeditionView.Open(_runtime, expCfgId, false);
                if (view != null)
                {
                    _gameplayModal.gameObject.SetActive(false);
                    return;
                }
            }
            _gameplayModal.gameObject.SetActive(true);
            var sb = new StringBuilder();
            sb.Append("<size=40><b>ГЕЙМПЛЕЙ</b></size>\n");
            sb.Append("Режим: <color=#E8A87C>").Append(s.GameMode ?? "—").Append("</color>   ID: <color=#E8A87C>").Append(s.CueId).Append("</color>\n");
            if (!string.IsNullOrEmpty(s.GameSystem)) sb.Append("Система: <color=#8FD694>").Append(s.GameSystem).Append("</color>\n");
            sb.Append("\n").Append(FormatInline(s.Description));
            if (s.PassFlags != null && s.PassFlags.Count > 0)
                sb.Append("\n\n<size=85%>Флаги в режим: ").Append(string.Join(", ", s.PassFlags)).Append("</size>");
            if (s.TakeFlags != null && s.TakeFlags.Count > 0)
                sb.Append("\n<size=85%>Флаги из режима: ").Append(string.Join(", ", s.TakeFlags)).Append("</size>");
            sb.Append("\n\n<size=80%><i>Мини-игра подключается к этому узлу; в демке управление возвращается кнопкой.</i></size>");
            _gameplayInfo.text = sb.ToString();
        }

        void OnNovelBattleFinished()
        {
            // Battle closed by BattleViewController after CombatSession.FinishAndReturn()
            // already wrote the accepted flags into the novel runtime.
            _battle = null;
            if (_gameplayModal != null) _gameplayModal.gameObject.SetActive(false);
            _runtime?.CompleteGameplay();
            AutoSave();
        }

        // §70 — defeat-screen choices for a novel-hosted battle.
        // Retry: nothing of the defeat is applied; the novel rolls back to its autosave and
        // the still-intact battle sidecar reopens the same fight from its start position.
        void BattleDefeatRetry()
        {
            _battle = null;
            if (LoadSaved()) { ShowToast("Последняя точка восстановлена — бой можно пройти заново"); return; }
            Resonance.Combat.CombatSession.FinishAndReturn();
            if (_gameplayModal != null) _gameplayModal.gameObject.SetActive(false);
            _runtime?.CompleteGameplay();
            ShowToast("Автосейва нет — поражение засчитано по сценарию");
        }

        // Load: close the battle the scripted way (defeat consequences stand), but do NOT
        // overwrite the autosave here — the last point before the defeat stays restorable.
        void BattleDefeatLoad()
        {
            _battle = null;
            Resonance.Combat.CombatSession.FinishAndReturn();
            if (_gameplayModal != null) _gameplayModal.gameObject.SetActive(false);
            _runtime?.CompleteGameplay();
            ShowLoadScreen();
        }

        public void ShowLoadScreen()
        {
            if (_ui != null) _ui.OpenSaveLoad(false);
            else ShowToast("Меню загрузки недоступно");
        }

        public void ShowToast(string msg)
        {
            if (_toastRoutine != null) StopCoroutine(_toastRoutine);
            _toastRoutine = StartCoroutine(ToastRoutine(msg));
        }

        IEnumerator ToastRoutine(string msg)
        {
            _toastText.text = msg;
            float t = 0;
            while (t < 0.2f) { t += Time.deltaTime; _toastText.alpha = t / 0.2f; yield return null; }
            yield return new WaitForSeconds(1.2f);
            t = 0;
            while (t < 0.5f) { t += Time.deltaTime; _toastText.alpha = 1f - t / 0.5f; yield return null; }
            _toastText.alpha = 0f;
            _toastRoutine = null;
        }

        string _scenarioName = "RESONANCE";

        void ToggleDevMode()
        {
            _devMode = !_devMode;
            if (!_devMode) _rollbackMode = false;
            if (_rollbackButton != null) _rollbackButton.SetActive(_devMode);
            ApplyLanguage();
            ShowToast(_devMode ? ScenarioSettings.T("Dev mode ON · F2 — перед первым боем · F3 — перед первой экспедицией",
                                                   "Dev mode ON · F2 — before first combat · F3 — before first expedition")
                               : "Dev mode OFF");
            UpdateStatus();
        }

        string RollbackLabel()
        {
            return _rollbackMode ? ScenarioSettings.T("Откат: ВКЛ", "Rewind: ON")
                                 : ScenarioSettings.T("Откат: выкл", "Rewind: off");
        }

        void ToggleRollback()
        {
            _rollbackMode = !_rollbackMode;
            ApplyLanguage();
            ShowToast(_rollbackMode ? ScenarioSettings.T("Колесо мыши: шаг назад по истории", "Mouse wheel: step back through history")
                                    : ScenarioSettings.T("Откат колесом выключен", "Wheel rewind off"));
        }

        // ---------------- §10.1 dev checkpoints ----------------
        // F2/F3 (only in F1 dev mode) replay the WHOLE prologue on the live runtime — every real
        // SetFlag/Branch/Menu/Cast statement executes, so flags, choices, cast and history are the
        // genuine pre-scene state, not a text-only fast-forward. Menus auto-answer with the most
        // forward-reaching visible choice; intermediate gameplay nodes are skipped (their outcome
        // flags stay unset — the toast says so). The run stops ON the target GP node and then
        // rewinds one snapshot, so the screen shows the last dialog line before the scene and the
        // player triggers the combat/expedition themselves.

        int FindFirstGpStmt(bool combat)
        {
            return _runtime != null ? FindFirstGpStmtIn(_runtime, combat) : -1;
        }

        /// <summary>Index of the first GameplayEnter statement of the requested kind, using the
        /// same classification as ShowGameplayModal («бой» → combat; otherwise a resolved novel
        /// hook → expedition). -1 when absent. Static so the verify harness can assert that the
        /// shipped scenario actually has reachable checkpoints (§10.1).</summary>
        public static int FindFirstGpStmtIn(VnRuntime rt, bool combat)
        {
            var code = rt != null && rt.Program != null ? rt.Program.Code : null;
            if (code == null) return -1;
            for (int i = 0; i < code.Count; i++)
            {
                var st = code[i];
                if (st.Kind != StmtKind.GameplayEnter) continue;
                if (combat) { if (st.GameMode == "бой") return i; }
                else if (st.GameMode != "бой"
                         && Resonance.Expedition.ExpeditionSession.TryResolveNovelHook(st, out _)) return i;
            }
            return -1;
        }

        void DevJumpToFirstGp(bool combat)
        {
            string what = combat ? ScenarioSettings.T("первого боя", "the first combat")
                                 : ScenarioSettings.T("первой экспедиции", "the first expedition");
            if (!_devMode || _runtime == null) return;
            if ((_battle != null && _battle.IsOpen) || Resonance.Combat.CombatSession.Battle != null
                || Resonance.Expedition.ExpeditionSession.Active != null)
            {
                ShowToast(ScenarioSettings.T("Сначала завершите активный бой/экспедицию",
                                            "Finish the active combat/expedition first"));
                return;
            }
            int target = FindFirstGpStmt(combat);
            if (target < 0)
            {
                ShowToast(ScenarioSettings.T("Такой GP-узел не найден в сценарии",
                                            "No such gameplay node in the script"));
                return;
            }

            _devJump = true;
            bool reached, skippedGp;
            try { reached = DevReplayToGp(_runtime, target, out skippedGp); }
            finally { _devJump = false; }

            if (!reached)
            {
                ShowToast(ScenarioSettings.T("Чекпойнт «" + what + "» недостижим автовыбором",
                                            "Checkpoint (" + what + ") unreachable by auto-choices"));
                UpdateStatus();
                return;
            }
            if (_runtime.CanRewind) _runtime.Rewind(1);   // back onto the last line before the GP node
            UpdateStatus();
            ShowToast(ScenarioSettings.T("Чекпойнт: прямо перед " + what + " (строка "
                + (_runtime.Current != null ? _runtime.Current.SourceLine : 0) + ")"
                + (skippedGp ? " · промежуточные GP пропущены, их флаги не выставлены" : ""),
                "Checkpoint: just before " + what
                + (skippedGp ? " · intermediate gameplay skipped, flags unset" : "")));
        }

        /// <summary>Replays the program from entry on a live runtime until the GP statement at
        /// index `target` is reached (Stage=AwaitingGameplay, Pc==target). Menus are answered with
        /// the most forward-reaching visible choice; intermediate gameplay nodes are completed
        /// without launching sessions (skippedGp=true). Real statements execute, so flags/cast/
        /// history are genuine — §10.1 forbids a text-only fast-forward. Static and event-free so
        /// the harness can run it headless.</summary>
        public static bool DevReplayToGp(VnRuntime rt, int target, out bool skippedGp)
        {
            rt.Start(0);
            skippedGp = false;
            int guard = 0;
            while (guard++ < 20000)
            {
                var stage = rt.Stage;
                if (stage == VnStage.Finished) return false;
                if (stage == VnStage.AwaitingGameplay)
                {
                    if (rt.Pc == target) return true;
                    skippedGp = true;
                    rt.CompleteGameplay();
                    continue;
                }
                if (stage == VnStage.AwaitingChoice)
                {
                    var menu = rt.Current;
                    ChoiceDef best = null;
                    if (menu != null && menu.Choices != null)
                        foreach (var ch in menu.Choices)
                        {
                            if (ch.Guard != null && ch.Guard.Count > 0 && !rt.Evaluate(ch.Guard)) continue;
                            if (ch.Repeat == "один_раз" && rt.IsChoiceUsed(ch.Id)) continue;
                            if (best == null || ch.TargetIndex > best.TargetIndex) best = ch;
                        }
                    if (best == null) return false;
                    rt.SelectChoice(best);
                    continue;
                }
                rt.Advance();
            }
            return false;
        }

        void UpdateStatus()
        {
            if (_runtime == null) return;
            if (!_devMode)
            {
                _statusText.text = string.Empty;
                return;
            }
            var s = _runtime.Current;
            string info = s == null ? "—" : s.Kind + (s.MenuId ?? s.CueId ?? "") + " · pc=" + _runtime.Pc + " · line " + s.SourceLine;
            _statusText.text = _scenarioName + " · " + info + " · флагов: " + _runtime.Flags.Count;
        }

        static string FormatInline(string text)
        {
            if (string.IsNullOrEmpty(text)) return string.Empty;
            var sb = new StringBuilder(text.Length + 16);
            int i = 0;
            while (i < text.Length)
            {
                char c = text[i];
                if (c == '`')
                {
                    int end = text.IndexOf('`', i + 1);
                    if (end > i)
                    {
                        sb.Append("<color=#7FD1FF><noparse>").Append(text, i + 1, end - i - 1).Append("</noparse></color>");
                        i = end + 1;
                        continue;
                    }
                }
                if (c == '\n') { sb.Append("\n"); i++; continue; }
                sb.Append(c);
                i++;
            }
            return sb.ToString();
        }

        public static Color GetSpeakerColorStatic(string speaker)
        {
            if (string.IsNullOrEmpty(speaker)) return TextColor;
            string key = speaker.Trim().ToUpperInvariant();
            foreach (var kv in SpeakerColors)
                if (key.StartsWith(kv.Key, StringComparison.Ordinal)) return kv.Value;
            float hue = (Mathf.Abs(speaker.GetHashCode()) % 360) / 360f;
            return Color.HSVToRGB(hue, 0.35f, 0.92f);
        }

        // ------------------------- input -------------------------

        void OnAdvanceClick()
        {
            if (_runtime == null) return;
            if (_typing) { CompleteTyping(); return; }
            if (_runtime.Stage == VnStage.AwaitingAdvance || _runtime.Stage == VnStage.AwaitingCard)
                _runtime.Advance();
        }

        void Update()
        {
            if (Time.frameCount > 1) Resonance.Scenario.VnPerf.MarkOnce("first_responsive_frame");
            var kb = Keyboard.current;
            if (kb == null || _runtime == null) return;

            if (kb.f1Key.wasPressedThisFrame) ToggleDevMode();
            // §10.1 dev checkpoints (only active while F1 dev mode is on)
            if (_devMode && !_devJump && kb.f2Key.wasPressedThisFrame) DevJumpToFirstGp(true);
            if (_devMode && !_devJump && kb.f3Key.wasPressedThisFrame) DevJumpToFirstGp(false);

            bool modal = _ui != null && _ui.IsOpen;
            if (modal)
            {
                bool bootMenu = _ui.IsMainMenuOpen && _runtime.Stage == VnStage.Idle;
                if (kb.escapeKey.wasPressedThisFrame && !bootMenu) _ui.CloseTop();
                return;
            }
            if (kb.escapeKey.wasPressedThisFrame)
            {
                if (_typing) CompleteTyping();
                else if (_runtime.Stage != VnStage.Idle) _ui.OpenPause();
                return;
            }

            bool skipHeld = kb.leftCtrlKey.isPressed || kb.rightCtrlKey.isPressed;
            var stage = _runtime.Stage;
            if (skipHeld && (stage == VnStage.AwaitingAdvance || stage == VnStage.AwaitingCard))
            {
                if (_typing) CompleteTyping();
                bool allow = (ScenarioSettings.Current != null && ScenarioSettings.Current.SkipEverything)
                             || _runtime.CurrentWasSeen;
                if (allow)
                {
                    _skipTimer += Time.deltaTime;
                    if (_skipTimer >= 0.05f) { _skipTimer = 0f; _runtime.Advance(); }
                }
                else _skipTimer = 0f;
            }
            else _skipTimer = 0f;

            if (_devMode && _rollbackMode && stage != VnStage.Idle && stage != VnStage.Finished)
            {
                var mouse = Mouse.current;
                if (mouse != null)
                {
                    float wheel = mouse.scroll.ReadValue().y;
                    if (wheel < -1f && _runtime.CanRewind)
                    {
                        if (_typing) CompleteTyping();
                        int steps = Mathf.Max(1, Mathf.RoundToInt(Mathf.Abs(wheel) / 20f));
                        int done = _runtime.Rewind(steps);
                        if (done > 0)
                        {
                            ShowToast(ScenarioSettings.T("Откат на " + done + " назад", "Rewound " + done + " step(s)"));
                            UpdateStatus();
                        }
                    }
                }
            }

            if (kb.spaceKey.wasPressedThisFrame || kb.enterKey.wasPressedThisFrame)
            {
                if (_typing) { CompleteTyping(); }
                else if (_runtime.Stage == VnStage.AwaitingAdvance || _runtime.Stage == VnStage.AwaitingCard)
                    _runtime.Advance();
            }
            if (_runtime.Stage == VnStage.AwaitingChoice)
            {
                for (int d = 1; d <= 9; d++)
                {
                    if (WasDigitPressed(d))
                    {
                        var menu = _runtime.Current;
                        if (menu != null && menu.Choices != null)
                        {
                            var visible = new List<ChoiceDef>();
                            foreach (var ch in menu.Choices)
                            {
                                if (ch.Guard != null && ch.Guard.Count > 0 && !_runtime.Evaluate(ch.Guard)) continue;
                                visible.Add(ch);
                            }
                            if (d <= visible.Count)
                            {
                                var pick = visible[d - 1];
                                if (!(pick.Repeat == "один_раз" && _runtime.IsChoiceUsed(pick.Id)))
                                    _runtime.SelectChoice(pick);
                            }
                        }
                        break;
                    }
                }
            }
            if (kb.f5Key.wasPressedThisFrame) { SaveNow(); ShowToast("Сохранено"); }
            if (kb.f9Key.wasPressedThisFrame) { if (LoadSaved()) ShowToast("Загружено"); else ShowToast("Нет сохранения"); }
        }

        bool WasDigitPressed(int digit)
        {
            var kb = Keyboard.current;
            switch (digit)
            {
                case 1: return kb.digit1Key.wasPressedThisFrame;
                case 2: return kb.digit2Key.wasPressedThisFrame;
                case 3: return kb.digit3Key.wasPressedThisFrame;
                case 4: return kb.digit4Key.wasPressedThisFrame;
                case 5: return kb.digit5Key.wasPressedThisFrame;
                case 6: return kb.digit6Key.wasPressedThisFrame;
                case 7: return kb.digit7Key.wasPressedThisFrame;
                case 8: return kb.digit8Key.wasPressedThisFrame;
                case 9: return kb.digit9Key.wasPressedThisFrame;
                default: return false;
            }
        }

        // ------------------------- persistence -------------------------

        public void SaveNow()
        {
            if (_runtime == null) return;
            ScenarioSaves.Save(-1, _runtime, _scenarioName);
            var expActive = Resonance.Expedition.ExpeditionSession.Active;
            if (expActive != null) Resonance.Expedition.ExpeditionSaves.Save(-1, expActive);
            else Resonance.Expedition.ExpeditionSaves.Delete(-1);
            Resonance.Combat.CombatSession.SaveBattleSidecar();
        }

        public bool LoadSaved(int slot = -1)
        {
            if (_runtime == null) return false;
            if (!ScenarioSaves.TryLoad(slot, _runtime)) return false;

            if (_battle != null) _battle.Close();
            _battle = null;
            if (_gameplayModal != null) _gameplayModal.gameObject.SetActive(false);
            Resonance.Expedition.ExpeditionView.PrepareForSaveLoad(slot);
            Resonance.Combat.CombatSession.PrepareForSaveLoad(slot < 0);
            VnUi.MainMenuContinueOverride = null;
            VnUi.MainMenuCancelOverride = null;

            var expInfo = Resonance.Expedition.ExpeditionSaves.ReadInfo(slot);
            if (expInfo != null && expInfo.Status != "Completed" && expInfo.Status != "Failed")
            {
                Resonance.Combat.CombatSession.DeleteBattleSidecar();
                if (Resonance.Expedition.ExpeditionView.OpenResume(slot, _runtime) != null) return true;
            }

            // Novel-hosted battle is stored beside the autosave only; manual slots are
            // intentionally not allowed to inherit an unrelated in-memory/sidecar battle.
            if (slot < 0 && Resonance.Combat.CombatSession.TryRestoreBattle(_runtime))
            {
                if (_gameplayModal != null) _gameplayModal.gameObject.SetActive(false);
                _battle = new Resonance.Combat.BattleViewController();
                _battle.OnDefeatRetry = BattleDefeatRetry;
                _battle.OnDefeatLoad = BattleDefeatLoad;
                _battle.Open(_root, _font, OnNovelBattleFinished);
            }
            return true;
        }

        void Restart()
        {
            _endPanel.gameObject.SetActive(false);
            ScenarioBootstrap.Instance?.RestartGame();
        }

        // ------------------------- ui helpers -------------------------

        static RectTransform FullRect(RectTransform rt)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            return rt;
        }

        static RectTransform Stretch(RectTransform rt) => rt;

        static Image CreateImage(string name, Transform parent, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var img = go.AddComponent<Image>();
            img.color = color;
            img.raycastTarget = false;
            return img;
        }

        TextMeshProUGUI CreateText(string name, Transform parent, int size, TextAnchor anchor)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var t = go.AddComponent<TextMeshProUGUI>();
            if (_font != null) t.font = _font;
            t.fontSize = size;
            t.alignment = MapAnchor(anchor);
            t.color = TextColor;
            t.textWrappingMode = TMPro.TextWrappingModes.Normal;
            t.overflowMode = TextOverflowModes.Truncate;
            t.raycastTarget = false;
            t.extraPadding = true;
            return t;
        }

        static TextAlignmentOptions MapAnchor(TextAnchor a)
        {
            switch (a)
            {
                case TextAnchor.UpperLeft: return TextAlignmentOptions.TopLeft;
                case TextAnchor.UpperCenter: return TextAlignmentOptions.Top;
                case TextAnchor.UpperRight: return TextAlignmentOptions.TopRight;
                case TextAnchor.MiddleLeft: return TextAlignmentOptions.MidlineLeft;
                case TextAnchor.MiddleCenter: return TextAlignmentOptions.Midline;
                case TextAnchor.MiddleRight: return TextAlignmentOptions.MidlineRight;
                case TextAnchor.LowerLeft: return TextAlignmentOptions.BottomLeft;
                case TextAnchor.LowerCenter: return TextAlignmentOptions.Bottom;
                case TextAnchor.LowerRight: return TextAlignmentOptions.BottomRight;
                default: return TextAlignmentOptions.MidlineLeft;
            }
        }

        static AudioClip BuildBlipClip()
        {
            const int sr = 44100;
            const int len = (int)(sr * 0.05f);
            var data = new float[len];
            float freq = 620f;
            for (int i = 0; i < len; i++)
            {
                float t = (float)i / sr;
                float env = Mathf.Exp(-t * 60f);
                data[i] = Mathf.Sin(2f * Mathf.PI * freq * t) * env * 0.5f;
            }
            var clip = AudioClip.Create("Blip", len, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }

        static Texture2D BuildVignette()
        {
            const int n = 256;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false);
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float dx = (x - n * 0.5f) / (n * 0.5f);
                    float dy = (y - n * 0.5f) / (n * 0.5f);
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = Mathf.Clamp01((d - 0.62f) / 0.55f) * 0.65f;
                    tex.SetPixel(x, y, new Color(0f, 0f, 0f, a));
                }
            tex.Apply();
            return tex;
        }
    }
}
