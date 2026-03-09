// WorldConditions.cs
// Lightweight bitfield representing a set of boolean world facts.
// Used as GOAP preconditions, effects, and symbolic state.
// Supports up to 64 facts via ulong backing.

using System;

namespace BabaRGS.AI.GOAP
{
    public readonly struct WorldConditions : IEquatable<WorldConditions>
    {
        public static readonly WorldConditions Empty = new(0);

        private readonly ulong _bits;

        public ulong RawBits => _bits;

        public WorldConditions(ulong bits) => _bits = bits;

        public bool Has(WorldFact fact) => (_bits & (1UL << (int)fact)) != 0;

        public WorldConditions With(WorldFact fact)
            => new(_bits | (1UL << (int)fact));

        public WorldConditions Without(WorldFact fact)
            => new(_bits & ~(1UL << (int)fact));

        // True if every bit set in 'required' is also set in this.
        public bool SatisfiesAll(WorldConditions required)
            => (_bits & required._bits) == required._bits;

        // True if no bit set in 'disallowed' is set in this.
        public bool SatisfiesNone(WorldConditions disallowed)
            => (_bits & disallowed._bits) == 0;

        // Returns a new conditions with 'adds' set and 'removes' cleared.
        public WorldConditions ApplyEffects(WorldConditions adds, WorldConditions removes)
            => new((_bits & ~removes._bits) | adds._bits);

        // Returns only the bits that are set in 'required' but not in this.
        public WorldConditions Unsatisfied(WorldConditions required)
            => new(required._bits & ~_bits);

        // True if any bit set in 'other' is also set in this.
        public bool OverlapsWith(WorldConditions other)
            => (_bits & other._bits) != 0;

        public bool IsEmpty => _bits == 0;

        public bool Equals(WorldConditions other) => _bits == other._bits;
        public override bool Equals(object obj) => obj is WorldConditions wc && Equals(wc);
        public override int GetHashCode() => _bits.GetHashCode();

        public static bool operator ==(WorldConditions a, WorldConditions b) => a._bits == b._bits;
        public static bool operator !=(WorldConditions a, WorldConditions b) => a._bits != b._bits;

        // Combine two conditions (union of set bits).
        public static WorldConditions operator |(WorldConditions a, WorldConditions b)
            => new(a._bits | b._bits);

        public override string ToString() => Convert.ToString((long)_bits, 2);

        // Helper to build conditions from a list of facts.
        public static WorldConditions From(params WorldFact[] facts)
        {
            ulong bits = 0;
            for (int i = 0; i < facts.Length; i++)
                bits |= (1UL << (int)facts[i]);
            return new WorldConditions(bits);
        }
    }
}
