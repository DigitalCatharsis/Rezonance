using System;
using System.Collections.Generic;
using System.Globalization;

namespace Resonance.Scenario
{
    public enum StmtKind
    {
        Heading,
        Narration,
        Line,
        Menu,
        Jump,
        Return,
        SetFlag,
        Branch,
        FrameCue,
        SoundCue,
        AudioCommand,
        GameplayEnter,
        GameplayExit,
        Cast,
        End
    }

    public sealed class CastMemberDef
    {
        public string Speaker;
        public string SpeakerId;
        public string Position;
        public bool? Visible;             // null = not specified in this command
        public string Emotion;
        public string PortraitResourceId;
        public string Transition;
    }

    public sealed class Clause
    {
        public string Flag;
        public string Op;       // = != > < >= <=
        public string Value;    // scalar string form
        public JsonKind ValueType;
        public string JoinNext; // AND / OR / null
    }

    public sealed class ChoiceDef
    {
        public string Id;
        public string Label;
        public string ChoiceType;   // ВОПРОС / ДЕЙСТВИЕ / ПРОДВИЖЕНИЕ ...
        public string Repeat;       // один_раз / многоразовый / null
        public string Strategy;
        public string TargetRaw;
        public int TargetIndex = -1;
        public List<Clause> Guard;  // inline [ЕСЛИ] around a choice
    }

    public sealed class Stmt
    {
        public StmtKind Kind;
        public int SourceLine;

        // Heading / Narration / Line
        public int Level;
        public string Text;
        public string SpeakerId;
        public string Speaker;
        public string SpeakerNameDisplay;
        public string Emotion;
        public string PortraitResourceId;

        // Menu
        public string MenuId;
        public string MenuType;
        public string MenuParent;
        public string MenuName;
        public List<ChoiceDef> Choices;

        // Jump / Branch
        public int TargetIndex = -1;
        public string TargetRaw;
        public int ElseIndex = -1;
        public List<Clause> Clauses;

        // SetFlag
        public string FlagName;
        public string FlagValue;
        public JsonKind FlagValueType;

        // FrameCue / SoundCue / Gameplay
        public string CueId;
        public string Description;
        public string GameMode;
        public string GameSystem;
        public List<string> PassFlags;
        public List<string> TakeFlags;

        // AudioCommand
        public string AudioAction;   // play stop fade_in fade_out crossfade set_volume duck wait interrupt
        public string AudioChannel;  // music ambience sfx voice
        public string AudioResource; // resource_id for play/fade/crossfade
        public bool AudioLoop;
        public float AudioVolume = 1f;
        public int AudioFadeInMs;
        public int AudioFadeOutMs;
        public string AudioOverlap;  // stack replace ignore queue
        public bool AudioWait;

        // Cast / CastUpdate
        public bool CastIsUpdate;
        public List<CastMemberDef> Cast;
    }

    public sealed class ScenarioProgram
    {
        public List<Stmt> Code = new List<Stmt>();
        public Dictionary<string, int> HeadingByText = new Dictionary<string, int>();
        public Dictionary<string, int> HeadingByMarkdown = new Dictionary<string, int>();
        public Dictionary<string, int> MenuById = new Dictionary<string, int>();
        public Dictionary<string, Stmt> MenuStmtById = new Dictionary<string, Stmt>();
        public List<string> Errors = new List<string>();
        public int EntryPoint;
    }

    public static class ScenarioCompiler
    {
        public static ScenarioProgram Compile(JsonValue root)
        {
            var program = new ScenarioProgram();
            var content = root.GetArray("content");
            if (content == null)
            {
                program.Errors.Add("JSON has no 'content' array");
                return program;
            }

            var deferred = new List<(Stmt stmt, string kind)>();
            EmitList(content, program, deferred);
            ResolveTargets(program, deferred);

            var end = new Stmt { Kind = StmtKind.End };
            program.Code.Add(end);
            return program;
        }

        static void EmitList(List<JsonValue> nodes, ScenarioProgram p, List<(Stmt, string)> deferred)
        {
            foreach (var n in nodes)
            {
                string type = n.GetString("type");
                switch (type)
                {
                    case "heading":
                        EmitHeading(n, p);
                        break;
                    case "text":
                        EmitText(n, p);
                        break;
                    case "dialogue":
                        EmitDialogue(n, p);
                        break;
                    case "flag_set":
                        EmitFlagSet(n, p);
                        break;
                    case "transition":
                    {
                        var s = new Stmt { Kind = StmtKind.Jump, TargetRaw = n.GetString("target"), SourceLine = Line(n) };
                        p.Code.Add(s);
                        deferred.Add((s, "transition"));
                        break;
                    }
                    case "return":
                    {
                        p.Code.Add(new Stmt { Kind = StmtKind.Return, TargetRaw = n.GetString("target"), SourceLine = Line(n) });
                        break;
                    }
                    case "frame_cue":
                        p.Code.Add(new Stmt { Kind = StmtKind.FrameCue, CueId = n.GetString("id"), Description = n.GetString("description"), SourceLine = Line(n) });
                        break;
                    case "sound_cue":
                        p.Code.Add(new Stmt { Kind = StmtKind.SoundCue, CueId = n.GetString("id"), Description = n.GetString("description"), SourceLine = Line(n) });
                        break;
                    case "audio_command":
                        EmitAudioCommand(n, p);
                        break;
                    case "gameplay":
                        EmitGameplay(n, p);
                        break;
                    case "menu":
                        EmitMenu(n, p, deferred);
                        break;
                    case "condition":
                        EmitCondition(n, p, deferred);
                        break;
                    case "cast":
                    case "cast_update":
                        EmitCast(n, p, type == "cast_update");
                        break;
                    case "director_note":
                    case "choice": // bare choice outside menu: not executable, ignore
                        break;
                    default:
                        p.Errors.Add($"Unknown node type '{type}' at line {Line(n)}");
                        break;
                }
            }
        }

        static void EmitHeading(JsonValue n, ScenarioProgram p)
        {
            var s = new Stmt
            {
                Kind = StmtKind.Heading,
                Level = (int)(n.Get("level")?.Number ?? 2),
                Text = n.GetString("text"),
                SourceLine = Line(n)
            };
            int idx = p.Code.Count;
            string text = s.Text;
            string markdown = n.GetString("markdown");
            if (!string.IsNullOrEmpty(text) && !p.HeadingByText.ContainsKey(text)) p.HeadingByText[text] = idx;
            if (!string.IsNullOrEmpty(markdown) && !p.HeadingByMarkdown.ContainsKey(markdown)) p.HeadingByMarkdown[markdown] = idx;
            p.Code.Add(s);
        }

        static void EmitText(JsonValue n, ScenarioProgram p)
        {
            string raw = n.GetString("text") ?? string.Empty;
            string trimmed = raw.Trim();
            if (trimmed.Length == 0) return;
            if (IsSeparator(trimmed)) return;
            p.Code.Add(new Stmt { Kind = StmtKind.Narration, Text = CleanNarration(trimmed), SourceLine = Line(n) });
        }

        static bool IsSeparator(string trimmed)
        {
            if (trimmed.Length < 3) return false;
            foreach (char c in trimmed)
            {
                if (c != '-' && c != '—' && c != '–' && c != '*') return false;
            }
            return true;
        }

        static string CleanNarration(string text)
        {
            if (text.StartsWith("[") && text.EndsWith("]") && text.Length > 2)
                return text.Substring(1, text.Length - 2).Trim();
            return text;
        }

        static void EmitDialogue(JsonValue n, ScenarioProgram p)
        {
            p.Code.Add(new Stmt
            {
                Kind = StmtKind.Line,
                Text = n.GetString("text"),
                Speaker = n.GetString("speaker"),
                SpeakerId = n.GetString("speaker_id"),
                SpeakerNameDisplay = n.GetString("display_name") ?? n.GetString("speaker_label") ?? n.GetString("speaker"),
                Emotion = string.IsNullOrEmpty(n.GetString("emotion")) ? "neutral" : n.GetString("emotion"),
                PortraitResourceId = n.GetString("portrait_resource_id"),
                SourceLine = Line(n)
            });
        }

        static void EmitFlagSet(JsonValue n, ScenarioProgram p)
        {
            var value = n.Get("value");
            p.Code.Add(new Stmt
            {
                Kind = StmtKind.SetFlag,
                FlagName = n.GetString("name"),
                FlagValue = value != null ? value.ToScalarString() : null,
                FlagValueType = value != null ? value.Kind : JsonKind.Null,
                SourceLine = Line(n)
            });
        }

        static void EmitAudioCommand(JsonValue n, ScenarioProgram p)
        {
            p.Code.Add(new Stmt
            {
                Kind = StmtKind.AudioCommand,
                AudioAction = (n.GetString("action") ?? "play").Trim().ToLowerInvariant(),
                AudioChannel = (n.GetString("channel") ?? "sfx").Trim().ToLowerInvariant(),
                AudioResource = n.GetString("resource_id"),
                AudioLoop = n.Get("loop") != null && n.Get("loop").Kind == JsonKind.Bool && n.Get("loop").Bool,
                AudioVolume = n.Get("volume") != null && n.Get("volume").Kind == JsonKind.Number ? (float)n.Get("volume").Number : 1f,
                AudioFadeInMs = IntField(n, "fade_in_ms"),
                AudioFadeOutMs = IntField(n, "fade_out_ms"),
                AudioOverlap = (n.GetString("overlap") ?? "replace").Trim().ToLowerInvariant(),
                AudioWait = n.Get("wait_until_complete") != null && n.Get("wait_until_complete").Kind == JsonKind.Bool && n.Get("wait_until_complete").Bool,
                SourceLine = Line(n)
            });
        }

        static int IntField(JsonValue n, string key)
        {
            var v = n.Get(key);
            return v != null && v.Kind == JsonKind.Number ? (int)v.Number : 0;
        }

        static void EmitGameplay(JsonValue n, ScenarioProgram p)
        {
            bool isReturn = n.Get("возврат_к_новелле") != null && n.Get("возврат_к_новелле").Kind == JsonKind.Bool && n.Get("возврат_к_новелле").Bool;
            var s = new Stmt
            {
                Kind = isReturn ? StmtKind.GameplayExit : StmtKind.GameplayEnter,
                CueId = n.GetString("id"),
                GameMode = n.GetString("режим"),
                GameSystem = n.GetString("система"),
                Description = n.GetString("задача"),
                PassFlags = ScalarList(n.Get("передать_флаги")),
                TakeFlags = ScalarList(n.Get("принять_флаги")),
                SourceLine = Line(n)
            };
            p.Code.Add(s);
        }

        static void EmitCast(JsonValue n, ScenarioProgram p, bool isUpdate)
        {
            var s = new Stmt
            {
                Kind = StmtKind.Cast,
                CastIsUpdate = isUpdate,
                Cast = new List<CastMemberDef>(),
                SourceLine = Line(n)
            };
            var members = n.GetArray("members");
            if (members != null)
            {
                foreach (var m in members)
                {
                    var vis = m.Get("visible");
                    s.Cast.Add(new CastMemberDef
                    {
                        Speaker = m.GetString("speaker"),
                        SpeakerId = m.GetString("speaker_id"),
                        Position = m.GetString("position"),
                        Visible = vis != null && vis.Kind == JsonKind.Bool ? (bool?)vis.Bool : null,
                        Emotion = m.GetString("emotion"),
                        PortraitResourceId = m.GetString("portrait_resource_id"),
                        Transition = m.GetString("transition")
                    });
                }
            }
            p.Code.Add(s);
        }

        static List<string> ScalarList(JsonValue v)
        {
            if (v == null) return null;
            if (v.Kind == JsonKind.Array)
            {
                var list = new List<string>();
                foreach (var item in v.Array)
                {
                    string s = item.ToScalarString();
                    if (!string.IsNullOrEmpty(s)) list.Add(s);
                }
                return list;
            }
            if (v.Kind == JsonKind.String)
            {
                var list = new List<string>();
                foreach (var part in v.Str.Split(','))
                {
                    string t = part.Trim();
                    if (t.Length > 0) list.Add(t);
                }
                return list;
            }
            return null;
        }

        static void EmitMenu(JsonValue n, ScenarioProgram p, List<(Stmt, string)> deferred)
        {
            var s = new Stmt
            {
                Kind = StmtKind.Menu,
                MenuId = n.GetString("id"),
                MenuType = n.GetString("menu_type"),
                MenuParent = n.GetString("parent"),
                MenuName = n.GetString("name"),
                Choices = new List<ChoiceDef>(),
                SourceLine = Line(n)
            };
            int idx = p.Code.Count;
            if (!string.IsNullOrEmpty(s.MenuId) && !p.MenuById.ContainsKey(s.MenuId))
            {
                p.MenuById[s.MenuId] = idx;
                p.MenuStmtById[s.MenuId] = s;
            }
            p.Code.Add(s);

            var choices = n.GetArray("choices");
            if (choices == null) return;
            foreach (var ch in choices)
            {
                string type = ch.GetString("type");
                if (type == "condition")
                {
                    var clauses = ParseClauses(ch.Get("condition"));
                    var thenList = ch.GetArray("then");
                    if (thenList != null)
                    {
                        foreach (var inner in thenList)
                        {
                            if (inner.GetString("type") != "choice") continue;
                            var def = BuildChoice(inner);
                            def.Guard = clauses;
                            s.Choices.Add(def);
                        }
                    }
                }
                else if (type == "choice")
                {
                    s.Choices.Add(BuildChoice(ch));
                }
            }
        }

        static ChoiceDef BuildChoice(JsonValue ch)
        {
            return new ChoiceDef
            {
                Id = ch.GetString("id"),
                Label = ch.GetString("label") ?? ch.GetString("target"),
                ChoiceType = ch.GetString("choice_type"),
                Repeat = ch.GetString("repeat"),
                Strategy = ch.GetString("strategy"),
                TargetRaw = ch.GetString("target")
            };
        }

        static void EmitCondition(JsonValue n, ScenarioProgram p, List<(Stmt, string)> deferred)
        {
            var clauses = ParseClauses(n.Get("condition"));
            var branch = new Stmt { Kind = StmtKind.Branch, Clauses = clauses, SourceLine = Line(n) };
            int branchIdx = p.Code.Count;
            p.Code.Add(branch);

            var thenList = n.GetArray("then");
            var elseList = n.GetArray("else");
            bool hasElse = elseList != null && elseList.Count > 0;

            if (thenList != null) EmitList(thenList, p, deferred);

            if (hasElse)
            {
                var gotoEnd = new Stmt { Kind = StmtKind.Jump };
                int gotoIdx = p.Code.Count;
                p.Code.Add(gotoEnd);
                branch.ElseIndex = p.Code.Count;
                EmitList(elseList, p, deferred);
                gotoEnd.TargetIndex = p.Code.Count;
            }
            else
            {
                branch.ElseIndex = p.Code.Count;
            }
        }

        static List<Clause> ParseClauses(JsonValue condition)
        {
            var list = new List<Clause>();
            if (condition == null) return list;
            var arr = condition.GetArray("clauses");
            if (arr == null) return list;
            foreach (var c in arr)
            {
                var value = c.Get("value");
                list.Add(new Clause
                {
                    Flag = c.GetString("flag"),
                    Op = c.GetString("operator", "="),
                    Value = value != null ? value.ToScalarString() : null,
                    ValueType = value != null ? value.Kind : JsonKind.Null,
                    JoinNext = c.GetString("join_to_next")
                });
            }
            return list;
        }

        static void ResolveTargets(ScenarioProgram p, List<(Stmt, string)> deferred)
        {
            foreach (var (stmt, kind) in deferred)
            {
                if (kind == "transition")
                {
                    stmt.TargetIndex = ResolveHeading(p, stmt.TargetRaw);
                }
            }
            foreach (var menu in p.MenuStmtById.Values)
            {
                foreach (var ch in menu.Choices)
                {
                    ch.TargetIndex = ResolveChoiceTarget(p, ch.TargetRaw);
                }
            }
        }

        public static int ResolveHeading(ScenarioProgram p, string target)
        {
            if (string.IsNullOrEmpty(target)) return -1;
            if (p.HeadingByMarkdown.TryGetValue(target, out int mi)) return mi;
            if (p.HeadingByText.TryGetValue(target, out int ti)) return ti;
            string stripped = target.TrimStart('#').Trim();
            if (p.HeadingByText.TryGetValue(stripped, out int si)) return si;
            return -1;
        }

        static int ResolveChoiceTarget(ScenarioProgram p, string target)
        {
            if (string.IsNullOrEmpty(target)) return -1;
            if (target.Length >= 2 && target[0] == 'M' && char.IsDigit(target[1]) && p.MenuById.TryGetValue(target, out int menuIdx))
                return menuIdx;
            if (p.HeadingByText.TryGetValue(target, out int ti)) return ti;
            if (p.HeadingByMarkdown.TryGetValue(target, out int mi)) return mi;
            string stripped = target.TrimStart('#').Trim();
            if (p.HeadingByText.TryGetValue(stripped, out int si)) return si;
            return -1;
        }

        static int Line(JsonValue n)
        {
            var v = n.Get("source_line");
            return v != null && v.Kind == JsonKind.Number ? (int)v.Number : 0;
        }
    }

    public static class FlagValue
    {
        public static bool TryCompare(object flag, Clause clause, out int cmp)
        {
            cmp = 0;
            if (flag == null) return false;
            string condStr = clause.Value;

            if (flag is bool fb)
            {
                string flagStr = fb ? "true" : "false";
                if (bool.TryParse(condStr, out bool cb))
                {
                    cmp = fb == cb ? 0 : 1;
                    return true;
                }
                cmp = string.Equals(flagStr, condStr, StringComparison.OrdinalIgnoreCase) ? 0 : 1;
                return true;
            }

            if (flag is double fd)
            {
                if (double.TryParse(condStr, NumberStyles.Float, CultureInfo.InvariantCulture, out double cd))
                {
                    cmp = fd.CompareTo(cd);
                    return true;
                }
                cmp = string.Equals(fsOf(fd), condStr, StringComparison.Ordinal) ? 0 : 1;
                return true;
            }

            if (flag is string fs)
            {
                if (bool.TryParse(condStr, out bool cb) && bool.TryParse(fs, out bool fb2))
                {
                    cmp = fb2 == cb ? 0 : 1;
                    return true;
                }
                cmp = string.CompareOrdinal(fs, condStr) == 0 ? 0 : (string.CompareOrdinal(fs, condStr) < 0 ? -1 : 1);
                return true;
            }
            return false;
        }

        static string fsOf(double d)
        {
            return d.Equals(Math.Floor(d)) ? ((long)d).ToString(CultureInfo.InvariantCulture) : d.ToString("R", CultureInfo.InvariantCulture);
        }
    }
}
