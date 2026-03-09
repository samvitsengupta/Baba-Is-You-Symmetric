// PropertyResolver.cs
// A thin facade over RuleIndex.
//
// Why have this at all?
// - It gives you a stable API when you later change how rules are stored/indexed.
// - It helps you keep "how do I ask about properties" consistent across code.

using BabaRGS.Core.State;

namespace BabaRGS.Core.Rules
{
    public sealed class PropertyResolver
    {
        private readonly RuleIndex _rules;

        public PropertyResolver(RuleIndex rules)
        {
            _rules = rules;
        }

        public bool IsYou(ObjectType obj) => _rules.HasProperty(obj, PropertyType.You);
        public bool IsWin(ObjectType obj) => _rules.HasProperty(obj, PropertyType.Win);

        // Stubs for later expansion. Keeping them here reduces refactors later.
        public bool IsPush(ObjectType obj) => _rules.HasProperty(obj, PropertyType.Push);
        public bool IsStop(ObjectType obj) => _rules.HasProperty(obj, PropertyType.Stop);
    }
}
