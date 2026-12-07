using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace Resonance.Scenario
{
    /// <summary>
    /// Spec v2 §2 — lightweight stage timers for startup diagnostics. One [PERF] line per Mark,
    /// measuring against real time (works both in the editor and in a build). Enabled=false
    /// silences everything without touching call sites.
    /// </summary>
    public static class VnPerf
    {
        public static bool Enabled = true;
        static double _t0 = -1, _last;
        static readonly Dictionary<string, double> _steps = new Dictionary<string, double>();
        static readonly StringBuilder _sb = new StringBuilder();

        public static void Start(string tag)
        {
            _t0 = Time.realtimeSinceStartupAsDouble;
            _last = _t0;
            _steps.Clear();
            Log("start:" + tag + " (0.0 ms)");
        }

        /// <summary>Time since the previous Mark (or Start), plus the running total.</summary>
        public static void Mark(string name)
        {
            if (_t0 < 0) Start(name);
            double now = Time.realtimeSinceStartupAsDouble;
            double step = (now - _last) * 1000.0;
            double total = (now - _t0) * 1000.0;
            _last = now;
            _steps[name] = step;
            Log(name + " +" + step.ToString("0.0") + " ms (всего " + total.ToString("0.0") + " ms)");
        }

        /// <summary>One-off mark that never overwrites an earlier value with the same name.</summary>
        public static void MarkOnce(string name)
        {
            if (_steps.ContainsKey(name)) return;
            Mark(name);
        }

        public static string Dump()
        {
            _sb.Clear();
            foreach (var kv in _steps) _sb.Append(kv.Key).Append('=').Append(kv.Value.ToString("0.0")).Append("ms ");
            return _sb.ToString();
        }

        static void Log(string s)
        {
            if (!Enabled) return;
            Debug.Log("[PERF] " + s);
            // spec v2 §2: the editor console bridge can go silent after a domain reload —
            // keep a wall-clock timeline on disk too (editor only, failures never touch gameplay)
            if (Application.isEditor)
            {
                try
                {
                    System.IO.File.AppendAllText(@"G:\LOCAL_LLM\Sandbox\startup_perf.log",
                        System.DateTime.Now.ToString("HH:mm:ss.fff") + "  " + s + "\n");
                }
                catch { }
            }
        }
    }
}
