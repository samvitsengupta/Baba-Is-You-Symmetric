// GoalMapper.cs
// Maps GOAP SymbolicAction → concrete IGoal for the BFS planner.
// Uses DynamicGoal with lambda predicates — no separate goal class per action type.

using BabaRGS.Core.State;
using BabaRGS.Core.Rules;
using BabaRGS.AI.Goals;

namespace BabaRGS.AI.GOAP
{
    public sealed class GoalMapper
    {
        public IGoal Map(SymbolicAction action)
        {
            switch (action.GoalMapping)
            {
                case GoalMappingKey.ReachWin:
                    return MakeReachWinGoal();

                case GoalMappingKey.FormSentence:
                    return MakeFormSentenceGoal(action);

                case GoalMappingKey.RestoreYou:
                    return MakeRestoreYouGoal();

                case GoalMappingKey.BreakSentence:
                    return MakeBreakSentenceGoal(action);

                default:
                    return MakeReachWinGoal();
            }
        }

        private static IGoal MakeReachWinGoal()
        {
            return new DynamicGoal("Reach WIN", (state, rules) =>
            {
                // Any YOU object on the same cell as any WIN object.
                foreach (var e in state.Entities)
                {
                    if (e.Kind != EntityKind.Object || e.ObjectType == null) continue;
                    if (!rules.HasProperty(e.ObjectType.Value, PropertyType.You)) continue;

                    var occ = state.GetOccupants(e.Pos);
                    for (int i = 0; i < occ.Count; i++)
                    {
                        if (!state.TryGetEntity(occ[i], out var other)) continue;
                        if (other.Kind != EntityKind.Object || other.ObjectType == null) continue;
                        if (rules.HasProperty(other.ObjectType.Value, PropertyType.Win))
                            return true;
                    }
                }
                return false;
            });
        }

        private static IGoal MakeFormSentenceGoal(SymbolicAction action)
        {
            // Read noun/property from action parameters.
            if (!action.Parameters.TryGetValue("noun", out var nounStr) ||
                !action.Parameters.TryGetValue("property", out var propStr))
            {
                // Fallback: unsatisfiable goal.
                return new DynamicGoal($"FormSentence(?)", (_, __) => false);
            }

            if (!WordMapping.TryParseNoun(nounStr, out var nounWord) ||
                !WordMapping.TryParseProperty(propStr, out var propWord))
            {
                return new DynamicGoal($"FormSentence({nounStr} IS {propStr})", (_, __) => false);
            }

            // Map word types to semantic types.
            if (!WordMapping.TryMapNoun(nounWord, out var objType) ||
                !WordMapping.TryMapProperty(propWord, out var propType))
            {
                return new DynamicGoal($"FormSentence({nounStr} IS {propStr})", (_, __) => false);
            }

            // Capture in closure.
            var capturedObj = objType;
            var capturedProp = propType;
            var name = $"Form {nounStr} IS {propStr}";

            return new DynamicGoal(name, (state, rules) =>
                rules.HasProperty(capturedObj, capturedProp));
        }

        private static IGoal MakeBreakSentenceGoal(SymbolicAction action)
        {
            if (!action.Parameters.TryGetValue("noun", out var nounStr) ||
                !action.Parameters.TryGetValue("property", out var propStr))
            {
                return new DynamicGoal($"BreakSentence(?)", (_, __) => false);
            }

            if (!WordMapping.TryParseNoun(nounStr, out var nounWord) ||
                !WordMapping.TryParseProperty(propStr, out var propWord))
            {
                return new DynamicGoal($"BreakSentence({nounStr} IS {propStr})", (_, __) => false);
            }

            if (!WordMapping.TryMapNoun(nounWord, out var objType) ||
                !WordMapping.TryMapProperty(propWord, out var propType))
            {
                return new DynamicGoal($"BreakSentence({nounStr} IS {propStr})", (_, __) => false);
            }

            var capturedObj = objType;
            var capturedProp = propType;
            var name = $"Break {nounStr} IS {propStr}";

            // Satisfied when the rule no longer exists.
            return new DynamicGoal(name, (state, rules) =>
                !rules.HasProperty(capturedObj, capturedProp));
        }

        private static IGoal MakeRestoreYouGoal()
        {
            return new DynamicGoal("Restore YOU", (state, rules) =>
            {
                foreach (var e in state.Entities)
                {
                    if (e.Kind != EntityKind.Object || e.ObjectType == null) continue;
                    if (rules.HasProperty(e.ObjectType.Value, PropertyType.You))
                        return true;
                }
                return false;
            });
        }
    }
}
