// IGoal.cs
// A "goal" is a predicate over WorldState: it answers "is this state a success for this goal?"
//
// Why this abstraction matters:
// - The planner doesn't need to know *why* a goal is desired.
// - The utility scorer decides which goal to pursue.
// - The planner simply tries to reach any state where goal.IsSatisfied(state) == true.

using BabaRGS.Core.State;
using BabaRGS.Core.Rules;

namespace BabaRGS.AI.Goals
{
    public interface IGoal
    {
        // Human-readable label for debug overlays and logs.
        string DebugName { get; }

        // Returns true if the goal is satisfied in the given state (under current rules).
        // Some goals depend on rules (e.g., YOU/WIN), so we pass RuleIndex.
        bool IsSatisfied(WorldState state, RuleIndex rules);
    }
}
