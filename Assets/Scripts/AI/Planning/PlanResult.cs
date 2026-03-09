// PlanResult.cs
// The planner returns this to the agent/controller.
// Keep it simple and debug-friendly.

using System.Collections.Generic;
using BabaRGS.Core.Actions;

namespace BabaRGS.AI.Planning
{
    public readonly struct PlanResult
    {
        public readonly bool Success;
        public readonly List<Action> Actions;

        // Debug counters (super useful when search "mysteriously" fails).
        public readonly int Expanded;
        public readonly int Generated;
        public readonly int Depth;

        public PlanResult(bool success, List<Action> actions, int expanded, int generated, int depth)
        {
            Success = success;
            Actions = actions ?? new List<Action>();
            Expanded = expanded;
            Generated = generated;
            Depth = depth;
        }

        public static PlanResult Fail(int expanded, int generated)
            => new PlanResult(false, new List<Action>(), expanded, generated, depth: 0);

        public static PlanResult SuccessPlan(List<Action> actions, int expanded, int generated)
            => new PlanResult(true, actions, expanded, generated, actions?.Count ?? 0);
    }
}
