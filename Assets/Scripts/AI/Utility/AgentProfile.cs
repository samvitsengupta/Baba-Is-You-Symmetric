// AgentProfile.cs
// Describes "who this agent is" in terms of preferences.
//
// In RGS, multiple agents can share the same world but have different priorities.
// We keep this as pure data so you can tweak behavior without touching planner/simulator.

namespace BabaRGS.AI.Utility
{
    public enum AgentRole
    {
        Solver,      // tries to win quickly
        Tinkerer,    // cares about restoring/creating rules (later)
        Saboteur,    // tries to prevent win (later)
        Support      // tries to keep things safe/stable (later)
    }

    public sealed class AgentProfile
    {
        public int AgentId { get; }
        public AgentRole Role { get; }

        // Utility weights: you can treat these like sliders.
        // Level 1 uses only a subset, but keep the shape stable for later.
        public float WeightWin { get; set; } = 100f;        // preference for achieving win
        public float WeightRestoreYou { get; set; } = 90f;  // preference for restoring agency if lost
        public float WeightStepCost { get; set; } = 1f;     // penalty per expected step (encourages short plans)
        public float WeightRisk { get; set; } = 0f;         // later: avoid defeat/sink, etc.
        public float WeightExplore { get; set; } = 1f;      // multiplier for ad proximity scoring

        public AgentProfile(int agentId, AgentRole role)
        {
            AgentId = agentId;
            Role = role;
        }
    }
}
