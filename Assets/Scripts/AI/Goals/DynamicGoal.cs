// DynamicGoal.cs
// Generic IGoal backed by a predicate function.
// Created by GoalMapper from GOAP symbolic actions — no separate class per goal type.

using System;
using BabaRGS.Core.State;
using BabaRGS.Core.Rules;

namespace BabaRGS.AI.Goals
{
    public sealed class DynamicGoal : IGoal
    {
        public string DebugName { get; }

        private readonly Func<WorldState, RuleIndex, bool> _predicate;

        public DynamicGoal(string debugName, Func<WorldState, RuleIndex, bool> predicate)
        {
            DebugName = debugName;
            _predicate = predicate;
        }

        public bool IsSatisfied(WorldState state, RuleIndex rules)
            => _predicate(state, rules);
    }
}
