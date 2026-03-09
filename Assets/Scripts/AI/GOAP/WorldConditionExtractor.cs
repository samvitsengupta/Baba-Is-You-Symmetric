// WorldConditionExtractor.cs
// Derives boolean WorldConditions from concrete WorldState + RuleIndex.
// This is the bridge between the game simulation and the GOAP symbolic layer.
// Runs once per tick before GOAP planning.

using BabaRGS.Core.State;
using BabaRGS.Core.Rules;

namespace BabaRGS.AI.GOAP
{
    public sealed class WorldConditionExtractor
    {
        public WorldConditions Extract(WorldState state, RuleIndex rules)
        {
            var wc = WorldConditions.Empty;

            bool hasYou = false;
            bool hasWin = false;
            bool youOnWin = false;

            // Single pass over entities for agency and victory facts.
            foreach (var e in state.Entities)
            {
                if (e.Kind != EntityKind.Object || e.ObjectType == null) continue;
                var t = e.ObjectType.Value;

                bool isYou = rules.HasProperty(t, PropertyType.You);
                bool isWin = rules.HasProperty(t, PropertyType.Win);

                if (isYou) hasYou = true;
                if (isWin) hasWin = true;

                // Check for YOU-on-WIN overlap.
                if (isYou && !youOnWin)
                {
                    var occ = state.GetOccupants(e.Pos);
                    for (int i = 0; i < occ.Count; i++)
                    {
                        if (!state.TryGetEntity(occ[i], out var other)) continue;
                        if (other.Kind != EntityKind.Object || other.ObjectType == null) continue;
                        if (other.Id == e.Id) continue;
                        if (rules.HasProperty(other.ObjectType.Value, PropertyType.Win))
                        {
                            youOnWin = true;
                            break;
                        }
                    }
                }
            }

            if (hasYou) wc = wc.With(WorldFact.HasYou);
            if (hasWin) wc = wc.With(WorldFact.HasWin);
            if (youOnWin) wc = wc.With(WorldFact.YouOnWinCell);

            // Check word tile availability for sentence formation.
            if (CanFormSentence(state, WordType.You))
                wc = wc.With(WorldFact.CanFormYouSentence);
            if (CanFormSentence(state, WordType.Win))
                wc = wc.With(WorldFact.CanFormWinSentence);

            return wc;
        }

        // Can we form a NOUN-IS-PROPERTY sentence for the given property?
        // Requires: at least one NOUN word tile, an IS tile, and the property tile exist on the board.
        private static bool CanFormSentence(WorldState state, WordType targetProperty)
        {
            bool hasNoun = false;
            bool hasIs = false;
            bool hasProperty = false;

            foreach (var e in state.Entities)
            {
                if (e.Kind != EntityKind.WordTile || e.WordType == null) continue;
                var w = e.WordType.Value;

                if (w == WordType.Is) hasIs = true;
                else if (w == targetProperty) hasProperty = true;
                else if (IsNounWord(w)) hasNoun = true;

                if (hasNoun && hasIs && hasProperty) return true;
            }

            return false;
        }

        private static bool IsNounWord(WordType w)
            => WordCategoryTable.IsNoun(w);
    }
}
