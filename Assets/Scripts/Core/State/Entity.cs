// Entity.cs
// "Entity" is the generic thing that can occupy a grid cell.
// In Baba-style games, both objects (BABA/FLAG) and word tiles (BABA/IS/YOU) are entities.
using System;

namespace BabaRGS.Core.State
{
    public enum EntityKind
    {
        Object,   // e.g., BABA, FLAG
        WordTile  // e.g., BABA (word), IS, YOU
    }

    public enum ObjectType
    {
        Baba,
        Flag,
        Rock,
        Wall,
        Keke,
        Water,
        Lava,
        Custom
    }

    public enum WordType
    {
        // Nouns (must match ObjectType names)
        Baba,
        Flag,
        Rock,
        Wall,
        Keke,
        Water,
        Lava,
        // Verbs
        Is,
        // Properties
        You,
        Win,
        Push,
        Stop,
        Sink,
        Defeat,
        Float,
        Hot,
        Melt,
        Us,
        // Conjunctions
        And
    }

    public readonly struct Entity
    {
        public readonly EntityId Id;
        public readonly EntityKind Kind;

        // Exactly one of these is meaningful depending on Kind.
        public readonly ObjectType? ObjectType;
        public readonly WordType? WordType;

        public readonly CellCoord Pos;

        private Entity(EntityId id, EntityKind kind, ObjectType? objectType, WordType? wordType, CellCoord pos)
        {
            Id = id;
            Kind = kind;
            ObjectType = objectType;
            WordType = wordType;
            Pos = pos;

            // Defensive invariant: prevents invalid mixed entities.
            if (kind == EntityKind.Object && objectType == null) throw new ArgumentException("Object entity must have ObjectType");
            if (kind == EntityKind.WordTile && wordType == null) throw new ArgumentException("WordTile entity must have WordType");
        }

        public static Entity MakeObject(EntityId id, ObjectType type, CellCoord pos)
            => new Entity(id, EntityKind.Object, type, null, pos);

        public static Entity MakeWord(EntityId id, WordType type, CellCoord pos)
            => new Entity(id, EntityKind.WordTile, null, type, pos);

        // Entities are immutable; "moving" produces a new instance.
        public Entity WithPos(CellCoord newPos)
            => new Entity(Id, Kind, ObjectType, WordType, newPos);

        public override string ToString()
        {
            return Kind switch
            {
                EntityKind.Object => $"Entity[{Id}] Object({ObjectType}) @ {Pos}",
                EntityKind.WordTile => $"Entity[{Id}] Word({WordType}) @ {Pos}",
                _ => $"Entity[{Id}] ? @ {Pos}",
            };
        }
    }
}
