using System;
using System.Collections.Generic;
using Resonance.Scenario;
using Resonance.Expedition;
using Resonance.State;

namespace Resonance.Combat
{
    /// <summary>
    /// Novel-hosted COMBAT sessions (Stage G2, plan §5): the GP-stmt «режим=бой» entry point.
    /// BattleCore stays the single battle engine — CombatSession only supplies a *host*:
    /// a detached ExpeditionRuntime (shared party/inventory model, spec §3.1) built around the
    /// author's CombatDef from 60_combats.json, resolved via system_map. Nothing here picks maps
    /// or rules by hardcoded names: the whole chain is  MD «система» → system_map → CombatDef
    /// → battle_scenario in 62_battles.json. On return, «принять_флаги» of the GP node filter
    /// which runtime flags reach the novel; hp/wounds/inventory persist through GameStateMeta.
    /// Unknown or misconfigured systems fail with an explicit LastError — never a silent skip.
    /// </summary>
    public static class CombatSession
    {
        public static string LastError;
        public static VnRuntime Novel { get; private set; }

        static ExpeditionRuntime _rt;
        static string _gpId;
        static readonly List<string> _takeFlags = new List<string>();

        /// <summary>The battle host while a novel battle is in progress (null otherwise).</summary>
        public static ExpeditionRuntime Host => _rt;
        public static BattleState Battle => _rt != null ? _rt.FullBattle : null;

        /// <summary>Start the battle declared by a GameplayEnter stmt. Returns false with
        /// LastError set when the system is unknown, not a combat, or cannot be composed.</summary>
        public static bool TryStartFromNovel(Stmt s, VnRuntime novel)
        {
            LastError = null;
            if (s == null) { LastError = "Пустой узел ГЕЙМПЛЕЙ."; return false; }
            var lib = ExpeditionSession.Library;
            if (lib == null) { LastError = "Библиотека движка не загружена (Resources/Rezonance/expedition)."; return false; }
            if (ExpeditionSession.Active != null)
            { LastError = "Бой из новеллы нельзя запустить, пока активна экспедиция (GP " + s.CueId + ")."; return false; }

            string sysId = lib.ResolveSystem(s.GameSystem, "бой");
            if (string.IsNullOrEmpty(sysId))
            { LastError = "Система «" + s.GameSystem + "» (GP " + s.CueId + ") не найдена в system_map (60_combats.json)."; return false; }
            if (!lib.Combats.TryGetValue(sysId, out var cd))
            { LastError = "«" + sysId + "» из system_map не является боевой конфигурацией раздела combats."; return false; }
            if (cd.ReturnTo != "novel")
            { LastError = "Конфигурация «" + sysId + "» возвращает в режим \"" + cd.ReturnTo + "\", а не в новеллу (GP " + s.CueId + ")."; return false; }

            var blib = FullCombatBridge.BattleLib();
            if (blib == null) { LastError = "62_battles.json не загружен: " + ExpeditionSession.LastError; return false; }
            if (string.IsNullOrEmpty(cd.BattleScenarioId) || !blib.Scenarios.ContainsKey(cd.BattleScenarioId))
            { LastError = "Боевой сценарий «" + (cd.BattleScenarioId ?? "?") + "» (система \"" + sysId + "\") отсутствует в 62_battles.json."; return false; }

            // host: disposable one-node ExpeditionRuntime, party = every library character that is
            // not Down in the shared meta (same source as expeditions — no per-battle rosters here)
            var cfg = new ExpeditionConfig
            {
                Id = "GPB_" + (s.CueId ?? "X"),
                NameRu = cd.NameRu, NameEn = cd.NameEn,
                BriefRu = cd.BriefRu, BriefEn = cd.BriefEn,
                SizeMin = 1, SizeMax = 1,
            };
            foreach (var cid in lib.Characters.Keys)
            {
                if (GameStateMeta.HasCharacter(cid))
                {
                    var mc = GameStateMeta.Character(cid);
                    if (mc != null && mc.Down) continue;    // fallen heroes do not re-enlist for a battle
                }
                cfg.PartyIds.Add(cid);
            }
            if (cfg.PartyIds.Count == 0) foreach (var cid in lib.Characters.Keys) cfg.PartyIds.Add(cid);
            if (cfg.PartyIds.Count > 4) cfg.PartyIds.RemoveRange(4, cfg.PartyIds.Count - 4);   // tactical max: 4 ranks
            foreach (var kv in cd.ReturnFlags) cfg.ReturnFlags[kv.Key] = kv.Value;
            // ExpeditionRuntime.ImportState resolves cfg by id — register the synthetic battle host
            // (removed again when the session ends, so it never shows in expedition lists).
            if (!lib.Expeditions.ContainsKey(cfg.Id)) lib.Expeditions[cfg.Id] = cfg;

            var snapshot = new Dictionary<string, object>();
            if (novel != null && s.PassFlags != null)
                foreach (var f in s.PassFlags)
                    if (novel.Flags.TryGetValue(f, out object v)) snapshot[f] = v;

            ulong seed = (ulong)Math.Abs((cfg.Id + "|" + sysId).GetHashCode()) * 0x9E3779B97F4A7C15UL;
            try
            {
                _rt = new ExpeditionRuntime(lib, cfg, seed, snapshot);
            }
            catch (Exception e)
            { LastError = "Не удалось собрать хост боя: " + e.Message; _rt = null; return false; }
            ExpeditionSession.ApplyMeta(_rt);
            _rt.PendingCombatId = cd.Id;
            _rt.PendingCombatReturnTo = "novel";
            _rt.PendingCombatContext = cd.Id;

            var req = new CombatRequest { Definition = cd, ReturnTo = "novel", ContextId = s.CueId };
            var bridge = ExpeditionRuntimeStatics.Bridge ?? (ICombatBridge)new FullCombatBridge();
            if (!bridge.TryStartCombat(_rt, req) || _rt.FullBattle == null)
            { LastError = "BattleCore не смог собрать бой «" + sysId + "»" + (blib.LoadErrors.Count > 0 ? ": " + blib.LoadErrors[0] : "."); _rt = null; return false; }

            _gpId = s.CueId;
            _takeFlags.Clear();
            if (s.TakeFlags != null) _takeFlags.AddRange(s.TakeFlags);
            // real scenario shape: «принять_флаги» sits on the RETURN node of the same GP id
            if (novel != null && novel.Program != null)
                foreach (var st in novel.Program.Code)
                    if (st.Kind == StmtKind.GameplayExit && st.CueId == s.CueId && st.TakeFlags != null)
                        foreach (var f in st.TakeFlags) if (!_takeFlags.Contains(f)) _takeFlags.Add(f);
            Novel = novel;
            SaveBattleSidecar();
            return true;
        }

        /// <summary>Finish the battle if it ended: pour effects back (shared model → GameStateMeta,
        /// whitelisted return flags → novel), then the caller resumes the novel. No-op while the
        /// battle is still active.</summary>
        public static void FinishAndReturn()
        {
            if (_rt == null) return;
            FullCombatBridge.EnsureFinished(_rt);
            if (_rt.FullBattle != null) return;          // still fighting

            if (Novel != null)
            {
                foreach (var kv in _rt.NovelReturnFlags)
                    if (_takeFlags.Contains(kv.Key)) Novel.SetExternalFlag(kv.Key, kv.Value);
                foreach (var ch in _rt.Party)           // same readable-flag convention as expedition returns
                {
                    Novel.SetExternalFlag("meta_hp_" + ch.Id, ((int)Math.Round(ch.Hp)).ToString());
                    Novel.SetExternalFlag("meta_wound_" + ch.Id, ch.WoundLevel ?? "none");
                }
                Novel.SetExternalFlag("meta_last_battle", _gpId ?? "");
            }
            CaptureToMeta();
            DeleteBattleSidecar();
            var lfx = ExpeditionSession.Library;
            if (lfx != null && _rt != null && _rt.Cfg != null && _rt.Cfg.Id != null && _rt.Cfg.Id.StartsWith("GPB_"))
                lfx.Expeditions.Remove(_rt.Cfg.Id);
            _rt = null;
            Novel = null;
            _gpId = null;
            _takeFlags.Clear();
        }

        /// <summary>Persist shared state after a novel battle (party + stash), without touching
        /// expedition bookkeeping (no MarkCompleted / last_expedition side effects).</summary>
        static void CaptureToMeta()
        {
            foreach (var ch in _rt.Party)
            {
                var mc = new MetaCharacter
                {
                    Id = ch.Id,
                    Hp = ch.Hp,
                    HpMax = ch.HpMax,
                    WoundLevel = ch.WoundLevel ?? "none",
                    Down = ch.Down,
                    WeaponId = ch.WeaponId,
                    ArmorId = ch.ArmorId,
                };
                foreach (var s in ch.Statuses)
                    mc.Statuses.Add(new MetaStatus { Id = s.StatusId, RemainingUnits = s.RemainingUnits });
                GameStateMeta.SetCharacter(mc);
            }
            GameStateMeta.ClearStash();
            foreach (var st in _rt.Inventory) GameStateMeta.AddToStash(st.ItemId, st.Count);
            GameStateMeta.Save();
        }

        /// <summary>Preflight of a compiled program: every «режим=бой» GameplayEnter must resolve to a
        /// novel-returning combat with an existing scenario. Returns human-readable issues (empty = ok).
        /// Called from VnView before the run starts, so unknown systems are found before entering a node.</summary>
        public static List<string> ValidateProgram(ScenarioProgram program)
        {
            var issues = new List<string>();
            if (program == null) return issues;
            var lib = ExpeditionSession.Library;
            var blib = FullCombatBridge.BattleLib();
            foreach (var s in program.Code)
            {
                if (s.Kind != StmtKind.GameplayEnter) continue;
                if (s.GameMode == "бой")
                {
                    if (lib == null) { issues.Add("GP " + s.CueId + ": боевая библиотека не загружена."); continue; }
                    string sysId = lib.ResolveSystem(s.GameSystem, "бой");
                    if (sysId == null) { issues.Add("GP " + s.CueId + ": система «" + s.GameSystem + "» не найдена в system_map (стр. " + s.SourceLine + ")."); continue; }
                    if (!lib.Combats.TryGetValue(sysId, out var cd)) { issues.Add("GP " + s.CueId + ": «" + sysId + "» нет в combats."); continue; }
                    if (cd.ReturnTo != "novel") { issues.Add("GP " + s.CueId + ": «" + sysId + "» return_to=" + cd.ReturnTo + ", ожидался novel."); continue; }
                    if (blib == null || !blib.Scenarios.ContainsKey(cd.BattleScenarioId ?? ""))
                        issues.Add("GP " + s.CueId + ": battle_scenario «" + (cd.BattleScenarioId ?? "?") + "» нет в 62_battles.json.");
                }
                else if (s.GameMode == "приключение")
                {
                    if (!ExpeditionSession.TryResolveNovelHook(s, out _))
                        issues.Add("GP " + s.CueId + ": экспедиция для системы «" + s.GameSystem + "» не найдена (стр. " + s.SourceLine + ").");
                }
            }
            return issues;
        }

        /// <summary>Explicitly abandons a suspended novel battle when the player starts or loads another run.</summary>
        public static void AbandonFromMainMenu()
        {
            var lib = ExpeditionSession.Library;
            if (lib != null && _rt != null && _rt.Cfg != null && _rt.Cfg.Id != null && _rt.Cfg.Id.StartsWith("GPB_"))
                lib.Expeditions.Remove(_rt.Cfg.Id);
            DeleteBattleSidecar();
            _rt = null;
            Novel = null;
            _gpId = null;
            _takeFlags.Clear();
            LastError = null;
        }

        /// <summary>Clear the current battle runtime before loading a save. Only the autosave
        /// owns the global battle sidecar; manual slots must not inherit it.</summary>
        public static void PrepareForSaveLoad(bool preserveBattleSidecar)
        {
            var lib = ExpeditionSession.Library;
            if (lib != null && _rt != null && _rt.Cfg != null && _rt.Cfg.Id != null && _rt.Cfg.Id.StartsWith("GPB_"))
                lib.Expeditions.Remove(_rt.Cfg.Id);
            if (!preserveBattleSidecar) DeleteBattleSidecar();
            _rt = null;
            Novel = null;
            _gpId = null;
            _takeFlags.Clear();
            LastError = null;
        }

        public static void ResetForTesting()
        {
            var lib = ExpeditionSession.Library;
            if (lib != null && _rt != null && _rt.Cfg != null && _rt.Cfg.Id != null && _rt.Cfg.Id.StartsWith("GPB_"))
                lib.Expeditions.Remove(_rt.Cfg.Id);
            _rt = null; Novel = null; _gpId = null; LastError = null;
            _takeFlags.Clear();
        }

        // ---------------- mid-battle persistence (novel autosave sidecar) ----------------

        static string SidecarPath
        {
            get { return System.IO.Path.Combine(UnityEngine.Application.persistentDataPath,
                    "Rezonance", "saves", "novel_battle.json"); }
        }

        /// <summary>Persist the active novel-hosted battle (full host state incl. battle blob).
        /// Same serialization the expedition autosave uses, so the battle continues unchanged.</summary>
        public static void SaveBattleSidecar()
        {
            if (_rt == null || _rt.FullBattle == null) { DeleteBattleSidecar(); return; }
            try
            {
                var dir = System.IO.Path.GetDirectoryName(SidecarPath);
                System.IO.Directory.CreateDirectory(dir);
                var sb = new System.Text.StringBuilder();
                sb.Append("{\"version\":1,\"gp\":\"").Append(Esc(_gpId))
                  .Append("\",\"cfg\":\"").Append(Esc(_rt.Cfg != null ? _rt.Cfg.Id : "")).Append('"')
                  .Append(",\"rf\":{");
                bool first = true;
                if (_rt.Cfg != null)
                    foreach (var kv in _rt.Cfg.ReturnFlags)
                    {
                        if (!first) sb.Append(',');
                        first = false;
                        sb.Append('"').Append(Esc(kv.Key)).Append("\":\"").Append(Esc(kv.Value)).Append('"');
                    }
                sb.Append("},\"take\":[");
                for (int i = 0; i < _takeFlags.Count; i++)
                { if (i > 0) sb.Append(','); sb.Append('"').Append(Esc(_takeFlags[i])).Append('"'); }
                sb.Append("],\"state\":\"").Append(Esc(_rt.ExportState())).Append("\"}");
                string tmp = SidecarPath + ".tmp";
                System.IO.File.WriteAllText(tmp, sb.ToString());
                if (System.IO.File.Exists(SidecarPath)) System.IO.File.Replace(tmp, SidecarPath, null);
                else System.IO.File.Move(tmp, SidecarPath);
            }
            catch (Exception e)
            { UnityEngine.Debug.LogWarning("[CombatSession] battle sidecar save failed: " + e.Message); }
        }

        public static void DeleteBattleSidecar()
        {
            try { if (System.IO.File.Exists(SidecarPath)) System.IO.File.Delete(SidecarPath); }
            catch { }
        }

        public static bool HasSavedBattle()
        {
            try { return _rt == null && System.IO.File.Exists(SidecarPath); } catch { return false; }
        }

        /// <summary>Restore a battle saved mid-fight. The synthetic «base@GPT» scenario alias is
        /// re-registered before import (BattleLibrary cache may be cold after an editor restart).
        /// Discards the sidecar if it is inconsistent with the novel's paused GP node.</summary>
        public static bool TryRestoreBattle(VnRuntime novel)
        {
            string text = null;
            try { if (System.IO.File.Exists(SidecarPath)) text = System.IO.File.ReadAllText(SidecarPath); }
            catch { }
            if (string.IsNullOrEmpty(text)) return false;
            try
            {
                var root = JsonValue.Parse(text);
                string gp = root.GetString("gp");
                var take = new List<string>();
                var arr = root.GetArray("take");
                if (arr != null) foreach (var v in arr) if (v.Str != null) take.Add(v.Str);
                string stateJson = root.GetString("state");
                var blib = FullCombatBridge.BattleLib();
                if (string.IsNullOrEmpty(stateJson) || blib == null || string.IsNullOrEmpty(gp)) return false;

                var stRoot = JsonValue.Parse(stateJson);
                string battleJson = stRoot.GetString("battle");
                if (string.IsNullOrEmpty(battleJson)) { DeleteBattleSidecar(); return false; }

                // re-register the contextual scenario alias under its base definition
                var bRoot = JsonValue.Parse(battleJson);
                string scId = bRoot.GetString("sc");
                int at = scId == null ? -1 : scId.IndexOf('@');
                if (at > 0 && !blib.Scenarios.ContainsKey(scId))
                {
                    BattleScenarioDef def;
                    if (!blib.Scenarios.TryGetValue(scId.Substring(0, at), out def)) { DeleteBattleSidecar(); return false; }
                    blib.Scenarios[scId] = def;
                }

                // re-register the synthetic host config (cold library after an editor restart)
                var lib = ExpeditionSession.Library;
                string cfgId = root.GetString("cfg");
                if (string.IsNullOrEmpty(cfgId)) cfgId = "GPB_" + gp;
                if (lib != null && !lib.Expeditions.ContainsKey(cfgId))
                {
                    var c = new ExpeditionConfig { Id = cfgId, NameRu = "GP battle", SizeMin = 1, SizeMax = 1 };
                    var rfo = root.Get("rf");
                    if (rfo != null && rfo.Obj != null)
                        foreach (var kv in rfo.Obj) c.ReturnFlags[kv.Key] = kv.Value.Str;
                    foreach (var cid in lib.Characters.Keys) c.PartyIds.Add(cid);
                    lib.Expeditions[cfgId] = c;
                }

                var rt = ExpeditionRuntime.ImportState(lib, stateJson);

                if (rt == null || rt.FullBattle == null) { DeleteBattleSidecar(); return false; }

                // the novel must be paused exactly on the enter node this battle belongs to
                if (novel == null || novel.Program == null) { DeleteBattleSidecar(); return false; }
                int pc = novel.Pc;
                if (pc < 0 || pc >= novel.Program.Code.Count) { DeleteBattleSidecar(); return false; }
                var st = novel.Program.Code[pc];
                if (st.Kind != StmtKind.GameplayEnter || st.CueId != gp) { DeleteBattleSidecar(); return false; }

                _rt = rt; _gpId = gp; Novel = novel;
                _takeFlags.Clear(); _takeFlags.AddRange(take);
                return true;

            }
            catch { DeleteBattleSidecar(); return false; }
        }

        static string Esc(string s)
        {
            if (s == null) return "";
            return s.Replace("\\", "\\\\").Replace("\"", "\\\"")
                    .Replace("\n", "\\n").Replace("\r", "\\r").Replace("\t", "\\t");
        }
    }
}
