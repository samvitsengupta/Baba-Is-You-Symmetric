// JigsawAdvertiser.cs
// Bottom-up ad system: every word tile broadcasts what it needs in adjacent cells.
//
// Sentence structure: NOUN → VERB → PROPERTY
// Reading directions: horizontal (dx=+1), vertical (dy=-1)
//
// NOUN scans forward:  needs VERB, then PROPERTY
// VERB scans both:     needs NOUN backward, PROPERTY forward
// PROPERTY scans back: needs VERB, then NOUN
//
// Complete sentences emit nothing (already active).
// GOAP provides a priority overlay: sentences GOAP wants get high urgency.
//
// Also posts ReachTarget and BreakSentence ads using the same GOAP overlay.

using System;
using System.Collections.Generic;
using BabaRGS.Core.State;
using BabaRGS.Core.Rules;
using BabaRGS.AI.GOAP;

namespace BabaRGS.AI.Ads
{
    public sealed class JigsawAdvertiser
    {
        // Desire map: "FormSentence_{noun}_{prop}" → urgency from GOAP plan.
        // Also tracks per-noun and per-property max urgency.
        private readonly Dictionary<string, float> _desireMap = new();
        private readonly Dictionary<string, float> _nounMaxUrgency = new();
        private readonly Dictionary<string, float> _propMaxUrgency = new();

        /// <summary>Exposed so AgentController can score tile candidates by GOAP desire.</summary>
        public IReadOnlyDictionary<string, float> DesireMap => _desireMap;

        private readonly SentenceScanner _scanner = new();

        public void PostAds(
            AdvertisementBoard board,
            WorldState state,
            RuleIndex rules,
            RewardConfig rewards,
            GOAPResult goapResult,
            IReadOnlyList<SymbolicAction> viableActions)
        {
            board.Clear();
            BuildDesireMap(goapResult, rewards);

            // 1. Jigsaw ads: scan ALL word tiles for incomplete fragments.
            PostJigsawAds(board, state, rewards);

            // 2. ReachTarget ads: find WIN objects.
            PostReachTargetAds(board, state, rules, goapResult, rewards);

            // 3. BreakSentence ads: from GOAP plan.
            PostBreakSentenceAds(board, state, goapResult, viableActions, rewards);
        }

        private void BuildDesireMap(GOAPResult goapResult, RewardConfig rewards)
        {
            _desireMap.Clear();
            _nounMaxUrgency.Clear();
            _propMaxUrgency.Clear();

            if (!goapResult.Success || goapResult.Actions.Count == 0) return;

            for (int stepIdx = 0; stepIdx < goapResult.Actions.Count; stepIdx++)
            {
                var action = goapResult.Actions[stepIdx];
                if (action.GoalMapping != GoalMappingKey.FormSentence) continue;

                float urgency = rewards.PlanStepBaseUrgency
                    * MathF.Pow(rewards.PlanStepDecay, stepIdx);

                _desireMap[action.Name] = urgency;

                if (action.Parameters.TryGetValue("noun", out var nounStr))
                {
                    if (!_nounMaxUrgency.TryGetValue(nounStr, out var existing) || urgency > existing)
                        _nounMaxUrgency[nounStr] = urgency;
                }

                if (action.Parameters.TryGetValue("property", out var propStr))
                {
                    if (!_propMaxUrgency.TryGetValue(propStr, out var existing) || urgency > existing)
                        _propMaxUrgency[propStr] = urgency;
                }
            }
        }

        private void PostJigsawAds(AdvertisementBoard board, WorldState state, RewardConfig rewards)
        {
            // Pre-scan: tiles in complete sentences get discounted urgency.
            var completeCells = new HashSet<CellCoord>();
            MarkCompleteSentenceCells(state, completeCells);

            foreach (var e in state.Entities)
            {
                if (e.Kind != EntityKind.WordTile || e.WordType == null) continue;

                float urgencyMult = completeCells.Contains(e.Pos) ? rewards.CompleteSentenceDiscount : 1f;
                var wt = e.WordType.Value;

                if (WordCategoryTable.IsNoun(wt))
                {
                    ScanFromNoun(board, state, e.Pos, dx: 1, dy: 0, wt, rewards, urgencyMult);
                    ScanFromNoun(board, state, e.Pos, dx: 0, dy: -1, wt, rewards, urgencyMult);
                }
                else if (WordCategoryTable.IsVerb(wt))
                {
                    ScanFromVerb(board, state, e.Pos, dx: 1, dy: 0, rewards, urgencyMult);
                    ScanFromVerb(board, state, e.Pos, dx: 0, dy: -1, rewards, urgencyMult);
                }
                else if (WordCategoryTable.IsProperty(wt))
                {
                    ScanFromProperty(board, state, e.Pos, dx: 1, dy: 0, wt, rewards, urgencyMult);
                    ScanFromProperty(board, state, e.Pos, dx: 0, dy: -1, wt, rewards, urgencyMult);
                }
            }
        }

        private void MarkCompleteSentenceCells(WorldState state, HashSet<CellCoord> cells)
        {
            var sentences = _scanner.Scan(state);
            for (int i = 0; i < sentences.Count; i++)
            {
                var s = sentences[i];
                cells.Add(s.Start);
                cells.Add(s.Start.Offset(s.Dx, s.Dy));
                cells.Add(s.Start.Offset(2 * s.Dx, 2 * s.Dy));
            }
        }

        // ---- NOUN: scan forward for VERB then PROPERTY ----

        private void ScanFromNoun(
            AdvertisementBoard board, WorldState state,
            CellCoord nounPos, int dx, int dy, WordType noun, RewardConfig rewards, float urgencyMult)
        {
            var verbCell = nounPos.Offset(dx, dy);
            if (!state.Grid.InBounds(verbCell)) return;

            if (TryGetWordOfCategory(state, verbCell, WordCategoryTable.IsVerb))
            {
                var propCell = nounPos.Offset(2 * dx, 2 * dy);
                if (!state.Grid.InBounds(propCell)) return;

                if (TryGetWordOfCategory(state, propCell, WordCategoryTable.IsProperty))
                    return; // Complete sentence.

                float priority = GetNounUrgency(noun.ToString(), rewards) * urgencyMult;
                board.Post(new Advertisement("NeedProperty", propCell, priority, noun, 0.67f));
            }
            else
            {
                float priority = GetNounUrgency(noun.ToString(), rewards) * rewards.PlanStepDecay * urgencyMult;
                board.Post(new Advertisement("NeedVerb", verbCell, priority, noun, 0.33f));
            }
        }

        // ---- VERB: scan backward for NOUN, forward for PROPERTY ----

        private void ScanFromVerb(
            AdvertisementBoard board, WorldState state,
            CellCoord verbPos, int dx, int dy, RewardConfig rewards, float urgencyMult)
        {
            var nounCell = verbPos.Offset(-dx, -dy);
            bool hasNoun = state.Grid.InBounds(nounCell)
                && TryGetWordOfCategory(state, nounCell, WordCategoryTable.IsNoun);

            var propCell = verbPos.Offset(dx, dy);
            bool hasProp = state.Grid.InBounds(propCell)
                && TryGetWordOfCategory(state, propCell, WordCategoryTable.IsProperty);

            if (hasNoun && hasProp) return; // Complete sentence.

            float baseUrgency = GetMaxGoapUrgency(rewards) * urgencyMult;

            if (!hasNoun && state.Grid.InBounds(nounCell))
            {
                float priority = baseUrgency * rewards.PlanStepDecay;
                board.Post(new Advertisement("NeedNoun", nounCell, priority, (WordType?)null,
                    hasProp ? 0.67f : 0.33f));
            }

            if (!hasProp && state.Grid.InBounds(propCell))
            {
                board.Post(new Advertisement("NeedProperty", propCell, baseUrgency, (WordType?)null,
                    hasNoun ? 0.67f : 0.33f));
            }
        }

        // ---- PROPERTY: scan backward for VERB then NOUN ----

        private void ScanFromProperty(
            AdvertisementBoard board, WorldState state,
            CellCoord propPos, int dx, int dy, WordType prop, RewardConfig rewards, float urgencyMult)
        {
            var verbCell = propPos.Offset(-dx, -dy);
            if (!state.Grid.InBounds(verbCell)) return;

            if (TryGetWordOfCategory(state, verbCell, WordCategoryTable.IsVerb))
            {
                var nounCell = propPos.Offset(-2 * dx, -2 * dy);
                if (!state.Grid.InBounds(nounCell)) return;

                if (TryGetWordOfCategory(state, nounCell, WordCategoryTable.IsNoun))
                    return; // Complete sentence.

                float priority = GetPropUrgency(prop.ToString(), rewards) * urgencyMult;
                board.Post(new Advertisement("NeedNoun", nounCell, priority, (WordType?)null, 0.67f));
            }
            else
            {
                float priority = GetPropUrgency(prop.ToString(), rewards) * rewards.PlanStepDecay * urgencyMult;
                board.Post(new Advertisement("NeedVerb", verbCell, priority, (WordType?)null, 0.33f));
            }
        }

        // ---- Urgency helpers ----

        private float GetNounUrgency(string nounStr, RewardConfig rewards)
        {
            if (_nounMaxUrgency.TryGetValue(nounStr, out var urgency))
                return urgency;
            return rewards.FallbackUrgency;
        }

        private float GetPropUrgency(string propStr, RewardConfig rewards)
        {
            if (_propMaxUrgency.TryGetValue(propStr, out var urgency))
                return urgency;
            return rewards.FallbackUrgency;
        }

        private float GetMaxGoapUrgency(RewardConfig rewards)
        {
            float max = rewards.FallbackUrgency;
            foreach (var kv in _nounMaxUrgency)
            {
                if (kv.Value > max) max = kv.Value;
            }
            return max;
        }

        // ---- ReachTarget / BreakSentence (unchanged) ----

        private static void PostReachTargetAds(
            AdvertisementBoard board, WorldState state, RuleIndex rules,
            GOAPResult goapResult, RewardConfig rewards)
        {
            float urgency = rewards.FallbackUrgency;
            if (goapResult.Success)
            {
                for (int i = 0; i < goapResult.Actions.Count; i++)
                {
                    if (goapResult.Actions[i].GoalMapping == GoalMappingKey.ReachWin)
                    {
                        urgency = rewards.PlanStepBaseUrgency
                            * MathF.Pow(rewards.PlanStepDecay, i);
                        break;
                    }
                }
            }

            foreach (var e in state.Entities)
            {
                if (e.Kind != EntityKind.Object || e.ObjectType == null) continue;
                if (rules.HasProperty(e.ObjectType.Value, PropertyType.Win))
                    board.Post(new Advertisement("ReachTarget", e.Pos, urgency, FindReachWinAction(goapResult)));
            }
        }

        private static SymbolicAction FindReachWinAction(GOAPResult goapResult)
        {
            if (!goapResult.Success) return null;
            for (int i = 0; i < goapResult.Actions.Count; i++)
            {
                if (goapResult.Actions[i].GoalMapping == GoalMappingKey.ReachWin)
                    return goapResult.Actions[i];
            }
            return null;
        }

        private void PostBreakSentenceAds(
            AdvertisementBoard board, WorldState state,
            GOAPResult goapResult, IReadOnlyList<SymbolicAction> viableActions,
            RewardConfig rewards)
        {
            for (int i = 0; i < viableActions.Count; i++)
            {
                var action = viableActions[i];
                if (action.GoalMapping != GoalMappingKey.BreakSentence) continue;

                if (!action.Parameters.TryGetValue("noun", out var bNounStr) ||
                    !action.Parameters.TryGetValue("property", out var bPropStr))
                    continue;

                if (bPropStr == "You") continue;

                float urgency = rewards.FallbackUrgency;
                if (goapResult.Success)
                {
                    for (int j = 0; j < goapResult.Actions.Count; j++)
                    {
                        if (goapResult.Actions[j].Name == action.Name)
                        {
                            urgency = rewards.PlanStepBaseUrgency
                                * MathF.Pow(rewards.PlanStepDecay, j);
                            break;
                        }
                    }
                }

                var sentences = _scanner.Scan(state);
                for (int s = 0; s < sentences.Count; s++)
                {
                    var sent = sentences[s];
                    if (sent.Noun.ToString() == bNounStr && sent.Property.ToString() == bPropStr)
                        board.Post(new Advertisement("BreakSentence", sent.Start, urgency, action));
                }
            }
        }

        private static bool TryGetWordOfCategory(WorldState state, CellCoord c, Func<WordType, bool> categoryCheck)
        {
            var occ = state.GetOccupants(c);
            for (int i = 0; i < occ.Count; i++)
            {
                if (!state.TryGetEntity(occ[i], out var e)) continue;
                if (e.Kind != EntityKind.WordTile || e.WordType == null) continue;
                if (categoryCheck(e.WordType.Value)) return true;
            }
            return false;
        }
    }
}
