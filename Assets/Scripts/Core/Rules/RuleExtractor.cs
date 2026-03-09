// RuleExtractor.cs
// Converts detected sentences into executable rules.
//
// Pipeline:
//   WorldState -> SentenceScanner -> sentences -> RuleSet
//
// Uses WordMapping for token→semantic type conversion (shared with GoalMapper).
// If a sentence contains tokens we don't understand, we ignore it (safe default).

using BabaRGS.Core.State;

namespace BabaRGS.Core.Rules
{
    public sealed class RuleExtractor
    {
        private readonly SentenceScanner _scanner = new();
        private readonly RuleSet _scratch = new();

        // Returns a RuleSet representing the rules active *in this state*.
        // We return the same RuleSet instance each call (scratch) to reduce allocations.
        // Treat it as immutable by convention outside this class.
        public RuleSet Extract(WorldState state)
        {
            _scratch.Clear();

            var sentences = _scanner.Scan(state);
            for (int i = 0; i < sentences.Count; i++)
            {
                var s = sentences[i];

                if (!WordMapping.TryMapNoun(s.Noun, out var objType))
                    continue;

                if (!WordMapping.TryMapProperty(s.Property, out var prop))
                    continue;

                _scratch.Add(new Rule(objType, prop));
            }

            return _scratch;
        }
    }
}
