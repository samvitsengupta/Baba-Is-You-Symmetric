// SentenceThreatField.cs
// Per-sentence threat level based on proximity of non-owner agents.
// High threat → PreserveSentence reward scales up.
// Consumed by OpportunityScorer to prioritize guarding threatened sentences.

using System.Collections.Generic;
using BabaRGS.Core.State;
using BabaRGS.Core.Rules;

namespace BabaRGS.AI.Fields
{
    public sealed class SentenceThreatField
    {
        private readonly SentenceScanner _sentenceScanner = new();
        private readonly List<float> _threatLevels = new();

        /// <summary>Threat level for sentence at index i (matching SentenceScanner order).</summary>
        public IReadOnlyList<float> ThreatLevels => _threatLevels;

        /// <summary>
        /// Build threat levels for all active sentences.
        /// Threat = max(0, 1 - nearestAgentDist / maxRange) for the closest
        /// non-sentence-member agent to any tile in the sentence.
        /// </summary>
        public void Build(WorldState state, RuleIndex rules, float maxRange = 6f)
        {
            _threatLevels.Clear();

            var sentences = _sentenceScanner.Scan(state);

            // Collect positions of all YOU-controlled objects.
            var agentPositions = new List<CellCoord>();
            foreach (var e in state.Entities)
            {
                if (e.Kind != EntityKind.Object || e.ObjectType == null) continue;
                if (rules.HasProperty(e.ObjectType.Value, PropertyType.You)
                    || rules.HasProperty(e.ObjectType.Value, PropertyType.Us))
                    agentPositions.Add(e.Pos);
            }

            for (int i = 0; i < sentences.Count; i++)
            {
                var s = sentences[i];
                // Three tile positions of this sentence.
                var t0 = s.Start;
                var t1 = s.Start.Offset(s.Dx, s.Dy);
                var t2 = s.Start.Offset(2 * s.Dx, 2 * s.Dy);

                float minDist = float.MaxValue;

                for (int a = 0; a < agentPositions.Count; a++)
                {
                    var ap = agentPositions[a];
                    // Skip agents sitting ON sentence tiles (they're part of it or guarding).
                    if (ap.Equals(t0) || ap.Equals(t1) || ap.Equals(t2)) continue;

                    float d0 = ManhattanDist(ap, t0);
                    float d1 = ManhattanDist(ap, t1);
                    float d2 = ManhattanDist(ap, t2);
                    float closest = d0 < d1 ? (d0 < d2 ? d0 : d2) : (d1 < d2 ? d1 : d2);

                    if (closest < minDist)
                        minDist = closest;
                }

                // Threat: 1.0 when agent is adjacent, 0.0 when beyond maxRange.
                float threat = minDist < float.MaxValue
                    ? System.Math.Max(0f, 1f - minDist / maxRange)
                    : 0f;

                _threatLevels.Add(threat);
            }
        }

        private static float ManhattanDist(CellCoord a, CellCoord b)
        {
            return System.Math.Abs(a.X - b.X) + System.Math.Abs(a.Y - b.Y);
        }
    }
}
