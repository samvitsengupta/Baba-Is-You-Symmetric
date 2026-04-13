// BoardEvaluator.cs
// Computes a numeric score for the current board state.
// Used by RoundTracker to compare board quality across rounds.

using BabaRGS.Core.Rules;
using BabaRGS.Core.State;

namespace BabaRGS.AI.Rewards
{
    public sealed class BoardEvaluator
    {
        private readonly SentenceScanner _sentenceScanner = new();

        /// <summary>
        /// Score the board: more active sentences, YOU types, and WIN types are better.
        /// Dormant word tiles (not part of any sentence) are a small negative.
        /// </summary>
        public float Evaluate(WorldState state, RuleIndex rules)
        {
            var sentences = _sentenceScanner.Scan(state);
            int activeSentences = sentences.Count;
            int youTypes = rules.YouTypes.Count;
            int winTypes = rules.WinTypes.Count;

            // Count word tiles not participating in any active sentence.
            var sentenceCells = new System.Collections.Generic.HashSet<CellCoord>();
            for (int i = 0; i < sentences.Count; i++)
            {
                var s = sentences[i];
                sentenceCells.Add(s.Start);
                sentenceCells.Add(s.Start.Offset(s.Dx, s.Dy));
                sentenceCells.Add(s.Start.Offset(2 * s.Dx, 2 * s.Dy));
            }

            int dormant = 0;
            foreach (var e in state.Entities)
            {
                if (e.Kind != EntityKind.WordTile) continue;
                if (!sentenceCells.Contains(e.Pos))
                    dormant++;
            }

            return activeSentences * 10f
                 + youTypes * 20f
                 + winTypes * 15f
                 - dormant * 10f;
        }
    }
}
