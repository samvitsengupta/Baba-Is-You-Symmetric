// GoalGenerator.cs
// "Advertisements" layer for RGS.
//
// Given the current WorldState (and the currently compiled rules),
// generate a list of candidate goals the agent could pursue right now.
//
// Level 1: keep it extremely simple:
//  - Always advertise "ReachWin" (win when YOU overlaps WIN)
//  - If there is no YOU in the state (rare in Level 1), also advertise "RestoreYou"
//
// As we expand the project, this is where you'll add more goal templates like:
//  - MakeSentence(X IS YOU)
//  - MakeSentence(X IS WIN)
//  - UnblockPath(...)
// etc.

using System.Collections.Generic;
using BabaRGS.Core.State;
using BabaRGS.Core.Rules;
using BabaRGS.AI.Goals;

namespace BabaRGS.AI.GoalGen
{
    public sealed class GoalGenerator
    {
        // Generates candidate goals for a specific agent.
        // We pass RuleIndex in so this class doesn't have to know how rules are extracted.
        public List<IGoal> Generate(WorldState state, RuleIndex rules, int agentId)
        {
            var goals = new List<IGoal>();

            // "Win" goal is always relevant as a top-level objective.
            goals.Add(new GoalReachWin());

            // If the agent has no controllable object (no YOU), the system is effectively stuck.
            // Advertising RestoreYou gives the utility scorer a chance to prioritize recovering control.
            if (!HasAnyYouObject(state, rules))
                goals.Add(new GoalRestoreYou());

            return goals;
        }

        private static bool HasAnyYouObject(WorldState state, RuleIndex rules)
        {
            foreach (var e in state.Entities)
            {
                if (e.Kind != EntityKind.Object || e.ObjectType == null)
                    continue;

                if (rules.HasProperty(e.ObjectType.Value, PropertyType.You))
                    return true;
            }
            return false;
        }
    }
}
