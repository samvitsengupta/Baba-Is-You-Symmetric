// WorldFact.cs
// Boolean facts about the world state, used as GOAP preconditions and effects.
// Each fact maps to a single bit in a WorldConditions bitfield.
// Add new facts here as mechanics expand — up to 64 supported.

namespace BabaRGS.AI.GOAP
{
    public enum WorldFact
    {
        // Agency
        HasYou,              // At least one object has the YOU property
        CanFormYouSentence,  // Word tiles for some NOUN-IS-YOU exist on the board

        // Victory
        HasWin,              // At least one object has the WIN property
        CanFormWinSentence,  // Word tiles for some NOUN-IS-WIN exist on the board
        YouOnWinCell,        // Any YOU object occupies same cell as any WIN object (= game won)

        // Future mechanics
        HasPush,
        HasStop,
        HasDefeat,
        HasSink,
        PathToWinClear,
    }
}
