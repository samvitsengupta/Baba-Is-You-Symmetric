// IPlanner.cs
// Planner contract: given a starting state and a goal predicate,
// return a (possibly empty) plan: a sequence of primitive actions.
//
// The planner does NOT decide which goal is important.
// It only answers: "can I reach a state where goal.IsSatisfied == true?"

using BabaRGS.Core.State;
using BabaRGS.Core.Sim;
using BabaRGS.AI.Goals;

namespace BabaRGS.AI.Planning
{
    public interface IPlanner
    {
        PlanResult Plan(WorldState start, IGoal goal, PlanningBudget budget, WorldSimulator sim,
            int agentId, ObjectType? boundType = null);
    }
}
