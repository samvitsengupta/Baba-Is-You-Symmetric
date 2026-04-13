// RuleSet.cs
// Holds the compiled set of active rules for a given state.
//
// We keep RuleSet intentionally tiny: just a list of "ObjectType has PropertyType" facts.
// The important part is that RuleSet is *derived* from the word tiles in the state.

using System.Collections.Generic;
using BabaRGS.Core.State;

namespace BabaRGS.Core.Rules
{
    public enum PropertyType
    {
        You,
        Win,
        Push,
        Stop,
        Sink,
        Defeat,
        Float,
        Hot,
        Melt,
        Us
    }

    public readonly struct Rule
    {
        public readonly ObjectType Subject;   // e.g., Baba
        public readonly PropertyType Property; // e.g., You

        public Rule(ObjectType subject, PropertyType property)
        {
            Subject = subject;
            Property = property;
        }

        public override string ToString() => $"{Subject} IS {Property}";
    }

    public sealed class RuleSet
    {
        private readonly List<Rule> _rules = new();

        public IReadOnlyList<Rule> Rules => _rules;

        public void Clear() => _rules.Clear();

        public void Add(Rule r) => _rules.Add(r);
    }
}
