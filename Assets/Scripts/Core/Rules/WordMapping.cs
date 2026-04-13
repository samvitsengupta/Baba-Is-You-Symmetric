// WordMapping.cs
// Shared mapping between WordType tokens and semantic types (ObjectType, PropertyType).
// Used by RuleExtractor, GoalMapper, and DynamicActionGenerator.
// Uses dictionary lookups instead of switch statements — add new entries to expand.

using System;
using System.Collections.Generic;
using BabaRGS.Core.State;

namespace BabaRGS.Core.Rules
{
    public static class WordMapping
    {
        // WordType noun → ObjectType
        private static readonly Dictionary<WordType, ObjectType> _nounToObject = new()
        {
            [WordType.Baba]  = ObjectType.Baba,
            [WordType.Flag]  = ObjectType.Flag,
            [WordType.Rock]  = ObjectType.Rock,
            [WordType.Wall]  = ObjectType.Wall,
            [WordType.Keke]  = ObjectType.Keke,
            [WordType.Water] = ObjectType.Water,
            [WordType.Lava]  = ObjectType.Lava,
        };

        // WordType property → PropertyType
        private static readonly Dictionary<WordType, PropertyType> _wordToProperty = new()
        {
            [WordType.You]    = PropertyType.You,
            [WordType.Win]    = PropertyType.Win,
            [WordType.Push]   = PropertyType.Push,
            [WordType.Stop]   = PropertyType.Stop,
            [WordType.Sink]   = PropertyType.Sink,
            [WordType.Defeat] = PropertyType.Defeat,
            [WordType.Float]  = PropertyType.Float,
            [WordType.Hot]    = PropertyType.Hot,
            [WordType.Melt]   = PropertyType.Melt,
            [WordType.Us]     = PropertyType.Us,
        };

        // Reverse: string name → WordType (for GoalMapper parameter parsing)
        private static readonly Dictionary<string, WordType> _nameToNoun = new();
        private static readonly Dictionary<string, WordType> _nameToProperty = new();

        static WordMapping()
        {
            foreach (var kv in _nounToObject)
                _nameToNoun[kv.Key.ToString()] = kv.Key;
            foreach (var kv in _wordToProperty)
                _nameToProperty[kv.Key.ToString()] = kv.Key;
        }

        public static bool TryMapNoun(WordType w, out ObjectType obj)
            => _nounToObject.TryGetValue(w, out obj);

        public static bool TryMapProperty(WordType w, out PropertyType prop)
            => _wordToProperty.TryGetValue(w, out prop);

        // Reverse mappings for GoalMapper (string param → enum).
        public static bool TryParseNoun(string name, out WordType word)
            => _nameToNoun.TryGetValue(name, out word);

        public static bool TryParseProperty(string name, out WordType word)
            => _nameToProperty.TryGetValue(name, out word);
    }
}
