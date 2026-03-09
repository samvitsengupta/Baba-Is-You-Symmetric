// SymbolicActionRegistry.cs
// Generates symbolic actions dynamically by scanning the board.
// Falls back to static Level 1 actions if no state is available.

using System.Collections.Generic;
using BabaRGS.Core.State;
using BabaRGS.Core.Rules;

namespace BabaRGS.AI.GOAP
{
    public static class SymbolicActionRegistry
    {
        private static readonly DynamicActionGenerator _generator = new();

        // Dynamic: scan the board and generate all viable actions.
        public static List<SymbolicAction> BuildActions(WorldState state, RuleIndex rules)
        {
            return _generator.GenerateActions(state, rules);
        }

        // Legacy fallback for contexts without state (kept for compatibility).
        public static List<SymbolicAction> BuildLevel1Actions()
        {
            return new List<SymbolicAction>
            {
                new SymbolicAction(
                    name: "ReachWin",
                    requiredTrue: WorldConditions.From(WorldFact.HasYou, WorldFact.HasWin),
                    requiredFalse: WorldConditions.Empty,
                    effectsAdd: WorldConditions.From(WorldFact.YouOnWinCell),
                    effectsRemove: WorldConditions.Empty,
                    cost: 1.0f,
                    goalMapping: GoalMappingKey.ReachWin
                ),
                new SymbolicAction(
                    name: "FormSentence_Flag_Win",
                    requiredTrue: WorldConditions.From(WorldFact.HasYou, WorldFact.CanFormWinSentence),
                    requiredFalse: WorldConditions.From(WorldFact.HasWin),
                    effectsAdd: WorldConditions.From(WorldFact.HasWin),
                    effectsRemove: WorldConditions.Empty,
                    cost: 5.0f,
                    goalMapping: GoalMappingKey.FormSentence,
                    parameters: new Dictionary<string, string>
                    {
                        ["noun"] = "Flag",
                        ["property"] = "Win"
                    }
                ),
                new SymbolicAction(
                    name: "FormSentence_Baba_You",
                    requiredTrue: WorldConditions.From(WorldFact.CanFormYouSentence),
                    requiredFalse: WorldConditions.From(WorldFact.HasYou),
                    effectsAdd: WorldConditions.From(WorldFact.HasYou),
                    effectsRemove: WorldConditions.Empty,
                    cost: 10.0f,
                    goalMapping: GoalMappingKey.FormSentence,
                    parameters: new Dictionary<string, string>
                    {
                        ["noun"] = "Baba",
                        ["property"] = "You"
                    }
                ),
            };
        }
    }
}
