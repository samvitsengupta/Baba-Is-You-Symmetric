// RewardOpportunity.cs
// A single scored opportunity offered to all agents.
// Generated once per tick by OpportunityScanner.

using BabaRGS.Core.State;

namespace BabaRGS.AI.Rewards
{
    public readonly struct RewardOpportunity
    {
        public readonly RewardType Type;
        public readonly WordType NounWord;
        public readonly WordType PropWord;
        public readonly CellCoord TargetCell;
        public readonly ObjectType? ReviveTarget;
        public readonly float DynamicReward;
        public readonly float CompletionProgress;   // 0..1, from ConfigurationScanner
        public readonly float SpatialCost;           // from ConfigurationScanner
        public readonly int ConfigIndex;             // index into scanner.Configs, -1 if N/A
        public readonly bool IsOnCriticalPath;
        public readonly bool IsAvailable;
        public readonly int SentenceDx;            // sentence axis (used by BreakWinSentence)
        public readonly int SentenceDy;

        public RewardOpportunity(
            RewardType type, WordType nounWord, WordType propWord,
            CellCoord targetCell, ObjectType? reviveTarget,
            float dynamicReward, float completionProgress, float spatialCost,
            int configIndex, bool isOnCriticalPath, bool isAvailable,
            int sentenceDx = 0, int sentenceDy = 0)
        {
            Type = type;
            NounWord = nounWord;
            PropWord = propWord;
            TargetCell = targetCell;
            ReviveTarget = reviveTarget;
            DynamicReward = dynamicReward;
            CompletionProgress = completionProgress;
            SpatialCost = spatialCost;
            ConfigIndex = configIndex;
            IsOnCriticalPath = isOnCriticalPath;
            IsAvailable = isAvailable;
            SentenceDx = sentenceDx;
            SentenceDy = sentenceDy;
        }

        public override string ToString()
        {
            string label = Type switch
            {
                RewardType.FormSentence => $"Form({NounWord} IS {PropWord})",
                RewardType.TouchWin => "TouchWin",
                RewardType.PreserveSentence => $"Preserve({NounWord} IS {PropWord})",
                RewardType.ReviveAgent => $"Revive({ReviveTarget})",
                RewardType.BlockWinApproach => "BlockWin",
                RewardType.BreakWinSentence => "BreakWin",
                _ => Type.ToString()
            };
            string path = IsOnCriticalPath ? " [CRIT]" : "";
            return $"{label} r={DynamicReward:F0} prog={CompletionProgress:P0} cost={SpatialCost:F1}{path}";
        }
    }
}
