// SentenceConfig.cs
// Data structures for a scored sentence formation plan.
// Produced by ConfigurationScanner, consumed by AgentController.

using BabaRGS.Core.State;

namespace BabaRGS.AI.Fields
{
    /// <summary>One slot in a formation line: where a specific tile needs to go.</summary>
    public readonly struct FormationSlot
    {
        /// <summary>Target cell this tile should occupy.</summary>
        public readonly CellCoord Cell;

        /// <summary>The specific tile assigned to this slot.</summary>
        public readonly EntityId TileId;

        /// <summary>Current position of the assigned tile.</summary>
        public readonly CellCoord TilePos;

        /// <summary>Obstacle-aware BFS distance from tile to slot.</summary>
        public readonly int BfsDistance;

        /// <summary>True if tile is already at its slot (distance = 0).</summary>
        public bool AlreadyPlaced => BfsDistance == 0;

        public FormationSlot(CellCoord cell, EntityId tileId, CellCoord tilePos, int bfsDistance)
        {
            Cell = cell;
            TileId = tileId;
            TilePos = tilePos;
            BfsDistance = bfsDistance;
        }
    }

    /// <summary>A complete scored plan for forming one sentence from three specific tiles.</summary>
    public readonly struct SentenceConfig
    {
        public readonly FormationSlot NounSlot;
        public readonly FormationSlot VerbSlot;
        public readonly FormationSlot PropSlot;

        /// <summary>Which tile is the anchor (0=noun, 1=verb, 2=prop).</summary>
        public readonly int AnchorIndex;

        // --- Scoring (shared, agent-independent) ---

        /// <summary>Sum of BFS distances for all three tiles to their slots.</summary>
        public readonly float SpatialCost;

        /// <summary>0.0 (scattered), 0.33 (1 placed), 0.67 (2 placed), 1.0 (complete).</summary>
        public readonly float CompletionStage;

        /// <summary>Disruption penalty for tiles currently in active sentences.</summary>
        public readonly float AvailabilityCost;

        /// <summary>Formation line quality (0 = invalid/too short, 1 = viable).</summary>
        public readonly float LaneBonus;

        /// <summary>How close formation slots are to matching word tile types (high = good).</summary>
        public readonly float FormationOpportunity;

        // --- Sentence identity (for GOAP matching) ---

        public readonly WordType NounWord;
        public readonly WordType PropWord;

        /// <summary>True = horizontal formation (left to right), false = vertical.</summary>
        public readonly bool IsHorizontal;

        public SentenceConfig(
            FormationSlot nounSlot, FormationSlot verbSlot, FormationSlot propSlot,
            int anchorIndex,
            float spatialCost, float completionStage, float availabilityCost, float laneBonus,
            float formationOpportunity,
            WordType nounWord, WordType propWord, bool isHorizontal)
        {
            NounSlot = nounSlot;
            VerbSlot = verbSlot;
            PropSlot = propSlot;
            AnchorIndex = anchorIndex;
            SpatialCost = spatialCost;
            CompletionStage = completionStage;
            AvailabilityCost = availabilityCost;
            LaneBonus = laneBonus;
            FormationOpportunity = formationOpportunity;
            NounWord = nounWord;
            PropWord = propWord;
            IsHorizontal = isHorizontal;
        }

        /// <summary>Base score (agent-independent). Higher = better.</summary>
        public float BaseScore => -SpatialCost - AvailabilityCost + LaneBonus;

        /// <summary>Get the slot at index (0=noun, 1=verb, 2=prop).</summary>
        public FormationSlot GetSlot(int index) => index switch
        {
            0 => NounSlot,
            1 => VerbSlot,
            2 => PropSlot,
            _ => NounSlot
        };

        public override string ToString()
            => $"{NounWord} IS {PropWord} ({(IsHorizontal ? "H" : "V")}) spatial={SpatialCost:F1} complete={CompletionStage:F2} avail={AvailabilityCost:F0} lane={LaneBonus:F1}";
    }
}
