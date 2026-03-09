// WorldState.cs
// The authoritative snapshot of the world: entities + fast indexes.
//
// Design goals (important for later):
//  - Deterministic: same inputs -> same outputs.
//  - Cloneable: planning will copy states a lot.
//  - Indexable: quickly answer "what is at this cell?" and "where is entity X?".
using System;
using System.Collections.Generic;

namespace BabaRGS.Core.State
{
    public sealed class WorldState
    {
        public GridConfig Grid { get; }

        // Entities by id: this is the "truth".
        private readonly Dictionary<EntityId, Entity> _entitiesById = new();

        // Occupancy index: cell -> list of entity ids in that cell.
        // We store ids instead of entities to avoid duplicating data.
        private readonly Dictionary<CellCoord, List<EntityId>> _occ = new();

        // Next id generator (monotonic). In Level 1, LevelLoader can also assign ids explicitly.
        private int _nextId = 1;

        public WorldState(GridConfig grid)
        {
            Grid = grid;
        }

        // ---- Entity enumeration ----

        public IEnumerable<Entity> Entities
        {
            get
            {
                foreach (var kv in _entitiesById)
                    yield return kv.Value;
            }
        }

        public int EntityCount => _entitiesById.Count;

        public bool TryGetEntity(EntityId id, out Entity e) => _entitiesById.TryGetValue(id, out e);

        // ---- Occupancy queries ----

        // Returns a read-only view of ids in the cell.
        // NOTE: do not mutate the returned list. If you need to mutate, use internal helpers.
        public IReadOnlyList<EntityId> GetOccupants(CellCoord c)
        {
            if (_occ.TryGetValue(c, out var list)) return list;
            return Array.Empty<EntityId>();
        }

        // Convenience: does this cell contain any entity satisfying predicate?
        public bool CellAny(CellCoord c, Func<Entity, bool> pred)
        {
            if (!_occ.TryGetValue(c, out var ids)) return false;
            for (int i = 0; i < ids.Count; i++)
            {
                var id = ids[i];
                // ids in _occ should always exist in _entitiesById (invariant).
                var e = _entitiesById[id];
                if (pred(e)) return true;
            }
            return false;
        }

        // ---- Mutation API (used by simulator/loader) ----

        // Creates a new unique EntityId.
        public EntityId AllocateId() => new EntityId(_nextId++);

        // Adds entity and updates indexes.
        public void AddEntity(Entity e)
        {
            if (!Grid.InBounds(e.Pos)) throw new ArgumentException($"Entity position out of bounds: {e.Pos}");
            if (_entitiesById.ContainsKey(e.Id)) throw new ArgumentException($"Duplicate EntityId: {e.Id}");

            _entitiesById[e.Id] = e;
            OccAdd(e.Pos, e.Id);
        }

        public void RemoveEntity(EntityId id)
        {
            if (!_entitiesById.TryGetValue(id, out var e)) return;
            _entitiesById.Remove(id);
            OccRemove(e.Pos, id);
        }

        // Move updates both "truth" and the occupancy index.
        public void MoveEntity(EntityId id, CellCoord newPos)
        {
            if (!Grid.InBounds(newPos)) throw new ArgumentException($"Move out of bounds: {newPos}");
            if (!_entitiesById.TryGetValue(id, out var e)) throw new ArgumentException($"Unknown EntityId: {id}");

            if (e.Pos == newPos) return;

            // Update occupancy index first/last doesn't matter as long as invariants hold,
            // but doing remove->add is easiest to reason about.
            OccRemove(e.Pos, id);

            var moved = e.WithPos(newPos);
            _entitiesById[id] = moved;

            OccAdd(newPos, id);
        }

        // ---- Internal occupancy helpers ----

        private void OccAdd(CellCoord c, EntityId id)
        {
            if (!_occ.TryGetValue(c, out var list))
            {
                list = new List<EntityId>(capacity: 2);
                _occ[c] = list;
            }
            list.Add(id);
        }

        private void OccRemove(CellCoord c, EntityId id)
        {
            if (!_occ.TryGetValue(c, out var list)) return;

            // Remove by scan; lists are small in grid games, so O(k) is fine.
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i] == id)
                {
                    list.RemoveAt(i);
                    break;
                }
            }

            // Keep dictionary clean to reduce memory/hashing in planners.
            if (list.Count == 0) _occ.Remove(c);
        }
    }
}
