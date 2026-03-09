// GoalReachWin.cs
// Goal: win the level.
//
// In Baba-ish terms:
// - "YOU" marks the controllable object(s).
// - "WIN" marks the goal object(s).
// - The goal is satisfied if any YOU overlaps any WIN.
//
// Level 1 note:
// - If "FLAG IS WIN" is not an active sentence, then FLAG won't be WIN, and this goal will not trigger.
// - If you want Level 1 to end when Baba touches Flag regardless of rules,
//   you'd either (a) treat Flag as Win by default in the rules, or (b) use TerminalEvaluator.IsTouchingFlag().
//   Here we keep it consistent with the rule system: WIN must be active.

using BabaRGS.Core.State;
using BabaRGS.Core.Rules;

namespace BabaRGS.AI.Goals
{
    public sealed class GoalReachWin : IGoal
    {
        public string DebugName => "Reach WIN (YOU overlaps WIN)";

        public bool IsSatisfied(WorldState state, RuleIndex rules)
        {
            // Iterate over all objects that are YOU, then check if their cell contains any WIN object.
            foreach (var e in state.Entities)
            {
                if (e.Kind != EntityKind.Object || e.ObjectType == null) continue;

                var objType = e.ObjectType.Value;
                if (!rules.HasProperty(objType, PropertyType.You)) continue;

                var cell = e.Pos;
                var occ = state.GetOccupants(cell);

                for (int i = 0; i < occ.Count; i++)
                {
                    if (!state.TryGetEntity(occ[i], out var other)) continue;
                    if (other.Kind != EntityKind.Object || other.ObjectType == null) continue;

                    if (rules.HasProperty(other.ObjectType.Value, PropertyType.Win))
                        return true;
                }
            }

            return false;
        }
    }
}
