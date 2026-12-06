using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Resonance.Scenario
{
    public enum VnStage
    {
        Idle,
        AwaitingAdvance,
        AwaitingCard,
        AwaitingChoice,
        AwaitingGameplay,
        Finished
    }

    public sealed class HistoryEntry
    {
        public StmtKind Kind;
        public string Speaker;
        public string Text;
        public int SourceLine;
    }

    /// <summary>One portrait slot in the scene composition (visual state, not story state).</summary>
    public sealed class CastState
    {
        public string SpeakerId;
        public string Speaker;
        public string Position;
        public bool Visible;
        public string Emotion;
        public string PortraitResourceId;

        public CastState Clone() => new CastState
        {
            SpeakerId = SpeakerId,
            Speaker = Speaker,
            Position = Position,
            Visible = Visible,
            Emotion = Emotion,
            PortraitResourceId = PortraitResourceId,
        };
    }

    /// <summary>Full rewindable state captured at a player-facing statement.</summary>
    public sealed class RuntimeSnapshot
    {
        public int Pc;
        public int HistoryCount;
        public Dictionary<string, object> Flags;
        public List<string> Used;
        public List<string> MenuStack;
        public List<CastState> Cast;
    }

    public sealed class VnRuntime
    {
        readonly ScenarioProgram _program;
        public ScenarioProgram Program => _program;   // GP preflight (CombatSession.ValidateProgram)
        readonly Dictionary<string, object> _flags = new Dictionary<string, object>();
        readonly HashSet<string> _usedChoices = new HashSet<string>();
        readonly List<string> _menuStack = new List<string>();
        readonly List<HistoryEntry> _history = new List<HistoryEntry>();
        readonly HashSet<int> _seenLines = new HashSet<int>();
        readonly List<RuntimeSnapshot> _snapshots = new List<RuntimeSnapshot>();
        readonly List<CastState> _cast = new List<CastState>();

        int _pc;
        Stmt _current;

        public VnStage Stage { get; private set; } = VnStage.Idle;
        public Stmt Current => _current;
        /// <summary>True while the statement just shown was already visited earlier in this run/save-history.</summary>
        public bool CurrentWasSeen { get; private set; }
        public IReadOnlyDictionary<string, object> Flags => _flags;
        public IReadOnlyList<HistoryEntry> History => _history;
        public IReadOnlyList<CastState> Cast => _cast;
        public string LastError { get; private set; }

        public event Action<Stmt> OnHeading;
        public event Action<Stmt> OnNarration;
        public event Action<Stmt> OnLine;
        public event Action<Stmt, List<ChoiceDef>, bool> OnMenu; // menu, visible choices, wasReturnedTo
        public event Action<Stmt> OnFrameCue;
        public event Action<Stmt> OnSoundCue;
        public event Action<Stmt> OnAudioCommand;
        public event Action<Stmt> OnGameplayEnter;
        public event Action<Stmt> OnGameplayReturn;
        public event Action<string, object> OnFlagChanged;
        public event Action<Stmt> OnTransition;
        public event Action OnCastChanged;
        public event Action OnFinished;

        public VnRuntime(ScenarioProgram program)
        {
            _program = program;
        }

        public void Start(int entryPoint = 0)
        {
            _pc = entryPoint;
            _history.Clear();
            _seenLines.Clear();
            _snapshots.Clear();
            _cast.Clear();
            ActLabel = null;
            Run();
        }

        public void RestartTo(int pc, IEnumerable<KeyValuePair<string, object>> flags, IEnumerable<string> usedChoices,
                              IEnumerable<string> menuStack = null, IEnumerable<HistoryEntry> history = null,
                              IEnumerable<CastState> cast = null)
        {
            _flags.Clear();
            if (flags != null)
                foreach (var kv in flags) _flags[kv.Key] = kv.Value;
            _usedChoices.Clear();
            if (usedChoices != null)
                foreach (var id in usedChoices) _usedChoices.Add(id);
            _menuStack.Clear();
            if (menuStack != null)
                foreach (var id in menuStack) _menuStack.Add(id);
            _history.Clear();
            if (history != null)
                foreach (var h in history) _history.Add(h);
            _seenLines.Clear();
            foreach (var h in _history)
                if (h.SourceLine > 0) _seenLines.Add(h.SourceLine);
            _snapshots.Clear();
            _cast.Clear();
            if (cast != null)
                foreach (var c in cast) _cast.Add(c.Clone());
            ActLabel = null;
            for (int i = _history.Count - 1; i >= 0; i--)
                if (_history[i].Kind == StmtKind.Heading) { ActLabel = _history[i].Text; break; }
            _current = null;
            LastError = null;
            _pc = pc;
            int restoredCount = _history.Count;
            Run();
            // Run() re-shows the current stmt; drop the duplicate record the restored history already holds.
            if (restoredCount > 0 && _history.Count > restoredCount)
                _history.RemoveAt(_history.Count - 1);
        }

        public string ActLabel { get; private set; }

        public int Pc => _pc;
        public IEnumerable<string> UsedChoices => _usedChoices;

        public void Advance()
        {
            if (Stage == VnStage.AwaitingAdvance || Stage == VnStage.AwaitingCard)
            {
                _pc++;
                Run();
            }
        }

        public void SelectChoice(ChoiceDef choice)
        {
            if (Stage != VnStage.AwaitingChoice || _current == null || _current.Kind != StmtKind.Menu) return;
            if (!_usedChoices.Add(choice.Id) && IsOnce(choice))
            {
                return; // already consumed
            }
            _menuStack.Add(_current.MenuId);
            if (choice.TargetIndex < 0)
            {
                LastError = $"Choice {choice.Id} has unresolved target '{choice.TargetRaw}'";
                _pc++;
                Run();
                return;
            }
            _pc = choice.TargetIndex;
            Run();
        }

        public void CompleteGameplay()
        {
            if (Stage != VnStage.AwaitingGameplay) return;
            _pc++;
            Run();
        }

        static bool IsOnce(ChoiceDef ch) => ch.Repeat == "один_раз";

        void Run()
        {
            while (true)
            {
                if (_pc < 0 || _pc >= _program.Code.Count) { Finish(); return; }
                var s = _program.Code[_pc];
                switch (s.Kind)
                {
                    case StmtKind.End:
                        Finish();
                        return;

                    case StmtKind.Heading:
                        if (s.Level <= 1) PushSnapshot();
                        _current = s;
                        Record(s, null, s.Text);
                        if (s.Level <= 1) ActLabel = s.Text;
                        Stage = VnStage.AwaitingCard;
                        OnHeading?.Invoke(s);
                        // Structural headings (## scene, ### branch) are invisible to the player:
                        // do not stop for an extra advance press.
                        if (s.Level > 1) { _pc++; break; }
                        return;

                    case StmtKind.Narration:
                        PushSnapshot();
                        _current = s;
                        Record(s, null, s.Text);
                        Stage = VnStage.AwaitingAdvance;
                        OnNarration?.Invoke(s);
                        return;

                    case StmtKind.Line:
                        PersistLineEmotion(s);
                        PushSnapshot();
                        _current = s;
                        Record(s, s.SpeakerNameDisplay ?? s.Speaker, s.Text);
                        Stage = VnStage.AwaitingAdvance;
                        OnLine?.Invoke(s);
                        return;

                    case StmtKind.SetFlag:
                        SetFlag(s.FlagName, s.FlagValue, s.FlagValueType);
                        _pc++;
                        break;

                    case StmtKind.Jump:
                        if (s.TargetIndex < 0)
                        {
                            LastError = $"Unresolved transition '{s.TargetRaw}' at line {s.SourceLine}";
                            _pc++;
                            break;
                        }
                        OnTransition?.Invoke(s);
                        _pc = s.TargetIndex;
                        break;

                    case StmtKind.Return:
                        DoReturn(s);
                        break;

                    case StmtKind.Branch:
                        _pc = Evaluate(s.Clauses) ? _pc + 1 : s.ElseIndex;
                        break;

                    case StmtKind.FrameCue:
                        PushSnapshot();
                        _current = s;
                        Record(s, null, s.Description);
                        Stage = VnStage.AwaitingAdvance;
                        OnFrameCue?.Invoke(s);
                        return;

                    case StmtKind.SoundCue:
                        PushSnapshot();
                        _current = s;
                        Record(s, null, s.Description);
                        Stage = VnStage.AwaitingAdvance;
                        OnSoundCue?.Invoke(s);
                        return;

                    case StmtKind.AudioCommand:
                        OnAudioCommand?.Invoke(s);
                        _pc++;
                        break;

                    case StmtKind.GameplayEnter:
                        PushSnapshot();
                        _current = s;
                        Stage = VnStage.AwaitingGameplay;
                        OnGameplayEnter?.Invoke(s);
                        return;

                    case StmtKind.GameplayExit:
                        OnGameplayReturn?.Invoke(s);
                        _pc++;
                        break;

                    case StmtKind.Cast:
                        ApplyCast(s);
                        _pc++;
                        break;

                    case StmtKind.Menu:
                        ShowMenu(s);
                        return;

                    default:
                        _pc++;
                        break;
                }
            }
        }

        void ShowMenu(Stmt menu)
        {
            _current = menu;
            Stage = VnStage.AwaitingChoice;
            var visible = VisibleChoices(menu);
            if (!HasSelectable(visible))
            {
                LastError = $"Menu {menu.MenuId} has no available choices; skipping";
                _pc++;
                Run();
                return;
            }
            PushSnapshot();
            OnMenu?.Invoke(menu, visible, false);
        }

        List<ChoiceDef> VisibleChoices(Stmt menu)
        {
            var visible = new List<ChoiceDef>();
            foreach (var ch in menu.Choices)
            {
                if (ch.Guard != null && ch.Guard.Count > 0 && !Evaluate(ch.Guard)) continue;
                visible.Add(ch);
            }
            return visible;
        }

        // A menu with no clickable choice left (all один_раз consumed) falls through to its
        // next statement — the built-in exit for submenus made only of one-time actions.
        bool HasSelectable(List<ChoiceDef> visible)
        {
            foreach (var ch in visible)
                if (!(IsOnce(ch) && IsChoiceUsed(ch.Id))) return true;
            return false;
        }

        static string CastKey(CastMemberDef m) =>
            string.IsNullOrEmpty(m.SpeakerId) ? m.Speaker : m.SpeakerId;

        /// <summary>
        /// Applies a cast command. "set" resets the whole composition; "update" merges
        /// atomically: all member changes are staged on a copy, the final layout is validated
        /// (no two visible members on one position) and only then committed. Positions belong
        /// to the script — the engine never auto-rearranges.
        /// </summary>
        void ApplyCast(Stmt s)
        {
            if (s.Cast == null || s.Cast.Count == 0) return;
            if (!s.CastIsUpdate)
            {
                _cast.Clear();
                foreach (var m in s.Cast)
                {
                    _cast.Add(new CastState
                    {
                        SpeakerId = CastKey(m),
                        Speaker = m.Speaker,
                        Position = string.IsNullOrEmpty(m.Position) ? "center" : m.Position,
                        Visible = m.Visible ?? true,
                        Emotion = string.IsNullOrEmpty(m.Emotion) ? "neutral" : m.Emotion,
                        PortraitResourceId = m.PortraitResourceId,
                    });
                }
                OnCastChanged?.Invoke();
                return;
            }

            var candidate = new List<CastState>(_cast.Count);
            foreach (var c in _cast) candidate.Add(c.Clone());
            foreach (var m in s.Cast)
            {
                string key = CastKey(m);
                CastState existing = null;
                for (int i = 0; i < candidate.Count; i++)
                    if (candidate[i].SpeakerId == key) { existing = candidate[i]; break; }
                if (existing == null)
                {
                    if (string.IsNullOrEmpty(m.Position))
                    {
                        LastError = $"Cast update introduces '{key}' without a position (line {s.SourceLine})";
                        return;
                    }
                    existing = new CastState { SpeakerId = key, Speaker = m.Speaker, Position = m.Position,
                        Emotion = string.IsNullOrEmpty(m.Emotion) ? "neutral" : m.Emotion };
                    candidate.Add(existing);
                }
                if (!string.IsNullOrEmpty(m.Position)) existing.Position = m.Position;
                if (m.Visible.HasValue) existing.Visible = m.Visible.Value;
                // Emotion is only overwritten when the command carries one — hiding/re-showing
                // a member keeps its last known emotional state.
                if (!string.IsNullOrEmpty(m.Emotion)) existing.Emotion = m.Emotion;
                if (m.PortraitResourceId != null) existing.PortraitResourceId = m.PortraitResourceId;
            }
            var used = new HashSet<string>();
            foreach (var c in candidate)
            {
                if (!c.Visible) continue;
                if (!used.Add(c.Position))
                {
                    LastError = $"Cast update conflict: two visible members on position '{c.Position}' (line {s.SourceLine})";
                    return;
                }
            }
            _cast.Clear();
            _cast.AddRange(candidate);
            OnCastChanged?.Invoke();
        }

        /// <summary>Dialogue emotion persists on the visible member so a later re-appearance
        /// uses it instead of resetting to neutral. Off-composition speakers never gain a slot here.</summary>
        void PersistLineEmotion(Stmt s)
        {
            string key = string.IsNullOrEmpty(s.SpeakerId) ? s.Speaker : s.SpeakerId;
            if (string.IsNullOrEmpty(key)) return;
            for (int i = 0; i < _cast.Count; i++)
            {
                var c = _cast[i];
                if (c.SpeakerId != key || !c.Visible) continue;
                if (!string.IsNullOrEmpty(s.Emotion)) c.Emotion = s.Emotion;
                if (!string.IsNullOrEmpty(s.PortraitResourceId)) c.PortraitResourceId = s.PortraitResourceId;
                return;
            }
        }

        public CastState FindCastMember(string speakerId)
        {
            if (string.IsNullOrEmpty(speakerId)) return null;
            for (int i = 0; i < _cast.Count; i++)
                if (_cast[i].SpeakerId == speakerId) return _cast[i];
            return null;
        }

        void DoReturn(Stmt s)
        {
            string target = (s.TargetRaw ?? string.Empty).Trim();
            if (target == "родительское_меню" || target.Length == 0)
            {
                if (_menuStack.Count > 0)
                {
                    string id = _menuStack[_menuStack.Count - 1];
                    _menuStack.RemoveAt(_menuStack.Count - 1);
                    if (_program.MenuById.TryGetValue(id, out int idx))
                    {
                        _pc = idx;
                        OpenMenuAgain(idx);
                        return;
                    }
                }
                LastError = "Return to parent menu with empty stack";
                _pc++;
                return;
            }

            if (_program.MenuById.TryGetValue(target, out int menuIdx))
            {
                int pos = _menuStack.LastIndexOf(target);
                if (pos >= 0) _menuStack.RemoveRange(pos, _menuStack.Count - pos);
                _pc = menuIdx;
                OpenMenuAgain(menuIdx);
                return;
            }

            int headingIdx = ScenarioCompiler.ResolveHeading(_program, target);
            if (headingIdx >= 0) { _pc = headingIdx; return; }

            LastError = $"Unresolved return target '{target}' at line {s.SourceLine}";
            _pc++;
        }

        void OpenMenuAgain(int menuIdx)
        {
            var menu = _program.Code[menuIdx];
            _current = menu;
            Stage = VnStage.AwaitingChoice;
            var visible = VisibleChoices(menu);
            if (!HasSelectable(visible))
            {
                // All один_раз consumed: return to the nearest ancestor menu that still has a
                // clickable choice — declared parent chain from the JSON first, then the
                // navigation stack. Falling through the code would replay the branch text
                // that follows the menu block.
                string pid = menu.MenuParent;
                while (!string.IsNullOrEmpty(pid) && _program.MenuById.TryGetValue(pid, out int ancIdx))
                {
                    var anc = _program.Code[ancIdx];
                    var ancVisible = VisibleChoices(anc);
                    if (HasSelectable(ancVisible))
                    {
                        int pos = _menuStack.LastIndexOf(pid);
                        if (pos >= 0) _menuStack.RemoveRange(pos, _menuStack.Count - pos);
                        _pc = ancIdx;
                        _current = anc;
                        Stage = VnStage.AwaitingChoice;
                        PushSnapshot();
                        OnMenu?.Invoke(anc, ancVisible, true);
                        return;
                    }
                    pid = anc.MenuParent;
                }
                while (_menuStack.Count > 0)
                {
                    string stackId = _menuStack[_menuStack.Count - 1];
                    _menuStack.RemoveAt(_menuStack.Count - 1);
                    if (_program.MenuById.TryGetValue(stackId, out int stackIdx)
                        && HasSelectable(VisibleChoices(_program.Code[stackIdx])))
                    {
                        _pc = stackIdx;
                        OpenMenuAgain(stackIdx);
                        return;
                    }
                }
                _pc = menuIdx + 1;
                Run();
                return;
            }
            PushSnapshot();
            OnMenu?.Invoke(menu, visible, true);
        }

        void PushSnapshot()
        {
            var castCopy = new List<CastState>(_cast.Count);
            foreach (var c in _cast) castCopy.Add(c.Clone());
            _snapshots.Add(new RuntimeSnapshot
            {
                Pc = _pc,
                HistoryCount = _history.Count,
                Flags = new Dictionary<string, object>(_flags),
                Used = new List<string>(_usedChoices),
                MenuStack = new List<string>(_menuStack),
                Cast = castCopy,
            });
        }

        public bool CanRewind => _snapshots.Count > 1;
        public int SnapshotCount => _snapshots.Count;

        /// <summary>Dev-mode rewind: steps back over player-facing statements, restoring
        /// flags, consumed choices, menu stack and history exactly as they were at that point.</summary>
        public int Rewind(int steps)
        {
            int done = 0;
            while (done < steps && _snapshots.Count > 1)
            {
                _snapshots.RemoveAt(_snapshots.Count - 1);
                var target = _snapshots[_snapshots.Count - 1];
                _snapshots.RemoveAt(_snapshots.Count - 1);
                RestoreSnapshot(target);
                done++;
            }
            return done;
        }

        void RestoreSnapshot(RuntimeSnapshot s)
        {
            _flags.Clear();
            foreach (var kv in s.Flags) _flags[kv.Key] = kv.Value;
            _usedChoices.Clear();
            foreach (var id in s.Used) _usedChoices.Add(id);
            _menuStack.Clear();
            foreach (var id in s.MenuStack) _menuStack.Add(id);
            _cast.Clear();
            if (s.Cast != null)
                foreach (var c in s.Cast) _cast.Add(c.Clone());
            OnCastChanged?.Invoke();
            if (s.HistoryCount < _history.Count) _history.RemoveRange(s.HistoryCount, _history.Count - s.HistoryCount);
            _seenLines.Clear();
            foreach (var h in _history)
                if (h.SourceLine > 0) _seenLines.Add(h.SourceLine);
            ActLabel = null;
            for (int i = _history.Count - 1; i >= 0; i--)
                if (_history[i].Kind == StmtKind.Heading) { ActLabel = _history[i].Text; break; }
            _current = null;
            LastError = null;
            _pc = s.Pc;
            Run();
        }

        public bool IsChoiceUsed(string id) => id != null && _usedChoices.Contains(id);

        /// <summary>Flag written back by an external gameplay mode (expedition/mini-combat)
        /// before CompleteGameplay. Value is parsed like scenario JSON scalars.</summary>
        public void SetExternalFlag(string name, string raw)
        {
            if (string.IsNullOrEmpty(name)) return;
            raw = raw ?? string.Empty;
            var kind = JsonKind.String;
            if (raw == "true" || raw == "false") kind = JsonKind.Bool;
            else if (double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out _)) kind = JsonKind.Number;
            SetFlag(name, raw, kind);
        }

        void SetFlag(string name, string value, JsonKind valueType)
        {
            if (string.IsNullOrEmpty(name)) return;
            object stored;
            switch (valueType)
            {
                case JsonKind.Bool: stored = string.Equals(value, "true", StringComparison.OrdinalIgnoreCase); break;
                case JsonKind.Number:
                    double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double d);
                    stored = d;
                    break;
                default: stored = value; break;
            }
            _flags[name] = stored;
            OnFlagChanged?.Invoke(name, stored);
        }

        public bool Evaluate(List<Clause> clauses)
        {
            if (clauses == null || clauses.Count == 0) return true;
            bool result = false;
            string pendingJoin = null;
            for (int i = 0; i < clauses.Count; i++)
            {
                var c = clauses[i];
                bool cur = EvaluateSingle(c);
                if (i == 0) result = cur;
                else if (pendingJoin == "OR") result = result || cur;
                else result = result && cur; // AND default
                pendingJoin = c.JoinNext;
            }
            return result;
        }

        bool EvaluateSingle(Clause c)
        {
            _flags.TryGetValue(c.Flag ?? string.Empty, out object flagValue);
            if (flagValue == null)
            {
                switch (c.Op)
                {
                    case "!=": return !string.IsNullOrEmpty(c.Value);
                    case "=":
                    case "==": return string.IsNullOrEmpty(c.Value);
                    default: return false;
                }
            }
            if (!FlagValue.TryCompare(flagValue, c, out int cmp)) return false;
            switch (c.Op)
            {
                case "=":
                case "==": return cmp == 0;
                case "!=": return cmp != 0;
                case ">": return cmp > 0;
                case "<": return cmp < 0;
                case ">=": return cmp >= 0;
                case "<=": return cmp <= 0;
                default: return false;
            }
        }

        void Record(Stmt s, string speaker, string text)
        {
            CurrentWasSeen = s.SourceLine > 0 && _seenLines.Contains(s.SourceLine);
            if (s.SourceLine > 0) _seenLines.Add(s.SourceLine);
            _history.Add(new HistoryEntry
            {
                Kind = s.Kind,
                Speaker = speaker,
                Text = text,
                SourceLine = s.SourceLine
            });
        }

        void Finish()
        {
            Stage = VnStage.Finished;
            _current = null;
            OnFinished?.Invoke();
        }

        // ---- snapshot for persistence ----
        public string ExportState()
        {
            var sb = new StringBuilder();
            sb.Append("{\"pc\":").Append(_pc).Append(",\"flags\":{");
            bool first = true;
            foreach (var kv in _flags)
            {
                if (!first) sb.Append(',');
                first = false;
                sb.Append('"').Append(Escape(kv.Key)).Append("\":");
                if (kv.Value is bool b) sb.Append(b ? "true" : "false");
                else if (kv.Value is double d) sb.Append(d.ToString("R", CultureInfo.InvariantCulture));
                else sb.Append('"').Append(Escape(kv.Value as string)).Append('"');
            }
            sb.Append("},\"used\":[");
            first = true;
            foreach (var id in _usedChoices)
            {
                if (!first) sb.Append(',');
                first = false;
                sb.Append('"').Append(Escape(id)).Append('"');
            }
            sb.Append("],\"stack\":[");
            first = true;
            foreach (var id in _menuStack)
            {
                if (!first) sb.Append(',');
                first = false;
                sb.Append('"').Append(Escape(id)).Append('"');
            }
            sb.Append("],\"history\":[");
            first = true;
            foreach (var h in _history)
            {
                if (!first) sb.Append(',');
                first = false;
                sb.Append("{\"kind\":\"").Append(h.Kind).Append("\",\"speaker\":\"").Append(Escape(h.Speaker))
                  .Append("\",\"text\":\"").Append(Escape(h.Text)).Append("\",\"line\":").Append(h.SourceLine).Append('}');
            }
            sb.Append("],\"cast\":[");
            first = true;
            foreach (var c in _cast)
            {
                if (!first) sb.Append(',');
                first = false;
                sb.Append("{\"id\":\"").Append(Escape(c.SpeakerId))
                  .Append("\",\"name\":\"").Append(Escape(c.Speaker))
                  .Append("\",\"pos\":\"").Append(Escape(c.Position))
                  .Append("\",\"vis\":").Append(c.Visible ? "true" : "false")
                  .Append(",\"emo\":\"").Append(Escape(c.Emotion))
                  .Append("\",\"res\":\"").Append(Escape(c.PortraitResourceId)).Append("\"}");
            }
            sb.Append("]}");
            return sb.ToString();
        }

        /// <summary>Restores a snapshot produced by ExportState and re-runs to the saved position.</summary>
        public void ImportState(string json)
        {
            var root = JsonValue.Parse(json);
            int pc = (int)(root.Get("pc")?.Number ?? 0);
            var flags = new List<KeyValuePair<string, object>>();
            var fObj = root.Get("flags");
            if (fObj != null && fObj.Obj != null)
            {
                foreach (var kv in fObj.Obj)
                {
                    object v = kv.Value.Kind == JsonKind.Bool ? (object)kv.Value.Bool
                             : kv.Value.Kind == JsonKind.Number ? (object)kv.Value.Number
                             : kv.Value.Str;
                    flags.Add(new KeyValuePair<string, object>(kv.Key, v));
                }
            }
            var used = new List<string>();
            var uArr = root.GetArray("used");
            if (uArr != null) foreach (var u in uArr) used.Add(u.Str);
            var stack = new List<string>();
            var sArr = root.GetArray("stack");
            if (sArr != null) foreach (var u in sArr) stack.Add(u.Str);
            var history = new List<HistoryEntry>();
            var hArr = root.GetArray("history");
            if (hArr != null)
            {
                foreach (var h in hArr)
                {
                    StmtKind kind;
                    try { kind = (StmtKind)Enum.Parse(typeof(StmtKind), h.GetString("kind")); }
                    catch { continue; }
                    history.Add(new HistoryEntry
                    {
                        Kind = kind,
                        Speaker = h.GetString("speaker"),
                        Text = h.GetString("text"),
                        SourceLine = (int)(h.Get("line")?.Number ?? 0)
                    });
                }
            }
            var cast = new List<CastState>();
            var cArr = root.GetArray("cast");
            if (cArr != null)
            {
                foreach (var c in cArr)
                {
                    cast.Add(new CastState
                    {
                        SpeakerId = c.GetString("id"),
                        Speaker = c.GetString("name"),
                        Position = c.GetString("pos"),
                        Visible = c.Get("vis") != null && c.Get("vis").Kind == JsonKind.Bool ? c.Get("vis").Bool : true,
                        Emotion = c.GetString("emo", "neutral"),
                        PortraitResourceId = c.GetString("res")
                    });
                }
            }
            RestartTo(pc, flags, used, stack, history, cast);
        }

        static string Escape(string s)
        {
            if (s == null) return string.Empty;
            return s.Replace("\\", "\\\\").Replace("\"", "\\\"");
        }
    }
}
