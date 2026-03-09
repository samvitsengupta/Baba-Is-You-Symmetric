// SentenceScanner.cs
// Scans the grid for sentences matching the grammar:
//
//   NOUN  VERB  PROPERTY  [CONJUNCTION  PROPERTY]*
//
// Examples:
//   BABA IS YOU              → Sentence(Baba, You)
//   BABA IS YOU AND SINK     → Sentence(Baba, You) + Sentence(Baba, Sink)
//   FLAG IS WIN AND FLOAT    → Sentence(Flag, Win)  + Sentence(Flag, Float)
//
// English crossword rules: sentences read left-to-right (dx=+1) or
// top-to-bottom (dy=-1, since higher Y = higher on screen).
// Crossings are handled naturally: a tile can participate in both directions.

using System.Collections.Generic;
using BabaRGS.Core.State;

namespace BabaRGS.Core.Rules
{
    public readonly struct Sentence
    {
        public readonly WordType Noun;
        public readonly WordType Property;
        public readonly bool IsVertical;
        public readonly CellCoord Start;
        public readonly int Dx;
        public readonly int Dy;

        public Sentence(WordType noun, WordType property, bool isVertical, CellCoord start, int dx, int dy)
        {
            Noun = noun;
            Property = property;
            IsVertical = isVertical;
            Start = start;
            Dx = dx;
            Dy = dy;
        }

        public override string ToString()
            => $"{Noun} IS {Property} ({(IsVertical ? "V" : "H")} @ {Start})";
    }

    public sealed class SentenceScanner
    {
        public List<Sentence> Scan(WorldState state)
        {
            var outSentences = new List<Sentence>();

            for (int y = 0; y < state.Grid.Height; y++)
            {
                for (int x = 0; x < state.Grid.Width; x++)
                {
                    var start = new CellCoord(x, y);
                    TryMatchSentence(state, start, dx: 1, dy: 0, isVertical: false, outSentences);
                    TryMatchSentence(state, start, dx: 0, dy: -1, isVertical: true, outSentences);
                }
            }

            return outSentences;
        }

        // Grammar: NOUN VERB PROPERTY [CONJUNCTION PROPERTY]*
        // Emits one Sentence per NOUN-PROPERTY pair found.
        private static void TryMatchSentence(
            WorldState state,
            CellCoord start,
            int dx,
            int dy,
            bool isVertical,
            List<Sentence> outSentences)
        {
            // Cell 0: NOUN
            if (!TryGetWordAt(state, start, out var nounWord)) return;
            if (!WordCategoryTable.IsNoun(nounWord)) return;

            // Cell 1: VERB
            var verbCell = start.Offset(dx, dy);
            if (!state.Grid.InBounds(verbCell)) return;
            if (!TryGetWordAt(state, verbCell, out var verbWord)) return;
            if (!WordCategoryTable.IsVerb(verbWord)) return;

            // Cell 2: first PROPERTY
            var propCell = start.Offset(2 * dx, 2 * dy);
            if (!state.Grid.InBounds(propCell)) return;
            if (!TryGetWordAt(state, propCell, out var propWord)) return;
            if (!WordCategoryTable.IsProperty(propWord)) return;

            outSentences.Add(new Sentence(nounWord, propWord, isVertical, start, dx, dy));

            // Continue: [CONJUNCTION PROPERTY]*
            int step = 3;
            while (true)
            {
                var conjCell = start.Offset(step * dx, step * dy);
                if (!state.Grid.InBounds(conjCell)) break;
                if (!TryGetWordAt(state, conjCell, out var conjWord)) break;
                if (!WordCategoryTable.IsConjunction(conjWord)) break;

                var nextPropCell = start.Offset((step + 1) * dx, (step + 1) * dy);
                if (!state.Grid.InBounds(nextPropCell)) break;
                if (!TryGetWordAt(state, nextPropCell, out var nextPropWord)) break;
                if (!WordCategoryTable.IsProperty(nextPropWord)) break;

                outSentences.Add(new Sentence(nounWord, nextPropWord, isVertical, start, dx, dy));
                step += 2;
            }
        }

        private static bool TryGetWordAt(WorldState state, CellCoord c, out WordType word)
        {
            word = default;
            var occ = state.GetOccupants(c);
            for (int i = 0; i < occ.Count; i++)
            {
                if (!state.TryGetEntity(occ[i], out var e)) continue;
                if (e.Kind != EntityKind.WordTile) continue;
                word = e.WordType!.Value;
                return true;
            }
            return false;
        }
    }
}
