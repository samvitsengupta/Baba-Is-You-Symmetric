// TerminalEvaluator.cs
// Checks end conditions.
// Level 1 end condition: "game ends when baba touches the flag".
//
// In our rule-based formulation:
//  - Any object type with property YOU is "the player"
//  - Any object type with property WIN is the goal
//  - Win if any YOU occupies the same cell as any WIN
//
// Note: In Level 1, FLAG will *not* be WIN because "FLAG IS WIN" is scattered.
// So if you literally want "touch flag ends game" regardless of rules,
// we can hardcode it here. But the *modular* Baba-ish way is to make WIN depend on rules.
// For Level 1, you can choose either behavior; below I implement the Baba-ish version.

using BabaRGS.Core.State;
using BabaRGS.Core.Rules;

namespace BabaRGS.Core.Sim
{
    public sealed class TerminalEvaluator
    {
        // Baba-ish win check based on YOU and WIN properties.
        public bool IsWin(WorldState state, RuleIndex rules)
        {
            // Find all YOU object positions, then check if any is also WIN.
            foreach (var e in state.Entities)
            {
                if (e.Kind != EntityKind.Object || e.ObjectType == null) continue;

                var objType = e.ObjectType.Value;
                if (!rules.HasProperty(objType, PropertyType.You)) continue;

                // If any occupant in this cell is WIN, we win.
                var cell = e.Pos;
                var occ = state.GetOccupants(cell);
                for (int i = 0; i < occ.Count; i++)
                {
                    if (!state.TryGetEntity(occ[i], out var other)) continue;
                    if (other.Kind != EntityKind.Object || other.ObjectType == null) continue;

                    if (rules.HasProperty(other.ObjectType.Value, PropertyType.Win))
                        return true;
                }
            }

            return false;
        }

        // If you want the strict Level 1 behavior "touch FLAG ends game"
        // (even when FLAG isn't WIN yet), you can use this instead or alongside IsWin().
        public bool IsTouchingFlag(WorldState state)
        {
            CellCoord? flagPos = null;

            foreach (var e in state.Entities)
            {
                if (e.Kind == EntityKind.Object && e.ObjectType == ObjectType.Flag)
                {
                    flagPos = e.Pos;
                    break;
                }
            }

            if (flagPos == null) return false;

            foreach (var e in state.Entities)
            {
                if (e.Kind == EntityKind.Object && e.ObjectType == ObjectType.Baba)
                    return e.Pos == flagPos.Value;
            }

            return false;
        }
    }
}
