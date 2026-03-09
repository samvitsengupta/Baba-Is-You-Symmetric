// DynamicActionGenerator.cs
// Scans the board and generates all viable symbolic actions for GOAP.
// Replaces the hardcoded SymbolicActionRegistry with board-aware discovery.
//
// Discovers:
//   - ReachWin: walk a YOU object onto a WIN object
//   - FormSentence(noun, property): for each NOUN tile × PROPERTY tile not yet active
//   - BreakSentence(noun, property): for each active sentence on the board

using System;
using System.Collections.Generic;
using BabaRGS.Core.State;
using BabaRGS.Core.Rules;
using BabaRGS.AI.Fields;

namespace BabaRGS.AI.GOAP
{
    public sealed class DynamicActionGenerator
    {
        private readonly SentenceScanner _scanner = new();

        public List<SymbolicAction> GenerateActions(WorldState state, RuleIndex currentRules)
        {
            var actions = new List<SymbolicAction>();

            // Collect available word tiles by category.
            var nounWords = new HashSet<WordType>();
            var propertyWords = new HashSet<WordType>();
            bool hasIsTile = false;

            foreach (var e in state.Entities)
            {
                if (e.Kind != EntityKind.WordTile || e.WordType == null) continue;
                var w = e.WordType.Value;

                if (WordCategoryTable.IsNoun(w)) nounWords.Add(w);
                else if (WordCategoryTable.IsProperty(w)) propertyWords.Add(w);
                else if (WordCategoryTable.IsVerb(w)) hasIsTile = true;
            }

            // ReachWin: always available as a terminal action.
            actions.Add(new SymbolicAction(
                name: "ReachWin",
                requiredTrue: WorldConditions.From(WorldFact.HasYou, WorldFact.HasWin),
                requiredFalse: WorldConditions.Empty,
                effectsAdd: WorldConditions.From(WorldFact.YouOnWinCell),
                effectsRemove: WorldConditions.Empty,
                cost: 1.0f,
                goalMapping: GoalMappingKey.ReachWin
            ));

            // FormSentence: for each noun × property combination that isn't already active.
            if (hasIsTile)
            {
                foreach (var noun in nounWords)
                {
                    if (!WordMapping.TryMapNoun(noun, out var objType)) continue;

                    foreach (var prop in propertyWords)
                    {
                        if (!WordMapping.TryMapProperty(prop, out var propType)) continue;

                        // Skip if this rule is already active.
                        if (currentRules.HasProperty(objType, propType)) continue;

                        // Skip self-WIN: forming X IS WIN when X IS YOU is active (and vice versa).
                        // The simulator requires YOU and WIN to be DIFFERENT entities on the same cell.
                        if (propType == PropertyType.Win && currentRules.HasProperty(objType, PropertyType.You))
                            continue;
                        if (propType == PropertyType.You && currentRules.HasProperty(objType, PropertyType.Win))
                            continue;

                        // Determine which WorldFact this formation produces.
                        var effectFact = GetEffectFact(propType);
                        var preReqFact = GetCanFormFact(propType);

                        var requiredTrue = WorldConditions.From(WorldFact.HasYou);
                        if (preReqFact != null)
                            requiredTrue = requiredTrue.With(preReqFact.Value);

                        var requiredFalse = WorldConditions.Empty;
                        if (effectFact != null)
                            requiredFalse = WorldConditions.From(effectFact.Value);

                        var effectsAdd = WorldConditions.Empty;
                        if (effectFact != null)
                            effectsAdd = WorldConditions.From(effectFact.Value);

                        actions.Add(new SymbolicAction(
                            name: $"FormSentence_{noun}_{prop}",
                            requiredTrue: requiredTrue,
                            requiredFalse: requiredFalse,
                            effectsAdd: effectsAdd,
                            effectsRemove: WorldConditions.Empty,
                            cost: 5.0f,
                            goalMapping: GoalMappingKey.FormSentence,
                            parameters: new Dictionary<string, string>
                            {
                                ["noun"] = noun.ToString(),
                                ["property"] = prop.ToString()
                            }
                        ));
                    }
                }
            }

            // BreakSentence: for each active sentence on the board.
            var sentences = _scanner.Scan(state);
            var seenBreaks = new HashSet<(WordType, WordType)>();

            for (int i = 0; i < sentences.Count; i++)
            {
                var s = sentences[i];
                var key = (s.Noun, s.Property);
                if (seenBreaks.Contains(key)) continue;
                seenBreaks.Add(key);

                if (!WordMapping.TryMapNoun(s.Noun, out var objType)) continue;
                if (!WordMapping.TryMapProperty(s.Property, out var propType)) continue;

                var effectFact = GetEffectFact(propType);
                var effectsRemove = WorldConditions.Empty;
                if (effectFact != null)
                    effectsRemove = WorldConditions.From(effectFact.Value);

                actions.Add(new SymbolicAction(
                    name: $"BreakSentence_{s.Noun}_{s.Property}",
                    requiredTrue: WorldConditions.From(WorldFact.HasYou),
                    requiredFalse: WorldConditions.Empty,
                    effectsAdd: WorldConditions.Empty,
                    effectsRemove: effectsRemove,
                    cost: 3.0f,
                    goalMapping: GoalMappingKey.BreakSentence,
                    parameters: new Dictionary<string, string>
                    {
                        ["noun"] = s.Noun.ToString(),
                        ["property"] = s.Property.ToString()
                    }
                ));
            }

            return actions;
        }

        /// <summary>
        /// Update FormSentence action costs using real spatial costs from the scanner.
        /// Call after scanner.Scan() completes.
        /// </summary>
        public void UpdateCostsFromScanner(
            List<SymbolicAction> actions,
            ConfigurationScanner scanner)
        {
            for (int i = 0; i < actions.Count; i++)
            {
                var action = actions[i];
                if (action.GoalMapping != GoalMappingKey.FormSentence) continue;

                if (!action.Parameters.TryGetValue("noun", out var nounStr) ||
                    !action.Parameters.TryGetValue("property", out var propStr))
                    continue;

                if (!Enum.TryParse<WordType>(nounStr, out var nounWord) ||
                    !Enum.TryParse<WordType>(propStr, out var propWord))
                    continue;

                float best = scanner.GetBestSpatialCost(nounWord, propWord);
                action.Cost = best < float.MaxValue ? best : 100f;
            }
        }

        // Map a property type to the WorldFact it produces.
        private static WorldFact? GetEffectFact(PropertyType propType)
        {
            return propType switch
            {
                PropertyType.You => WorldFact.HasYou,
                PropertyType.Win => WorldFact.HasWin,
                PropertyType.Push => WorldFact.HasPush,
                PropertyType.Stop => WorldFact.HasStop,
                PropertyType.Defeat => WorldFact.HasDefeat,
                PropertyType.Sink => WorldFact.HasSink,
                _ => null
            };
        }

        // Map a property type to the "can form" precondition fact.
        private static WorldFact? GetCanFormFact(PropertyType propType)
        {
            return propType switch
            {
                PropertyType.You => WorldFact.CanFormYouSentence,
                PropertyType.Win => WorldFact.CanFormWinSentence,
                _ => null
            };
        }
    }
}
