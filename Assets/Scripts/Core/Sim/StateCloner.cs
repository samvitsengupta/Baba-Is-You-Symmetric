// StateCloner.cs
// Planning requires simulating many futures. That means we need fast, correct cloning.
// We clone the WorldState by re-creating it and re-adding all entities.
//
// IMPORTANT: WorldState has a private _nextId counter.
// If the clone later calls AllocateId(), we must ensure it won't reuse an existing id.
// Since WorldState doesn't currently expose a "SetNextId(...)" API,
// we set it via reflection as a practical stopgap.
// Later, we'll replace this with a proper method on WorldState.

using System;
using System.Reflection;
using BabaRGS.Core.State;

namespace BabaRGS.Core.Sim
{
    public sealed class StateCloner
    {
        private static readonly FieldInfo NextIdField =
            typeof(WorldState).GetField("_nextId", BindingFlags.Instance | BindingFlags.NonPublic);

        public WorldState Clone(WorldState src)
        {
            var dst = new WorldState(src.Grid);

            int maxId = 0;

            // Copy entities.
            foreach (var e in src.Entities)
            {
                dst.AddEntity(e);
                if (e.Id.Value > maxId) maxId = e.Id.Value;
            }

            // Ensure AllocateId() won't collide with existing ids.
            // If reflection fails, we still return a usable clone for Level 1 (since we don't spawn new entities),
            // but later iterations will want this fixed properly.
            if (NextIdField != null)
            {
                NextIdField.SetValue(dst, maxId + 1);
            }

            return dst;
        }
    }
}
