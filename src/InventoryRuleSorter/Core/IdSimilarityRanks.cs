#nullable enable

using System;
using System.Collections.Generic;

namespace InventoryRuleSorter
{
    // Produces a total order once for a prefix tie. A similarity score on a pair is not a comparer.
    internal static class IdSimilarityRanks
    {
        internal static void Reorder(Dictionary<string, int> ranks)
        {
            int count = ranks.Count;
            if (count < 3) return; // Two IDs are already adjacent in first-seen order.
            var ids = new string[count];
            var folded = new string[count];
            foreach (var entry in ranks)
            {
                ids[entry.Value] = entry.Key;
                folded[entry.Value] = entry.Key.ToUpperInvariant();
            }

            // Only positive edges matter. Each is a compact value, not a string or a heap object.
            var edges = new List<(int Score, int Left, int Right)>();
            for (int i = 0; i < count - 1; i++)
            {
                var index = new SubstringIndex(folded[i]);
                for (int j = i + 1; j < count; j++)
                {
                    int score = index.LongestMatch(folded[j]);
                    if (score > 0) edges.Add((score, i, j));
                }
            }
            if (edges.Count == 0) return;
            edges.Sort((a, b) =>
            {
                int cmp = b.Score.CompareTo(a.Score);
                if (cmp != 0) return cmp;
                cmp = (a.Right - a.Left).CompareTo(b.Right - b.Left);
                return cmp != 0 ? cmp : a.Left.CompareTo(b.Left);
            });

            // Keep each component a path. For an endpoint, opposite gives the other endpoint, so
            // testing for cycles and joining distinct paths are both constant-time operations.
            var first = new int[count];
            var second = new int[count];
            var opposite = new int[count];
            Array.Fill(first, -1);
            Array.Fill(second, -1);
            for (int i = 0; i < count; i++) opposite[i] = i;
            int links = 0;
            foreach (var (_, a, b) in edges)
            {
                if (second[a] >= 0 || second[b] >= 0 || opposite[a] == b) continue;
                int endA = opposite[a], endB = opposite[b];
                opposite[endA] = endB;
                opposite[endB] = endA;
                if (first[a] < 0) first[a] = b; else second[a] = b;
                if (first[b] < 0) first[b] = a; else second[b] = a;
                if (++links == count - 1) break;
            }

            // Emit paths in first-appearance order, starting from the earlier of their endpoints.
            var seen = new bool[count];
            int rank = 0;
            for (int i = 0; i < count; i++)
            {
                if (seen[i]) continue;
                int prev = -1, node = i;
                while (second[node] >= 0)
                    (prev, node) = (node, first[node] != prev ? first[node] : second[node]);
                node = Math.Min(node, opposite[node]);
                prev = -1;
                while (node >= 0)
                {
                    seen[node] = true;
                    ranks[ids[node]] = rank++;
                    (prev, node) = (node, first[node] != prev ? first[node] : second[node]);
                }
            }
        }

        // A suffix automaton for one ID. Scanning another ID finds their longest contiguous match
        // in linear time without allocating a matrix (or allocating anything per pair).
        private sealed class SubstringIndex
        {
            private sealed class State
            {
                internal readonly int Length;
                internal int Link;
                internal readonly Dictionary<char, int> Next;

                internal State(int length, int link = -1, Dictionary<char, int>? transitions = null)
                {
                    Length = length;
                    Link = link;
                    Next = transitions == null ? new Dictionary<char, int>() : new Dictionary<char, int>(transitions);
                }
            }

            private readonly List<State> states = new List<State> { new State(0) };

            internal SubstringIndex(string id)
            {
                int last = 0;
                foreach (char c in id)
                {
                    int current = states.Count, p = last;
                    states.Add(new State(states[last].Length + 1));
                    while (p >= 0 && states[p].Next.TryAdd(c, current)) p = states[p].Link;
                    if (p < 0) states[current].Link = 0;
                    else
                    {
                        int q = states[p].Next[c];
                        if (states[p].Length + 1 == states[q].Length) states[current].Link = q;
                        else
                        {
                            // Split q: shorter suffixes reaching q via c need their own length and link.
                            int clone = states.Count;
                            states.Add(new State(states[p].Length + 1, states[q].Link, states[q].Next));
                            while (p >= 0 && states[p].Next.TryGetValue(c, out int next) && next == q)
                            {
                                states[p].Next[c] = clone;
                                p = states[p].Link;
                            }
                            states[q].Link = states[current].Link = clone;
                        }
                    }
                    last = current;
                }
            }

            internal int LongestMatch(string id)
            {
                int state = 0, length = 0, best = 0;
                foreach (char c in id)
                {
                    while (true)
                    {
                        if (states[state].Next.TryGetValue(c, out int next))
                        {
                            state = next;
                            best = Math.Max(best, ++length);
                            break;
                        }
                        if (state == 0) break;
                        state = states[state].Link;
                        length = states[state].Length;
                    }
                }
                return best;
            }
        }
    }
}
