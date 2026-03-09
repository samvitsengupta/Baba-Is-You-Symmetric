// PlanningBudget.cs
// Hard limits so planning can't explode.

namespace BabaRGS.AI.Planning
{
    public readonly struct PlanningBudget
    {
        public readonly int MaxExpansions;
        public readonly int MaxDepth;
        public readonly int MaxTimeMs;

        public PlanningBudget(int maxExpansions, int maxDepth, int maxTimeMs = 200)
        {
            MaxExpansions = maxExpansions;
            MaxDepth = maxDepth;
            MaxTimeMs = maxTimeMs;
        }

        // Local-only budget for short push sequences.
        public static PlanningBudget LocalDefault()
            => new PlanningBudget(maxExpansions: 500, maxDepth: 8, maxTimeMs: 200);
    }
}
