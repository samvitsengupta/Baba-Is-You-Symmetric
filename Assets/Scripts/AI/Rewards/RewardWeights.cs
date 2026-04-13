using System;
using UnityEngine;

namespace BabaRGS.AI.Rewards
{
    [Serializable]
    public struct RewardWeights
    {
        [Header("Role Biases")]
        [Tooltip("YOU agent multiplier on individual reward")]
        public float IndividualBias;

        [Tooltip("YOU agent multiplier on table reward consideration")]
        public float TableBias;

        [Tooltip("US agent multiplier on individual reward")]
        public float UsIndividualBias;

        [Tooltip("US agent multiplier on table reward")]
        public float UsTableBias;

        [Header("Scoring Weights")]
        [Tooltip("Penalty on normalized spatial cost")]
        public float W_SpatialCost;

        [Tooltip("Bonus on completion progress (0..1)")]
        public float W_Completion;

        [Tooltip("Penalty on normalized agent distance to opportunity")]
        public float W_AgentDistance;

        [Tooltip("Penalty per rival agent closer to the same target")]
        public float W_Congestion;

        [Header("TouchWin")]
        [Tooltip("Base reward for touching a WIN object")]
        public float TouchWinBase;

        [Tooltip("Distance threshold for sprint bonus")]
        public float SprintBonusDist;

        [Tooltip("Bonus added when agent is within sprint distance of WIN")]
        public float SprintBonusValue;

        [Header("Interference")]
        [Tooltip("Table reward ratio below which US agents interfere (0..1)")]
        public float InterferenceThreshold;

        [Header("Reward Values")]
        [Tooltip("Per-tick reward for preserving an active sentence")]
        public float PreservationBase;

        [Tooltip("Reward credited when a tile is placed into a sentence slot")]
        public float TilePlacedReward;

        [Tooltip("Reward credited when a full sentence is formed")]
        public float SentenceFormedReward;

        [Tooltip("Reward credited when an agent type is revived (X IS YOU)")]
        public float AgentRevivedReward;

        public static RewardWeights Default() => new()
        {
            IndividualBias = 1f,
            TableBias = 0.2f,
            UsIndividualBias = 0.2f,
            UsTableBias = 1f,

            W_SpatialCost = 30f,
            W_Completion = 15f,
            W_AgentDistance = 20f,
            W_Congestion = 15f,

            TouchWinBase = 100f,
            SprintBonusDist = 3f,
            SprintBonusValue = 500f,

            InterferenceThreshold = 0.8f,

            PreservationBase = 5f,
            TilePlacedReward = 10f,
            SentenceFormedReward = 50f,
            AgentRevivedReward = 30f,
        };
    }
}
