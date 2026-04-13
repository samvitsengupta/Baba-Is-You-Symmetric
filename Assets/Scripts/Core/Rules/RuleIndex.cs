// RuleIndex.cs
// Builds fast lookup structures from a RuleSet.
//
// Why this exists:
// - The simulator and AI ask questions like "is BABA YOU?"
// - Scanning the RuleSet list every time would be slow in planning loops.
// - So we build a small index once per step.
//
// Level 1 supports only: YOU and WIN, but the structure is generic.

using System.Collections.Generic;
using BabaRGS.Core.State;

namespace BabaRGS.Core.Rules
{
    public sealed class RuleIndex
    {
        // For each object type, which properties are active.
        private readonly Dictionary<ObjectType, HashSet<PropertyType>> _propsByObject = new();

        // Convenience caches (often asked).
        private readonly HashSet<ObjectType> _youTypes = new();
        private readonly HashSet<ObjectType> _winTypes = new();
        private readonly HashSet<ObjectType> _usTypes = new();

        private RuleIndex() { }

        public static RuleIndex Build(RuleSet rules)
        {
            var idx = new RuleIndex();

            var list = rules.Rules;
            for (int i = 0; i < list.Count; i++)
            {
                var r = list[i];

                if (!idx._propsByObject.TryGetValue(r.Subject, out var set))
                {
                    set = new HashSet<PropertyType>();
                    idx._propsByObject[r.Subject] = set;
                }
                set.Add(r.Property);

                // Maintain caches for fast common checks.
                if (r.Property == PropertyType.You) idx._youTypes.Add(r.Subject);
                if (r.Property == PropertyType.Win) idx._winTypes.Add(r.Subject);
                if (r.Property == PropertyType.Us) idx._usTypes.Add(r.Subject);
            }

            return idx;
        }

        public bool HasProperty(ObjectType obj, PropertyType prop)
        {
            if (!_propsByObject.TryGetValue(obj, out var set)) return false;
            return set.Contains(prop);
        }

        public IReadOnlyCollection<ObjectType> YouTypes => _youTypes;
        public IReadOnlyCollection<ObjectType> WinTypes => _winTypes;
        public IReadOnlyCollection<ObjectType> UsTypes => _usTypes;
    }
}
