using System;
using System.Collections.Generic;
using UnityEngine;
using Resonance.Scenario;
using Resonance.State;

namespace Resonance.Expedition
{
    /// <summary>
    /// Static façade connecting the novel mode and the expedition mode
    /// (mirrors the ScenarioBootstrap pattern the project already uses).
    /// </summary>
    public static class ExpeditionSession
    {
        static ExpeditionLibrary _library;
        static bool _libraryTried;

        public static ExpeditionRuntime Active;
        public static int ActiveSlot = -1;              // slot the run is linked to (-1 = autosave only)
        public static string LastError;

        public static ExpeditionLibrary Library
        {
            get
            {
                if (!_libraryTried)
                {
                    _libraryTried = true;
                    try { _library = ExpeditionLibrary.LoadFromResources(); Resonance.Scenario.VnPerf.MarkOnce("exp_library_load"); }
                    catch (Exception e)
                    {
                        _library = null;
                        LastError = e.Message;
                        Debug.LogWarning("[Expedition] library load failed: " + e.Message);
                    }
                    // the full grid COMBAT takes over every combat request (Этап 5)
                    Resonance.Combat.FullCombatBridge.Install();
                    if (_library != null && _library.LoadErrors.Count > 0)
                        foreach (var err in _library.LoadErrors)
                            Debug.LogWarning("[Expedition] " + err);
                }
                return _library;
            }
        }

        /// <summary>Reset caches (editor recompile / tests).</summary>
        public static void ResetForTesting()
        {
            _library = null;
            _libraryTried = false;
            Active = null;
            ActiveSlot = -1;
            LastError = null;
            GameStateMeta.ResetForTesting();
        }

        // ---------------- entry points ----------------

        /// <summary>Novel gameplay node with mode «приключение» lands here.</summary>
        public static ExpeditionRuntime StartFromNovel(string cfgId, VnRuntime novel, IEnumerable<string> passFlagNames, ulong seed)
        {
            var lib = Library;
            if (lib == null || cfgId == null || !lib.Expeditions.TryGetValue(cfgId, out var cfg))
            {
                LastError = "Экспедиция не найдена: " + cfgId;
                return null;
            }
            var snapshot = new Dictionary<string, object>();
            if (novel != null && passFlagNames != null)
                foreach (var f in passFlagNames)
                {
                    if (novel.Flags.TryGetValue(f, out object v)) snapshot[f] = v;
                }
            if (seed == 0) seed = (ulong)Environment.TickCount * 2654435761UL ^ (ulong)cfgId.GetHashCode();
            // a run left dangling (e.g. app killed before FinishToNovel) must not lose state:
            if (Active != null) CaptureMeta(Active);
            Active = new ExpeditionRuntime(lib, cfg, seed, snapshot);
            ApplyMeta(Active);
            Resonance.Scenario.VnPerf.MarkOnce("exp_route_generated");
            Active.OnChanged += () => { };
            ExpeditionSaves.Save(-1, Active);
            LastError = null;
            return Active;
        }

        public static ExpeditionRuntime StartFromMenu(string cfgId, VnRuntime novel, ulong seed)
        {
            var rt = StartFromNovel(cfgId, novel, null, seed);
            if (rt != null) ExpeditionSaves.Save(-1, rt);
            return rt;
        }

        public static ExpeditionRuntime Resume(int slot)
        {
            var lib = Library;
            if (lib == null) return null;
            var rt = ExpeditionSaves.TryLoad(slot, lib);
            if (rt == null) return null;
            Active = rt;
            ActiveSlot = slot;
            return rt;
        }

        /// <summary>Expeditions visible in the contracts menu right now.</summary>
        public static List<ExpeditionConfig> ContractList(VnRuntime novel)
        {
            var list = new List<ExpeditionConfig>();
            var lib = Library;
            if (lib == null) return list;
            bool unlocked = IsUnlocked(novel);
            foreach (var cfg in lib.Expeditions.Values)
            {
                if (!unlocked && !string.IsNullOrEmpty(cfg.ContractOf)) continue;
                if (!string.IsNullOrEmpty(cfg.UnlockFlag) && (novel == null || !FlagSet(novel, cfg.UnlockFlag))) continue;
                list.Add(cfg);
            }
            return list;
        }

        public static bool IsUnlocked(VnRuntime novel)
        {
            return novel != null && FlagSet(novel, "A1_EXPEDITIONS_UNLOCKED");
        }

        static bool FlagSet(VnRuntime novel, string flag)
        {
            if (!novel.Flags.TryGetValue(flag, out object v)) return false;
            if (v is bool b) return b;
            if (v is double d) return d != 0;
            if (v is string s) return !(string.IsNullOrEmpty(s) || s == "false" || s == "0");
            return false;
        }

        /// <summary>Return to the novel: apply contract flags, persist shared state, clear active run.</summary>
        public static void FinishToNovel(VnRuntime novel, bool completed)
        {
            if (Active == null) return;
            CaptureMeta(Active);
            if (novel != null)
            {
                foreach (var kv in Active.NovelReturnFlags)
                    novel.SetExternalFlag(kv.Key, kv.Value);
                if (completed) novel.SetExternalFlag("A1_EXPEDITIONS_UNLOCKED", "true");
                // physical consequences become readable flags too (§5: no hidden divergence)
                foreach (var ch in Active.Party)
                {
                    novel.SetExternalFlag("meta_hp_" + ch.Id, ((int)Math.Round(ch.Hp)).ToString());
                    novel.SetExternalFlag("meta_wound_" + ch.Id, ch.WoundLevel ?? "none");
                }
                novel.SetExternalFlag("meta_last_expedition", Active.Cfg.Id);
                novel.SetExternalFlag("meta_last_result", Active.Stage.ToString().ToLowerInvariant());
            }
            ExpeditionSaves.Delete(-1);          // autosave run consumed
            if (ActiveSlot >= 0) ExpeditionSaves.Delete(ActiveSlot);
            Active = null;
            ActiveSlot = -1;
        }

        // ---------------- shared-state bridge (VISUAL NOVEL / EXPEDITION / COMBAT) ----------------

        /// <summary>
        /// Pour persistent campaign state into a freshly generated run: wounded/hp from meta,
        /// equipped gear if it still exists, active statuses, and the whole stash as the run's
        /// starting inventory (the stash has no other life while a run is in progress).
        /// </summary>
        public static void ApplyMeta(ExpeditionRuntime rt)
        {
            if (rt == null) return;
            foreach (var ch in rt.Party)
            {
                if (!GameStateMeta.HasCharacter(ch.Id)) continue;
                var mc = GameStateMeta.Character(ch.Id);
                if (mc.HpMax > 0) ch.HpMax = mc.HpMax;
                double hp = mc.Hp;
                if (hp <= 0) hp = 1;                     // downed heroes limp in at 1 hp, never silently full-healed (§20)
                ch.Hp = Math.Min(hp, ch.HpMax);
                ch.Down = false;
                if (mc.WoundLevel == "light") ch.WoundLevel = "light";
                else if (mc.WoundLevel == "severe" || mc.Down) ch.WoundLevel = "severe";
                if (mc.WoundLevel == "light" || mc.Down) { if (rt.Lib.Statuses.ContainsKey("STATUS_WOUND_LIGHT")) rt.AddStatus(ch, "STATUS_WOUND_LIGHT"); }
                if (mc.WoundLevel == "severe") { if (rt.Lib.Statuses.ContainsKey("STATUS_WOUND_SEVERE")) rt.AddStatus(ch, "STATUS_WOUND_SEVERE"); }
                if (mc.WeaponId != null && rt.Lib.Items.ContainsKey(mc.WeaponId)) ch.WeaponId = mc.WeaponId;
                if (mc.ArmorId != null && rt.Lib.Items.ContainsKey(mc.ArmorId)) ch.ArmorId = mc.ArmorId;
                foreach (var s in mc.Statuses)
                    if (!string.IsNullOrEmpty(s.Id) && rt.Lib.Statuses.ContainsKey(s.Id)) rt.AddStatus(ch, s.Id);
            }
            // stash → run inventory
            foreach (var kv in GameStateMeta.Stash)
                rt.AddItem(kv.Key, kv.Value, silent: true);
            GameStateMeta.ClearStash();
            GameStateMeta.Save();
        }

        /// <summary>
        /// Write the run's party and inventory back into the persistent meta state and flush it.
        /// Called on finish and on any new start that abandons a dangling run.
        /// </summary>
        public static void CaptureMeta(ExpeditionRuntime rt)
        {
            if (rt == null) return;
            foreach (var ch in rt.Party)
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
            foreach (var st in rt.Inventory)
                GameStateMeta.AddToStash(st.ItemId, st.Count);
            if (rt.Stage == ExpStage.Completed) GameStateMeta.MarkCompleted(rt.Cfg.Id);
            GameStateMeta.SetStoryVar("last_expedition", rt.Cfg.Id);
            GameStateMeta.SetStoryVar("last_result", rt.Stage.ToString());
            GameStateMeta.Save();
        }

        public static void Autosave()
        {
            if (Active == null) return;
            // §70: a finished run (failed or completed) must never overwrite the last good
            // snapshot — «continue from the last point» restores the moment before the failure.
            // Tactical combat is still an unfinished run; its battle blob is part of ExportState.
            if (Active.Stage != ExpStage.Active && Active.Stage != ExpStage.Combat) return;
            ExpeditionSaves.Save(-1, Active);
        }

        /// <summary>§70: defeat — drop the failed run WITHOUT FinishToNovel's side effects:
        /// no scenario flags, no CaptureMeta of the broken party, autosave -1 stays intact
        /// so the novel load can resume the expedition from the last good point.</summary>
        public static void AbandonFailed()
        {
            Active = null;
            ActiveSlot = -1;
        }

        /// <summary>Abandon the suspended run when explicitly starting a new campaign.</summary>
        public static void AbandonForNewGame()
        {
            Active = null;
            ActiveSlot = -1;
            LastError = null;
            ExpeditionSaves.Delete(-1);
        }

        /// <summary>Drop in-memory mode state before importing a save; keep the selected
        /// expedition slot intact and discard only a superseded active autosave.</summary>
        public static void PrepareForSaveLoad(int slot)
        {
            Active = null;
            ActiveSlot = -1;
            LastError = null;
            if (slot >= 0) ExpeditionSaves.Delete(-1);
        }

        public static void SaveLinked(int slot)
        {
            if (Active == null) return;
            ExpeditionSaves.Save(slot, Active);
            ActiveSlot = slot;
        }

        /// <summary>True if a novel gameplay node should open the expedition instead of the placeholder.</summary>
        public static bool TryResolveNovelHook(Stmt stmt, out string cfgId)
        {
            cfgId = null;
            if (stmt == null || stmt.GameMode != "приключение") return false;
            var lib = Library;
            if (lib == null) return false;
            cfgId = lib.ResolveSystem(stmt.GameSystem, stmt.GameMode);
            if (cfgId == null || !lib.Expeditions.ContainsKey(cfgId)) { cfgId = null; return false; }
            return true;
        }
    }
}
