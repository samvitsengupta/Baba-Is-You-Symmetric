// AdvertisementBoard.cs
// Central board where the jigsaw system and GOAP post "advertisements" — spatial tasks
// that agents evaluate using utility scoring.
//
// Ad types:
//   NeedVerb / NeedProperty — jigsaw ads: a NOUN tile needs a neighbor filled.
//   ReachTarget             — walk to a WIN object.
//   BreakSentence           — disrupt an active sentence.
//
// Agents score ads based on priority × proximity and pick the best one each tick.

using System.Collections.Generic;
using BabaRGS.Core.State;
using BabaRGS.AI.GOAP;

namespace BabaRGS.AI.Ads
{
    public readonly struct Advertisement
    {
        public readonly string Type;           // "NeedVerb", "NeedProperty", "ReachTarget", "BreakSentence"
        public readonly CellCoord Location;    // target cell (where a tile needs to go, or where to walk)
        public readonly float Priority;        // urgency (from GOAP overlay / sentence importance)
        public readonly SymbolicAction Source; // non-null for ReachTarget/BreakSentence (the symbolic action)
        public readonly WordType? NounContext; // non-null for jigsaw ads (the anchoring noun)
        public readonly float CompletionStage; // 0.0, 0.33, or 0.67 — how close to a complete sentence
        public readonly float BestTileDistance; // min Manhattan from nearest matching tile to Location (-1 = N/A)

        // Canonical constructor.
        private Advertisement(string type, CellCoord location, float priority,
            SymbolicAction source, WordType? nounContext,
            float completionStage, float bestTileDistance)
        {
            Type = type;
            Location = location;
            Priority = priority;
            Source = source;
            NounContext = nounContext;
            CompletionStage = completionStage;
            BestTileDistance = bestTileDistance;
        }

        // For GOAP-linked ads (ReachTarget, BreakSentence).
        public Advertisement(string type, CellCoord location, float priority, SymbolicAction source,
            float completionStage = 0f)
            : this(type, location, priority, source, null, completionStage, -1f) { }

        // For jigsaw ads with known noun context (NeedVerb, NeedProperty from noun scan).
        public Advertisement(string type, CellCoord location, float priority, WordType nounContext,
            float completionStage)
            : this(type, location, priority, null, nounContext, completionStage, -1f) { }

        // For jigsaw ads without noun context (NeedNoun, verb/property-centered scans).
        public Advertisement(string type, CellCoord location, float priority, WordType? nounContext,
            float completionStage)
            : this(type, location, priority, null, nounContext, completionStage, -1f) { }

        // Return a copy with BestTileDistance populated (for pre-scoring pass).
        public Advertisement WithBestTileDistance(float dist)
            => new(Type, Location, Priority, Source, NounContext, CompletionStage, dist);

        public override string ToString()
            => NounContext != null
                ? $"Ad({Type} @ {Location}, noun={NounContext}, pri={Priority:F1}, stage={CompletionStage:F2})"
                : $"Ad({Type} @ {Location}, pri={Priority:F1}, src={Source?.Name})";
    }

    public sealed class AdvertisementBoard
    {
        private readonly List<Advertisement> _ads = new();

        public IReadOnlyList<Advertisement> Ads => _ads;

        public void Clear() => _ads.Clear();

        public void Post(Advertisement ad) => _ads.Add(ad);

        public void Replace(int index, Advertisement ad) => _ads[index] = ad;

        public void PostAll(IEnumerable<Advertisement> ads)
        {
            foreach (var ad in ads)
                _ads.Add(ad);
        }
    }
}
