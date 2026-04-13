// OpportunityScorer.cs
// Scores reward opportunities from an agent's perspective.
// Each agent scores the same global opportunity list differently based on
// role (YOU vs US), position, bound type, and nearby rival agents.

using System;
using System.Collections.Generic;
using BabaRGS.Core.State;
using BabaRGS.Core.Rules;
using BabaRGS.AI.Fields;

namespace BabaRGS.AI.Rewards
{
    public sealed class OpportunityScorer
    {
        private readonly List<(RewardOpportunity opp, float score)> _scored = new();

        /// <summary>
        /// Score all opportunities for this agent. Returns sorted list (best first).
        /// </summary>
        public IReadOnlyList<(RewardOpportunity opp, float score)> ScoreAll(
            IReadOnlyList<RewardOpportunity> opportunities,
            AgentRole role, CellCoord agentPos, ObjectType agentType,
            RewardWeights weights, float boardDiagonal,
            RoundTracker roundTracker,
            IReadOnlyList<CellCoord> otherAgentPositions = null)
        {
            _scored.Clear();
            float diag = Math.Max(boardDiagonal, 1f);

            for (int i = 0; i < opportunities.Count; i++)
            {
                var opp = opportunities[i];
                if (!opp.IsAvailable) continue;

                float score = ScoreOne(opp, role, agentPos, agentType, weights, diag,
                    roundTracker, otherAgentPositions);
                if (score > float.NegativeInfinity)
                    _scored.Add((opp, score));
            }

            _scored.Sort((a, b) => b.score.CompareTo(a.score));
            return _scored;
        }

        private static float ScoreOne(
            RewardOpportunity opp, AgentRole role,
            CellCoord agentPos, ObjectType agentType,
            RewardWeights weights, float diag,
            RoundTracker roundTracker,
            IReadOnlyList<CellCoord> otherAgentPositions)
        {
            // Hard filters.
            if (role == AgentRole.You &&
                (opp.Type == RewardType.BlockWinApproach || opp.Type == RewardType.BreakWinSentence))
                return float.NegativeInfinity;

            if (role == AgentRole.Us && opp.Type == RewardType.TouchWin)
                return float.NegativeInfinity;

            if (opp.Type == RewardType.ReviveAgent && opp.ReviveTarget == agentType)
                return float.NegativeInfinity;

            // Self-only preservation: agents only preserve their OWN identity sentence.
            if (opp.Type == RewardType.PreserveSentence
                && WordMapping.TryMapNoun(opp.NounWord, out var preserveObjType)
                && preserveObjType != agentType)
                return float.NegativeInfinity;

            // Role bias on the dynamic reward.
            float roleBias = role == AgentRole.You
                ? weights.IndividualBias
                : weights.UsTableBias;

            float rewardComponent = opp.DynamicReward * roleBias;

            // Agent distance to opportunity target.
            float agentDist = 0f;
            if (opp.TargetCell.X != 0 || opp.TargetCell.Y != 0)
            {
                agentDist = Math.Abs(agentPos.X - opp.TargetCell.X)
                          + Math.Abs(agentPos.Y - opp.TargetCell.Y);
            }
            float normalizedDist = agentDist / diag;

            float score = rewardComponent
                        + opp.CompletionProgress * weights.W_Completion
                        - opp.SpatialCost * weights.W_SpatialCost
                        - normalizedDist * weights.W_AgentDistance;

            // Sprint bonus: YOU close to WIN object.
            if (role == AgentRole.You && opp.Type == RewardType.TouchWin
                && agentDist <= weights.SprintBonusDist)
            {
                score += weights.SprintBonusValue;
            }

            // US agents heavily prioritize reviving broken identity sentences.
            if (role == AgentRole.Us && opp.Type == RewardType.ReviveAgent)
                score += weights.TouchWinBase * 1.5f;

            // Congestion penalty: penalize if other agents are closer to this target.
            if (otherAgentPositions != null && (opp.TargetCell.X != 0 || opp.TargetCell.Y != 0))
            {
                for (int j = 0; j < otherAgentPositions.Count; j++)
                {
                    var otherPos = otherAgentPositions[j];
                    float otherDist = Math.Abs(otherPos.X - opp.TargetCell.X)
                                    + Math.Abs(otherPos.Y - opp.TargetCell.Y);
                    if (otherDist < agentDist)
                        score -= weights.W_Congestion;
                }
            }

            return score;
        }
    }
}
