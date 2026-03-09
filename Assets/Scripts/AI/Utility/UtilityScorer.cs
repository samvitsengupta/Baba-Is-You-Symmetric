// UtilityScorer.cs
// Scores advertisements using reward-shaped utility:
//   Base:    Priority × WeightExplore − Distance × WeightStepCost
//   Shaping: + CompletionStage × WeightCompletionBonus
//            − BestTileDistance × WeightTileProximity

using System;
using BabaRGS.AI.Ads;
using BabaRGS.Core.State;

namespace BabaRGS.AI.Utility
{
    public sealed class UtilityScorer
    {
        private readonly NeedModel _needs;
        private readonly RewardConfig _rewards;

        public UtilityScorer(NeedModel needs, RewardConfig rewards)
        {
            _needs = needs;
            _rewards = rewards;
        }

        public float ScoreAd(Advertisement ad, CellCoord agentPos, AgentProfile profile)
        {
            int distance = Math.Abs(agentPos.X - ad.Location.X) + Math.Abs(agentPos.Y - ad.Location.Y);

            float score = ad.Priority * profile.WeightExplore
                        - distance * profile.WeightStepCost
                        + ad.CompletionStage * _rewards.WeightCompletionBonus;

            if (ad.BestTileDistance >= 0f)
                score -= ad.BestTileDistance * _rewards.WeightTileProximity;

            return score;
        }
    }
}
