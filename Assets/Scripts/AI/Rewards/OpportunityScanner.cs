// OpportunityScanner.cs
// Runs once per tick. Converts the global GOAP plan + board state into
// a menu of reward opportunities offered to all agents.
// Consumes existing fields (ConfigurationScanner, SentenceOpportunityField).

using System;
using System.Collections.Generic;
using BabaRGS.Core.Rules;
using BabaRGS.Core.State;
using BabaRGS.AI.Fields;
using BabaRGS.AI.GOAP;
using UnityEngine;

namespace BabaRGS.AI.Rewards
{
    public sealed class OpportunityScanner
    {
        private readonly List<RewardOpportunity> _opportunities = new();
        private readonly SentenceScanner _sentenceScanner = new();
        private readonly FieldConfig _fieldConfig;
        private readonly RewardWeights _rewardWeights;

        public IReadOnlyList<RewardOpportunity> Opportunities => _opportunities;

        public OpportunityScanner(FieldConfig fieldConfig, RewardWeights rewardWeights)
        {
            _fieldConfig = fieldConfig;
            _rewardWeights = rewardWeights;
        }

        public void Scan(
            WorldState state, RuleIndex rules, GOAPResult globalGoap,
            ConfigurationScanner scanner, IReadOnlyList<SymbolicAction> viableActions,
            RoundTracker roundTracker, SentenceOpportunityField oppField)
        {
            _opportunities.Clear();

            // Build set of critical-path action keys for fast lookup.
            var criticalKeys = new HashSet<string>();
            if (globalGoap.Success && globalGoap.Actions != null)
            {
                for (int i = 0; i < globalGoap.Actions.Count; i++)
                    criticalKeys.Add(ActionKey(globalGoap.Actions[i]));
            }

            // 1) TouchWin — one per WIN object on the board.
            bool hasYou = rules.YouTypes.Count > 0;
            if (hasYou)
            {
                foreach (var e in state.Entities)
                {
                    if (e.Kind != EntityKind.Object || e.ObjectType == null) continue;
                    if (!rules.HasProperty(e.ObjectType.Value, PropertyType.Win)) continue;
                    _opportunities.Add(new RewardOpportunity(
                        type: RewardType.TouchWin,
                        nounWord: default, propWord: WordType.Win,
                        targetCell: e.Pos,
                        reviveTarget: null,
                        dynamicReward: _rewardWeights.TouchWinBase,
                        completionProgress: 0f,
                        spatialCost: 0f,
                        configIndex: -1,
                        isOnCriticalPath: true,
                        isAvailable: true));
                }
            }

            // 2) FormSentence — one per viable GOAP action with best config.
            AddFormSentenceOpportunities(viableActions, scanner, globalGoap, criticalKeys);

            // 3) PreserveSentence — one per active sentence.
            AddPreserveOpportunities(state, rules);

            // 4) ReviveAgent — for each YOU type that lost its rule.
            AddReviveOpportunities(state, rules, viableActions);

            // 5) Interference — only when table reward is below target.
            if (roundTracker.IsTableBelowTarget(_rewardWeights.InterferenceThreshold))
            {
                AddInterferenceOpportunities(state, rules);
            }

            LogOpportunities();
        }

        private void AddFormSentenceOpportunities(
            IReadOnlyList<SymbolicAction> viableActions,
            ConfigurationScanner scanner,
            GOAPResult globalGoap,
            HashSet<string> criticalKeys)
        {
            var configs = scanner.Configs;
            // Track best config per sentence type (noun+prop) to avoid flooding.
            var bestPerType = new Dictionary<string, int>();

            for (int i = 0; i < configs.Count; i++)
            {
                string key = $"{configs[i].NounWord}_{configs[i].PropWord}";
                if (!bestPerType.ContainsKey(key))
                    bestPerType[key] = i;
            }

            for (int i = 0; i < viableActions.Count; i++)
            {
                var action = viableActions[i];
                if (action.GoalMapping != GoalMappingKey.FormSentence) continue;

                if (!action.Parameters.TryGetValue("noun", out var nounStr) ||
                    !action.Parameters.TryGetValue("property", out var propStr))
                    continue;

                if (!Enum.TryParse<WordType>(nounStr, out var nounWord) ||
                    !Enum.TryParse<WordType>(propStr, out var propWord))
                    continue;

                string actionKey = ActionKey(action);
                bool onCriticalPath = criticalKeys.Contains(actionKey);

                // Compute dynamic reward based on GOAP chain position.
                float reward;
                if (onCriticalPath && globalGoap.Success && globalGoap.Actions != null)
                {
                    int depth = GetChainDepth(globalGoap.Actions, actionKey);
                    reward = _fieldConfig.PlanStepBaseUrgency
                           * Mathf.Pow(_fieldConfig.PlanStepDecay, depth);
                }
                else
                {
                    reward = _fieldConfig.FallbackUrgency;
                }

                // Find best config for this sentence type.
                string configKey = $"{nounWord}_{propWord}";
                int configIdx = bestPerType.TryGetValue(configKey, out var idx) ? idx : -1;

                float completionProgress = 0f;
                float spatialCost = 0f;
                CellCoord targetCell = default;

                if (configIdx >= 0)
                {
                    var cfg = configs[configIdx];
                    completionProgress = cfg.CompletionStage;
                    spatialCost = cfg.SpatialCost;
                    // Target cell = the slot of the first unplaced tile.
                    targetCell = GetFirstUnplacedSlot(cfg);
                }

                _opportunities.Add(new RewardOpportunity(
                    type: RewardType.FormSentence,
                    nounWord: nounWord, propWord: propWord,
                    targetCell: targetCell,
                    reviveTarget: null,
                    dynamicReward: reward,
                    completionProgress: completionProgress,
                    spatialCost: spatialCost,
                    configIndex: configIdx,
                    isOnCriticalPath: onCriticalPath,
                    isAvailable: true));
            }
        }

        private void AddPreserveOpportunities(WorldState state, RuleIndex rules)
        {
            var sentences = _sentenceScanner.Scan(state);
            for (int i = 0; i < sentences.Count; i++)
            {
                var s = sentences[i];
                if (!WordMapping.TryMapProperty(s.Property, out var propType)) continue;

                // Reward based on property importance.
                float baseReward = propType switch
                {
                    PropertyType.You => _rewardWeights.PreservationBase,
                    PropertyType.Win => 60f,
                    PropertyType.Push => 20f,
                    _ => 10f
                };

                // Target cell = middle tile (IS) of the sentence.
                var isCell = s.Start.Offset(s.Dx, s.Dy);

                _opportunities.Add(new RewardOpportunity(
                    type: RewardType.PreserveSentence,
                    nounWord: s.Noun, propWord: s.Property,
                    targetCell: isCell,
                    reviveTarget: null,
                    dynamicReward: baseReward,
                    completionProgress: 1f,
                    spatialCost: 0f,
                    configIndex: -1,
                    isOnCriticalPath: false,
                    isAvailable: true));
            }
        }

        private void AddReviveOpportunities(
            WorldState state, RuleIndex rules,
            IReadOnlyList<SymbolicAction> viableActions)
        {
            // Find ObjectTypes with entities on the board but no identity (YOU or US).
            var deadTypes = new HashSet<ObjectType>();
            foreach (var e in state.Entities)
            {
                if (e.Kind != EntityKind.Object || e.ObjectType == null) continue;
                var ot = e.ObjectType.Value;
                if (!rules.HasProperty(ot, PropertyType.You)
                    && !rules.HasProperty(ot, PropertyType.Us))
                {
                    deadTypes.Add(ot);
                }
            }

            if (deadTypes.Count == 0) return;

            // For each dead type, check if a FormSentence action could restore it.
            for (int i = 0; i < viableActions.Count; i++)
            {
                var action = viableActions[i];
                if (action.GoalMapping != GoalMappingKey.FormSentence) continue;

                if (!action.Parameters.TryGetValue("noun", out var nounStr)) continue;
                if (!action.Parameters.TryGetValue("property", out var propStr)) continue;
                if (!Enum.TryParse<WordType>(nounStr, out var nounWord)) continue;
                if (!Enum.TryParse<WordType>(propStr, out var propWord)) continue;

                // Only identity properties (You, Us) count as revival.
                if (propWord != WordType.You && propWord != WordType.Us) continue;

                if (!WordMapping.TryMapNoun(nounWord, out var objType)) continue;
                if (!deadTypes.Contains(objType)) continue;

                // Count entities of that type on the board.
                int entityCount = 0;
                foreach (var e in state.Entities)
                {
                    if (e.Kind == EntityKind.Object && e.ObjectType == objType)
                        entityCount++;
                }

                float reward = _rewardWeights.AgentRevivedReward + entityCount * 10f;

                _opportunities.Add(new RewardOpportunity(
                    type: RewardType.ReviveAgent,
                    nounWord: nounWord, propWord: propWord,
                    targetCell: default,
                    reviveTarget: objType,
                    dynamicReward: reward,
                    completionProgress: 0f,
                    spatialCost: action.Cost,
                    configIndex: -1,
                    isOnCriticalPath: false,
                    isAvailable: true));

                // Avoid duplicate revive opportunities for the same type.
                deadTypes.Remove(objType);
            }
        }

        private void AddInterferenceOpportunities(WorldState state, RuleIndex rules)
        {
            // BlockWinApproach — only if WIN objects exist.
            if (rules.WinTypes.Count > 0)
            {
                // Find first WIN object position as target.
                CellCoord winCell = default;
                foreach (var e in state.Entities)
                {
                    if (e.Kind != EntityKind.Object || e.ObjectType == null) continue;
                    if (rules.HasProperty(e.ObjectType.Value, PropertyType.Win))
                    {
                        winCell = e.Pos;
                        break;
                    }
                }

                _opportunities.Add(new RewardOpportunity(
                    type: RewardType.BlockWinApproach,
                    nounWord: default, propWord: WordType.Win,
                    targetCell: winCell,
                    reviveTarget: null,
                    dynamicReward: 90f,
                    completionProgress: 0f,
                    spatialCost: 0f,
                    configIndex: -1,
                    isOnCriticalPath: false,
                    isAvailable: true));
            }

            // BreakWinSentence — target IS tile of any active WIN sentence.
            var sentences = _sentenceScanner.Scan(state);
            for (int i = 0; i < sentences.Count; i++)
            {
                var s = sentences[i];
                if (!WordMapping.TryMapProperty(s.Property, out var propType)) continue;
                if (propType != PropertyType.Win) continue;

                var isCell = s.Start.Offset(s.Dx, s.Dy);

                _opportunities.Add(new RewardOpportunity(
                    type: RewardType.BreakWinSentence,
                    nounWord: s.Noun, propWord: s.Property,
                    targetCell: isCell,
                    reviveTarget: null,
                    dynamicReward: 100f,
                    completionProgress: 1f,
                    spatialCost: 0f,
                    configIndex: -1,
                    isOnCriticalPath: false,
                    isAvailable: true,
                    sentenceDx: s.Dx,
                    sentenceDy: s.Dy));
            }
        }

        private static string ActionKey(SymbolicAction action)
        {
            return $"{action.GoalMapping}_{action.Parameters?.GetValueOrDefault("noun", "")}_{action.Parameters?.GetValueOrDefault("property", "")}";
        }

        private static int GetChainDepth(IReadOnlyList<SymbolicAction> chain, string actionKey)
        {
            for (int i = 0; i < chain.Count; i++)
            {
                if (ActionKey(chain[i]) == actionKey) return i;
            }
            return chain.Count; // Not found = max depth.
        }

        private static CellCoord GetFirstUnplacedSlot(SentenceConfig cfg)
        {
            if (!cfg.NounSlot.AlreadyPlaced) return cfg.NounSlot.Cell;
            if (!cfg.VerbSlot.AlreadyPlaced) return cfg.VerbSlot.Cell;
            if (!cfg.PropSlot.AlreadyPlaced) return cfg.PropSlot.Cell;
            return cfg.NounSlot.Cell; // All placed — return anchor.
        }

        private void LogOpportunities()
        {
            if (_opportunities.Count == 0)
            {
                Debug.Log("[OpportunityScanner] No opportunities this tick");
                return;
            }

            var sb = new System.Text.StringBuilder();
            sb.Append("[OpportunityScanner] ").Append(_opportunities.Count).Append(" opportunities:");
            for (int i = 0; i < _opportunities.Count; i++)
            {
                sb.Append("\n  ").Append(_opportunities[i]);
            }
            Debug.Log(sb.ToString());
        }
    }
}
