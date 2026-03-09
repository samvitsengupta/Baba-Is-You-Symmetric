// RewardConfig.cs
// All tunable reward/priority values for the advertisement and utility systems.
// Exposed as [Serializable] so GameBootstrap can show it in the Unity Inspector.

using System;
using UnityEngine;

namespace BabaRGS.AI.Ads
{
    [Serializable]
    public struct RewardConfig
    {
        [Header("GOAP Plan Urgency")]
        [Tooltip("Base urgency for the most immediate plan step (step 0)")]
        public float PlanStepBaseUrgency;

        [Tooltip("Decay factor per plan step (0.3 means step 1 = 30% of step 0)")]
        public float PlanStepDecay;

        [Tooltip("Urgency for actions not in the GOAP plan (exploration/opportunism)")]
        public float FallbackUrgency;

        [Header("Agent Weights")]
        [Tooltip("Desire to win (used in goal scoring)")]
        public float WeightWin;

        [Tooltip("Desire to restore agency when lost")]
        public float WeightRestoreYou;

        [Tooltip("Penalty per step of travel distance")]
        public float WeightStepCost;

        [Tooltip("Multiplier on ad priority when scoring")]
        public float WeightExplore;

        [Header("Target Persistence")]
        [Tooltip("Ticks to commit to a target before re-evaluating")]
        public int TargetMaxAge;

        [Tooltip("New ad must score this many times better to override current target")]
        public float SwitchThreshold;

        [Header("Scoring Noise")]
        [Tooltip("Random noise added to ad scores to break ties (0 = fully deterministic)")]
        public float ScoringNoise;

        [Header("Reward Shaping")]
        [Tooltip("Bonus per unit of completion stage (0.67 for NeedProperty = 2/3 done)")]
        public float WeightCompletionBonus;

        [Tooltip("Penalty per Manhattan distance from nearest matching tile to ad target (jigsaw ads only)")]
        public float WeightTileProximity;

        [Header("Complete Sentence Discount")]
        [Tooltip("Urgency multiplier for ads emitted by tiles already in complete sentences (0.05 = 5% of normal)")]
        public float CompleteSentenceDiscount;

        [Header("Disruption Costs (soft sentence protection)")]
        [Tooltip("Penalty for using a tile from a YOU sentence (near-infinite = effectively blocked)")]
        public float DisruptionYou;

        [Tooltip("Penalty for using a tile from a WIN sentence")]
        public float DisruptionWin;

        [Tooltip("Penalty for using a tile from any other active sentence")]
        public float DisruptionOther;

        public static RewardConfig Default() => new()
        {
            PlanStepBaseUrgency = 100f,
            PlanStepDecay = 0.3f,
            FallbackUrgency = 5f,

            WeightWin = 100f,
            WeightRestoreYou = 90f,
            WeightStepCost = 1f,
            WeightExplore = 1f,

            TargetMaxAge = 10,
            SwitchThreshold = 2f,
            ScoringNoise = 0.5f,

            WeightCompletionBonus = 15f,
            WeightTileProximity = 0.5f,

            CompleteSentenceDiscount = 0.05f,

            DisruptionYou = 10000f,
            DisruptionWin = 500f,
            DisruptionOther = 50f,
        };
    }
}
