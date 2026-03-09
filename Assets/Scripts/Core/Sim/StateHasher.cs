// StateHasher.cs
// Produces a stable hash for a WorldState.
// Used by planners to avoid revisiting the same state during search.
//
// Key requirements:
//  - Stable across runs (do NOT depend on Dictionary iteration order).
//  - Sensitive to all entity positions/types (because that's what defines the state).
//
// Level 1 note: rules are derived from word tile positions, so hashing entities is enough.

using System;
using System.Collections.Generic;
using BabaRGS.Core.State;

namespace BabaRGS.Core.Sim
{
    public sealed class StateHasher
    {
        public int Hash(WorldState s)
        {
            // Collect entities into a list so we can sort them for stable ordering.
            var list = new List<Entity>(capacity: s.EntityCount);
            foreach (var e in s.Entities) list.Add(e);

            list.Sort((a, b) => a.Id.Value.CompareTo(b.Id.Value));

            var hc = new HashCode();
            hc.Add(s.Grid.Width);
            hc.Add(s.Grid.Height);
            hc.Add(list.Count);

            // Hash each entity's essential identity:
            // - kind (object vs word)
            // - type (object type or word type)
            // - position
            for (int i = 0; i < list.Count; i++)
            {
                var e = list[i];
                hc.Add((int)e.Kind);

                if (e.Kind == EntityKind.Object)
                {
                    hc.Add((int)e.ObjectType.Value);
                }
                else
                {
                    hc.Add((int)e.WordType.Value);
                }

                hc.Add(e.Pos.X);
                hc.Add(e.Pos.Y);
            }

            return hc.ToHashCode();
        }
    }
}
