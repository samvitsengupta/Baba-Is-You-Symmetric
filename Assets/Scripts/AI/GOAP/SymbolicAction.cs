// SymbolicAction.cs
// A high-level GOAP action with preconditions, effects, and a mapping to a concrete IGoal.
// These are data-driven: add new actions to the registry without writing new classes.

using System.Collections.Generic;

namespace BabaRGS.AI.GOAP
{
    // Identifies which IGoal factory the GoalMapper should use.
    public enum GoalMappingKey
    {
        ReachWin,
        FormSentence,
        RestoreYou,
        ClearPath,
        BreakSentence,
    }

    public sealed class SymbolicAction
    {
        public readonly string Name;

        // Facts that must be TRUE in the world for this action to be applicable.
        public readonly WorldConditions RequiredTrue;

        // Facts that must be FALSE in the world for this action to be applicable.
        public readonly WorldConditions RequiredFalse;

        // Facts that become TRUE after this action succeeds.
        public readonly WorldConditions EffectsAdd;

        // Facts that become FALSE after this action succeeds.
        public readonly WorldConditions EffectsRemove;

        // Estimated cost for GOAP A* ordering (lower = preferred).
        // Mutable: updated by ConfigurationScanner with real spatial costs.
        public float Cost;

        // Which IGoal factory to use when mapping this to a concrete goal.
        public readonly GoalMappingKey GoalMapping;

        // Parameters for the goal factory (e.g., noun=Flag, property=Win).
        public readonly Dictionary<string, string> Parameters;

        public SymbolicAction(
            string name,
            WorldConditions requiredTrue,
            WorldConditions requiredFalse,
            WorldConditions effectsAdd,
            WorldConditions effectsRemove,
            float cost,
            GoalMappingKey goalMapping,
            Dictionary<string, string> parameters = null)
        {
            Name = name;
            RequiredTrue = requiredTrue;
            RequiredFalse = requiredFalse;
            EffectsAdd = effectsAdd;
            EffectsRemove = effectsRemove;
            Cost = cost;
            GoalMapping = goalMapping;
            Parameters = parameters ?? new Dictionary<string, string>();
        }

        public override string ToString() => Name;
    }
}
