// GOAPPlanner.cs
// Backward chaining planner over symbolic actions.
//
// Starting from a terminal goal (e.g., {YouOnWinCell}), works backward:
//   1. What facts are unsatisfied in the current world?
//   2. Which actions produce those facts as effects?
//   3. Add that action's preconditions as new unsatisfied facts.
//   4. Repeat until all facts are satisfied by the current world state.
//
// Uses A* with action cost to prefer cheaper symbolic plans.
// The result is an ordered list of symbolic actions (first = most immediate).

using System.Collections.Generic;

namespace BabaRGS.AI.GOAP
{
    public sealed class GOAPPlanner
    {
        private sealed class Node
        {
            // The set of facts we still need to be true.
            public readonly WorldConditions Goal;

            // Symbolic actions chosen so far, in execution order (first = most immediate).
            public readonly List<SymbolicAction> Actions;

            public readonly float Cost;

            public Node(WorldConditions goal, List<SymbolicAction> actions, float cost)
            {
                Goal = goal;
                Actions = actions;
                Cost = cost;
            }
        }

        private const int MaxIterations = 256;

        public GOAPResult Plan(
            WorldConditions currentWorld,
            WorldConditions terminalGoal,
            IReadOnlyList<SymbolicAction> actionLibrary)
        {
            if (currentWorld.SatisfiesAll(terminalGoal))
                return GOAPResult.SuccessPlan(new List<SymbolicAction>(), 0f);

            var open = new List<Node>();
            var closed = new HashSet<ulong>();

            open.Add(new Node(terminalGoal, new List<SymbolicAction>(), 0f));

            int iterations = 0;

            while (open.Count > 0 && iterations < MaxIterations)
            {
                iterations++;

                // Pop cheapest node.
                int bestIdx = 0;
                for (int i = 1; i < open.Count; i++)
                {
                    if (open[i].Cost < open[bestIdx].Cost)
                        bestIdx = i;
                }
                var current = open[bestIdx];
                open.RemoveAt(bestIdx);

                // All required facts are present in the current world — plan complete.
                if (currentWorld.SatisfiesAll(current.Goal))
                    return GOAPResult.SuccessPlan(current.Actions, current.Cost);

                if (closed.Contains(current.Goal.RawBits))
                    continue;
                closed.Add(current.Goal.RawBits);

                // Which facts are missing?
                var unsatisfied = currentWorld.Unsatisfied(current.Goal);

                for (int i = 0; i < actionLibrary.Count; i++)
                {
                    var action = actionLibrary[i];

                    // Does this action provide anything we need?
                    if (!action.EffectsAdd.OverlapsWith(unsatisfied))
                        continue;

                    // Would this action remove a fact we need?
                    if (action.EffectsRemove.OverlapsWith(current.Goal))
                        continue;

                    // Build new goal:
                    //   Remove facts this action provides (they're "handled" by this action).
                    //   Add this action's preconditions (they become new requirements).
                    ulong goalBits = current.Goal.RawBits;
                    ulong providedBits = action.EffectsAdd.RawBits;
                    ulong precondBits = action.RequiredTrue.RawBits;
                    var newGoal = new WorldConditions((goalBits & ~providedBits) | precondBits);

                    // Prepend action (it's more immediate than actions already in the list).
                    var newActions = new List<SymbolicAction>(current.Actions.Count + 1);
                    newActions.Add(action);
                    newActions.AddRange(current.Actions);

                    open.Add(new Node(newGoal, newActions, current.Cost + action.Cost));
                }
            }

            return GOAPResult.Fail();
        }
    }
}
