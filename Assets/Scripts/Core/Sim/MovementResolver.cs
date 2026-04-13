// MovementResolver.cs
// Applies the movement implied by an Action.
//
// Push mechanics (standard Baba rules):
//  - Only objects with property YOU move voluntarily.
//  - Word tiles are always pushable (inherent to Baba Is You).
//  - Objects with PUSH property (from rules) are also pushable.
//  - Push chains: if a pushed entity lands on another pushable, that one pushes too.
//  - If the chain hits out-of-bounds or an unpushable blocker, the entire move is blocked.
//  - No partial pushes: either the whole chain shifts, or nothing moves.

using System.Collections.Generic;
using BabaRGS.Core.Actions;
using BabaRGS.Core.State;
using BabaRGS.Core.Rules;

namespace BabaRGS.Core.Sim
{
    public sealed class MovementResolver
    {
        // Scratch lists reused across calls to avoid allocations.
        private readonly List<EntityId> _pushChain = new();
        private readonly List<EntityId> _youEntities = new();

        public void Apply(WorldState state, Action action, RuleIndex rules)
        {
            var delta = ToDelta(action.Dir);

            // Collect YOU entities to move. If BoundObjectType is set (independent
            // control), only move entities of that type. Otherwise legacy: all YOU.
            _youEntities.Clear();
            foreach (var e in state.Entities)
            {
                if (e.Kind != EntityKind.Object) continue;
                if (e.ObjectType == null) continue;
                if (!rules.HasProperty(e.ObjectType.Value, PropertyType.You)
                    && !rules.HasProperty(e.ObjectType.Value, PropertyType.Us)) continue;
                if (action.BoundObjectType.HasValue && e.ObjectType.Value != action.BoundObjectType.Value) continue;
                _youEntities.Add(e.Id);
            }

            for (int i = 0; i < _youEntities.Count; i++)
            {
                if (!state.TryGetEntity(_youEntities[i], out var youEntity)) continue;

                var from = youEntity.Pos;
                var to = from.Offset(delta.dx, delta.dy);

                if (!state.Grid.InBounds(to))
                    continue; // wall blocks movement

                // Build push chain starting from the target cell.
                if (!TryBuildPushChain(state, rules, to, delta))
                    continue; // chain is blocked, entire move cancelled

                // Execute: shift chain entities back-to-front, then move YOU.
                for (int c = _pushChain.Count - 1; c >= 0; c--)
                {
                    var chainId = _pushChain[c];
                    if (!state.TryGetEntity(chainId, out var chainEntity)) continue;
                    var dest = chainEntity.Pos.Offset(delta.dx, delta.dy);
                    state.MoveEntity(chainId, dest);
                }

                state.MoveEntity(youEntity.Id, to);
            }
        }

        // Walk cells in the push direction, collecting pushable entities.
        // Returns true if the chain can resolve (end cell is free + in-bounds).
        private bool TryBuildPushChain(WorldState state, RuleIndex rules, CellCoord start, (int dx, int dy) delta)
        {
            _pushChain.Clear();
            var cell = start;

            while (true)
            {
                if (!state.Grid.InBounds(cell))
                    return false; // chain hits wall

                bool hasPushable = false;
                bool hasBlocker = false;
                var occupants = state.GetOccupants(cell);

                for (int i = 0; i < occupants.Count; i++)
                {
                    if (!state.TryGetEntity(occupants[i], out var e)) continue;

                    if (IsPushable(e, rules))
                    {
                        _pushChain.Add(e.Id);
                        hasPushable = true;
                    }
                    else if (IsBlocker(e, rules))
                    {
                        hasBlocker = true;
                    }
                    // Non-pushable, non-blocker entities (e.g., Flag without STOP)
                    // are overlappable — they don't block the chain.
                }

                if (hasBlocker)
                    return false; // chain hits an unpushable blocker

                if (!hasPushable)
                    return true; // empty/overlappable cell — chain resolves here

                // Continue walking in the push direction.
                cell = cell.Offset(delta.dx, delta.dy);
            }
        }

        // Word tiles are always pushable in Baba Is You.
        // Objects with the PUSH property (from active rules) are also pushable.
        // YOU entities are also pushable (agents push each other rather than overlap).
        private static bool IsPushable(Entity e, RuleIndex rules)
        {
            if (e.Kind == EntityKind.WordTile)
                return true;

            if (e.Kind == EntityKind.Object && e.ObjectType != null)
            {
                var ot = e.ObjectType.Value;
                return rules.HasProperty(ot, PropertyType.Push)
                    || rules.HasProperty(ot, PropertyType.You)
                    || rules.HasProperty(ot, PropertyType.Us);
            }

            return false;
        }

        // STOP objects block movement entirely.
        private static bool IsBlocker(Entity e, RuleIndex rules)
        {
            if (e.Kind != EntityKind.Object || e.ObjectType == null)
                return false;

            return rules.HasProperty(e.ObjectType.Value, PropertyType.Stop);
        }


        private static (int dx, int dy) ToDelta(Direction d)
        {
            return d switch
            {
                Direction.Up => (0, 1),
                Direction.Down => (0, -1),
                Direction.Left => (-1, 0),
                Direction.Right => (1, 0),
                _ => (0, 0)
            };
        }
    }
}
