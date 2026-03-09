// Arbiter.cs
// Chooses which agent's proposal gets to act this step.
//
// There is ONE arbiter for the whole game because the world can only advance
// by one consistent transition per tick.
//
// Level 1: pick the best successful plan by highest utility score.
// If nobody has a plan, return "no action" (the controller can treat that as stall).

using BabaRGS.Core.Actions;

namespace BabaRGS.AI.RGS
{
    public sealed class Arbiter
    {
        public bool TryChooseAction(Proposal[] proposals, out Action chosen, out Proposal chosenProposal)
        {
            chosen = default;
            chosenProposal = default;

            float best = float.NegativeInfinity;
            int bestIdx = -1;

            for (int i = 0; i < proposals.Length; i++)
            {
                var p = proposals[i];

                // If there is no plan, or it failed, ignore it.
                if (!p.Plan.Success) continue;

                // Prefer higher utility.
                if (p.UtilityScore > best)
                {
                    best = p.UtilityScore;
                    bestIdx = i;
                }
            }

            if (bestIdx < 0)
                return false;

            chosenProposal = proposals[bestIdx];

            // Execute only the first action (receding-horizon / reflexive).
            // Important: The rest of the plan is thrown away and recomputed next tick.
            chosen = chosenProposal.Plan.Actions[0];
            return true;
        }
    }
}
