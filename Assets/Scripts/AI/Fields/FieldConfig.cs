// FieldConfig.cs
// Tunable weights for the field-based AI system.
// Exposed as [Serializable] so GameBootstrap can show it in the Unity Inspector.

using System;
using UnityEngine;

namespace BabaRGS.AI.Fields
{
    [Serializable]
    public struct FieldConfig
    {
        [Header("Scanner Weights (agent scoring)")]
        [Tooltip("Weight on normalized spatial cost (BFS distance sum)")]
        public float W_SpatialCost;

        [Tooltip("Weight on completion stage bonus")]
        public float W_Completion;

        [Tooltip("Weight on tile-in-active-sentence penalty")]
        public float W_Availability;

        [Tooltip("Weight on formation line quality")]
        public float W_LaneBonus;

        [Tooltip("Weight on agent distance to nearest non-placed tile")]
        public float W_AgentDistance;

        [Header("Normalization")]
        [Tooltip("Board diagonal for normalizing distances (set at runtime)")]
        public float BoardDiagonal;

        [Header("Disruption Costs")]
        [Tooltip("Cost for reusing a tile from a YOU sentence")]
        public float DisruptionYou;

        [Tooltip("Cost for reusing a tile from a WIN sentence")]
        public float DisruptionWin;

        [Tooltip("Cost for reusing a tile from any other sentence")]
        public float DisruptionOther;

        [Header("Scanner Limits")]
        [Tooltip("Max configurations evaluated per GOAP action")]
        public int MaxConfigsPerSentence;

        [Tooltip("Max total configurations in ranked output")]
        public int MaxTotalConfigs;

        [Header("GOAP Integration")]
        [Tooltip("Base urgency for GOAP step 0")]
        public float PlanStepBaseUrgency;

        [Tooltip("Decay factor per GOAP plan step")]
        public float PlanStepDecay;

        [Tooltip("Urgency for actions not in the GOAP plan")]
        public float FallbackUrgency;

        [Header("Target Persistence")]
        [Tooltip("Ticks to commit to a config before re-evaluating")]
        public int TargetMaxAge;

        [Tooltip("New config must score this many times better to override current")]
        public float SwitchThreshold;

        [Tooltip("Random noise for tiebreaking config scores")]
        public float ScoringNoise;

        [Header("Navigation Costs (Dijkstra weighted pathfinding)")]
        [Tooltip("Cost to traverse a cell with a pushable tile not in any sentence")]
        public int NavCostPushable;

        [Tooltip("Cost to traverse a cell with a tile in a non-critical active sentence")]
        public int NavCostSentenceOther;

        [Tooltip("Cost to traverse a cell with a tile in a WIN sentence")]
        public int NavCostSentenceWin;

        [Tooltip("Cost to traverse a cell with a tile in a YOU sentence")]
        public int NavCostSentenceYou;

        [Tooltip("Cost to traverse a cell occupied by another agent")]
        public int NavCostAgent;

        [Tooltip("Cost to traverse a cell on the grid boundary")]
        public int NavCostEdge;

        [Header("Opportunity Field")]
        [Tooltip("Weight on formation opportunity score (slots near matching tile types)")]
        public float W_Opportunity;

        public static FieldConfig Default() => new()
        {
            W_SpatialCost = 30f,
            W_Completion = 15f,
            W_Availability = 1f,
            W_LaneBonus = 10f,
            W_AgentDistance = 20f,
            BoardDiagonal = 1f,

            DisruptionYou = 10000f,
            DisruptionWin = 500f,
            DisruptionOther = 50f,

            MaxConfigsPerSentence = 20,
            MaxTotalConfigs = 50,

            PlanStepBaseUrgency = 100f,
            PlanStepDecay = 0.3f,
            FallbackUrgency = 5f,

            TargetMaxAge = 10,
            SwitchThreshold = 2f,
            ScoringNoise = 0.5f,

            NavCostPushable = 5,
            NavCostAgent = 8,
            NavCostSentenceOther = 20,
            NavCostSentenceWin = 100,
            NavCostSentenceYou = 500,
            NavCostEdge = 10,

            W_Opportunity = 5f,
        };
    }
}
