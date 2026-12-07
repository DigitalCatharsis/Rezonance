using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Resonance.EditorTools
{
    /// <summary>
    /// Spec v2 §2 — temporary editor-side heartbeat for startup lag diagnosis.
    /// Logs one line per EditorApplication.update tick while playing; during the first-play stall
    /// the gap (or the ShaderCompileInputManager counters) names the culprit.
    /// Safe to delete: nothing references it.
    /// </summary>
    [InitializeOnLoad]
    static class StartupProbe
    {
        const string Path_ = @"G:\LOCAL_LLM\Sandbox\editor_heartbeat.log";
        static double _lastT;
        static StreamWriter _w;

        static StartupProbe()
        {
            EditorApplication.playModeStateChanged += OnState;
        }

        static void OnState(PlayModeStateChange c)
        {
            if (c == PlayModeStateChange.ExitingEditMode || c == PlayModeStateChange.EnteredPlayMode)
            {
                _w?.Dispose(); _w = null;
                try
                {
                    _w = new StreamWriter(Path_, true) { AutoFlush = true };
                    _w.WriteLine("### " + DateTime.Now.ToString("HH:mm:ss.fff") + " " + c);
                }
                catch { }
                _lastT = Time.realtimeSinceStartupAsDouble;
                EditorApplication.update += Tick;
            }
            else if (c == PlayModeStateChange.ExitingPlayMode)
            {
                EditorApplication.update -= Tick;
                _w?.Dispose(); _w = null;
            }
        }

        static void Tick()
        {
            if (_w == null) return;
            double now = Time.realtimeSinceStartupAsDouble;
            double d = (now - _lastT) * 1000.0;
            _lastT = now;
            string shaders = "";
            try
            {
                Type t = null;
                foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
                {
                    t = asm.GetType("UnityEditor.ShaderCompilation.ShaderCompileInputManager")
                     ?? asm.GetType("UnityEditor.ShaderCompileInputManager");
                    if (t != null) break;
                }
                if (t == null) shaders = "no-type";
                else
                {
                    const System.Reflection.BindingFlags F = System.Reflection.BindingFlags.Static |
                        System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
                    shaders = "active=" + Prop(t, F, "NumActiveCompilationRequests")
                        + " queued=" + Prop(t, F, "NumQueuedCompilationRequests")
                        + " progress=" + Prop(t, F, "CompilationProgress")
                        + " warmupDone=" + Prop(t, F, "IsWarmupDone");
                }
            }
            catch (Exception e) { shaders = "err:" + e.Message; }
            _w.WriteLine(DateTime.Now.ToString("HH:mm:ss.fff") + " dt=" + d.ToString("0") + "ms fc=" + Time.frameCount
                + " isCompiling=" + EditorApplication.isCompiling + " " + shaders);
        }

        static string Prop(Type t, System.Reflection.BindingFlags f, string name)
        {
            var p = t.GetProperty(name, f);
            if (p == null) return "?";
            try { return Convert.ToString(p.GetValue(null)); } catch { return "x"; }
        }
    }
}
