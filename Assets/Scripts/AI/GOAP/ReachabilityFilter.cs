// ReachabilityFilter.cs
// Prunes symbolic actions that can't lead to a win.
// For example, "FormSentence(Rock, You)" is pruned if no Rock can reach any WIN object.

using System.Collections.Generic;
using BabaRGS.Core.State;
using BabaRGS.Core.Rules;
using BabaRGS.AI.Heuristics;

namespace BabaRGS.AI.GOAP
{
    public sealed class ReachabilityFilter
    {
        private readonly DistanceField _df = new();

        // Returns a filtered list of actions that are reachable/viable.
        public List<SymbolicAction> Filter(
            List<SymbolicAction> actions,
            WorldState state,
            RuleIndex currentRules)
        {
            var viable = new List<SymbolicAction>(actions.Count);

            for (int i = 0; i < actions.Count; i++)
            {
                if (IsViable(actions[i], state, currentRules))
                    viable.Add(actions[i]);
            }

            return viable;
        }

        private bool IsViable(SymbolicAction action, WorldState state, RuleIndex currentRules)
        {
            // ReachWin and BreakSentence are always viable if their preconditions are met.
            if (action.GoalMapping == GoalMappingKey.ReachWin)
                return true;
            if (action.GoalMapping == GoalMappingKey.BreakSentence)
                return true;

            // FormSentence: check if forming this sentence would let some object reach WIN.
            if (action.GoalMapping == GoalMappingKey.FormSentence)
                return IsFormSentenceViable(action, state, currentRules);

            return true;
        }

        private bool IsFormSentenceViable(SymbolicAction action, WorldState state, RuleIndex currentRules)
        {
            if (!action.Parameters.TryGetValue("noun", out var nounStr) ||
                !action.Parameters.TryGetValue("property", out var propStr))
                return true; // can't evaluate, keep it

            if (!WordMapping.TryParseNoun(nounStr, out var nounWord) ||
                !WordMapping.TryMapNoun(nounWord, out var objType))
                return true;

            if (!WordMapping.TryParseProperty(propStr, out var propWord) ||
                !WordMapping.TryMapProperty(propWord, out var propType))
                return true;

            // If this is forming a YOU sentence, check if the noun objects can reach any WIN.
            if (propType == PropertyType.You)
            {
                // Collect all current WIN object positions.
                var winCells = new List<CellCoord>();
                foreach (var e in state.Entities)
                {
                    if (e.Kind != EntityKind.Object || e.ObjectType == null) continue;
                    if (currentRules.HasProperty(e.ObjectType.Value, PropertyType.Win))
                        winCells.Add(e.Pos);
                }

                if (winCells.Count == 0)
                    return true; // no WIN yet, might be formed later — don't prune

                // Build distance field from WIN objects.
                _df.Build(state.Grid, winCells);

                // Check if any object of the noun type can reach a WIN.
                foreach (var e in state.Entities)
                {
                    if (e.Kind != EntityKind.Object || e.ObjectType == null) continue;
                    if (e.ObjectType.Value != objType) continue;

                    if (_df.Get(e.Pos, state.Grid) < DistanceField.INF)
                        return true; // at least one can reach
                }

                return false; // no object of this type can reach any WIN
            }

            return true;
        }
    }
}
