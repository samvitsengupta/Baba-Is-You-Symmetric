// NeedModel.cs
// Computes "need signals" from the current state.
//
// Needs are not goals. Needs are *state deficiencies* that raise urgency.
// Example: If no YOU exists, the "restore agency" need is maximal.
//
// This stays small but becomes important later when states get complex.

using BabaRGS.Core.State;
using BabaRGS.Core.Rules;

namespace BabaRGS.AI.Utility
{
    public readonly struct NeedState
    {
        // Core "can we act?" signal.
        public readonly bool HasYou;

        // Whether a WIN target exists under current rules.
        public readonly bool HasWin;

        public NeedState(bool hasYou, bool hasWin)
        {
            HasYou = hasYou;
            HasWin = hasWin;
        }
    }

    public sealed class NeedModel
    {
        public NeedState Compute(WorldState state, RuleIndex rules)
        {
            bool hasYou = false;
            bool hasWin = false;

            foreach (var e in state.Entities)
            {
                if (e.Kind != EntityKind.Object || e.ObjectType == null) continue;

                var t = e.ObjectType.Value;

                if (!hasYou && rules.HasProperty(t, PropertyType.You)) hasYou = true;
                if (!hasWin && rules.HasProperty(t, PropertyType.Win)) hasWin = true;

                if (hasYou && hasWin) break;
            }

            return new NeedState(hasYou, hasWin);
        }

        // Optional helper: convert to a numeric urgency signal [0..1].
        // For Level 1: "no YOU" is the only hard emergency.
        public float UrgencyRestoreYou(NeedState ns) => ns.HasYou ? 0f : 1f;
    }
}
