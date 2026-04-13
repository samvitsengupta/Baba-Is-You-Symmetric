// WordCategory.cs
// Single source of truth for word classification.
// All category checks (IsNoun, IsProperty, etc.) go through this table.
// To add a new word: add the enum value in Entity.cs, then add one entry here.

using System.Collections.Generic;
using BabaRGS.Core.State;

namespace BabaRGS.Core.Rules
{
    public enum WordCategory
    {
        Noun,
        Verb,
        Property,
        Conjunction
    }

    public static class WordCategoryTable
    {
        private static readonly Dictionary<WordType, WordCategory> _table = new()
        {
            // Nouns
            [WordType.Baba]  = WordCategory.Noun,
            [WordType.Flag]  = WordCategory.Noun,
            [WordType.Rock]  = WordCategory.Noun,
            [WordType.Wall]  = WordCategory.Noun,
            [WordType.Keke]  = WordCategory.Noun,
            [WordType.Water] = WordCategory.Noun,
            [WordType.Lava]  = WordCategory.Noun,

            // Verbs
            [WordType.Is] = WordCategory.Verb,

            // Properties
            [WordType.You]    = WordCategory.Property,
            [WordType.Win]    = WordCategory.Property,
            [WordType.Push]   = WordCategory.Property,
            [WordType.Stop]   = WordCategory.Property,
            [WordType.Sink]   = WordCategory.Property,
            [WordType.Defeat] = WordCategory.Property,
            [WordType.Float]  = WordCategory.Property,
            [WordType.Hot]    = WordCategory.Property,
            [WordType.Melt]   = WordCategory.Property,
            [WordType.Us]     = WordCategory.Property,

            // Conjunctions
            [WordType.And] = WordCategory.Conjunction,
        };

        public static bool IsNoun(WordType w)
            => _table.TryGetValue(w, out var c) && c == WordCategory.Noun;

        public static bool IsVerb(WordType w)
            => _table.TryGetValue(w, out var c) && c == WordCategory.Verb;

        public static bool IsProperty(WordType w)
            => _table.TryGetValue(w, out var c) && c == WordCategory.Property;

        public static bool IsConjunction(WordType w)
            => _table.TryGetValue(w, out var c) && c == WordCategory.Conjunction;

        public static bool TryGetCategory(WordType w, out WordCategory cat)
            => _table.TryGetValue(w, out cat);
    }
}
