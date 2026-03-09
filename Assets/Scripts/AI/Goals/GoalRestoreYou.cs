// GoalRestoreYou.cs
// Goal: restore agency (ensure there exists at least one YOU object).
//
// Why this exists:
// - In Baba, rules can change so that nothing is YOU.
// - If that happens, you can't act meaningfully.
// - This goal lets the system treat "get YOU back" as a first-class objective.
//
// Level 1: this will usually be satisfied immediately because "BABA IS YOU" is present,
// but we keep it because later levels will rely on it.

using BabaRGS.Core.State;
using BabaRGS.Core.Rules;

namespace BabaRGS.AI.Goals
{
    public sealed class GoalRestoreYou : IGoal
    {
        public string DebugName => "Restore YOU (ensure agency)";

        public bool IsSatisfied(WorldState state, RuleIndex rules)
        {
            foreach (var e in state.Entities)
            {
                if (e.Kind != EntityKind.Object || e.ObjectType == null) continue;

                if (rules.HasProperty(e.ObjectType.Value, PropertyType.You))
                    return true;
            }

            return false;
        }
    }
}
