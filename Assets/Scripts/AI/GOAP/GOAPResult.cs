// GOAPResult.cs
// Result from the GOAP backward chaining planner.
// Contains an ordered list of symbolic actions forming the plan (first = most immediate).

using System.Collections.Generic;

namespace BabaRGS.AI.GOAP
{
    public readonly struct GOAPResult
    {
        public readonly bool Success;

        // Ordered list: first action is what the agent should pursue now.
        public readonly IReadOnlyList<SymbolicAction> Actions;

        public readonly float TotalCost;

        private GOAPResult(bool success, IReadOnlyList<SymbolicAction> actions, float totalCost)
        {
            Success = success;
            Actions = actions;
            TotalCost = totalCost;
        }

        public static GOAPResult Fail()
            => new(false, System.Array.Empty<SymbolicAction>(), float.MaxValue);

        public static GOAPResult SuccessPlan(List<SymbolicAction> actions, float totalCost)
            => new(true, actions ?? new List<SymbolicAction>(), totalCost);

        // Convenience: the first symbolic action to pursue (null if failed or empty).
        public SymbolicAction ImmediateAction
            => Success && Actions.Count > 0 ? Actions[0] : null;
    }
}
