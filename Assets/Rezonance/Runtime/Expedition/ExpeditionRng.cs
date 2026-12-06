namespace Resonance.Expedition
{
    /// <summary>SplitMix64 — deterministic, seed-friendly, no allocations.
    /// Same seed + same call order => identical expedition (spec: save stores seed + full instance).</summary>
    public sealed class ExpRng
    {
        ulong _state;

        public ExpRng(ulong seed) { _state = seed == 0 ? 0x9E3779B97F4A7C15UL : seed; }

        public ulong NextULong()
        {
            _state += 0x9E3779B97F4A7C15UL;
            ulong z = _state;
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
            return z ^ (z >> 31);
        }

        public int Next(int maxExclusive)
        {
            if (maxExclusive <= 0) return 0;
            return (int)(NextULong() % (ulong)maxExclusive);
        }

        public int Next(int minInclusive, int maxInclusive)
        {
            if (maxInclusive <= minInclusive) return minInclusive;
            return minInclusive + (int)(NextULong() % (ulong)(maxInclusive - minInclusive + 1));
        }

        public double NextDouble() => (NextULong() >> 11) * (1.0 / 9007199254740992.0);

        /// <summary>Pick index by weights; returns -1 for empty list.</summary>
        public int Weighted(System.Collections.Generic.IList<int> weights)
        {
            if (weights == null || weights.Count == 0) return -1;
            int total = 0;
            for (int i = 0; i < weights.Count; i++) if (weights[i] > 0) total += weights[i];
            if (total <= 0) return Next(weights.Count);
            int roll = Next(total);
            for (int i = 0; i < weights.Count; i++)
            {
                if (weights[i] <= 0) continue;
                if (roll < weights[i]) return i;
                roll -= weights[i];
            }
            return weights.Count - 1;
        }

        public T Pick<T>(System.Collections.Generic.IList<T> list)
            => list == null || list.Count == 0 ? default : list[Next(list.Count)];

        public bool Chance(int percent) => Next(100) < percent;

        public ulong State => _state;
        public void Restore(ulong state) => _state = state;
    }
}
