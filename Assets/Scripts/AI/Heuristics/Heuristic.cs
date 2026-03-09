// Heuristic.cs
// Computes an admissible-ish estimate of "distance to satisfying a goal".
//
// Uses DynamicGoal.DebugName to identify which heuristic to apply.
// - "Reach WIN": distance from nearest YOU to nearest WIN.
// - "Form X IS Y": estimate cost of pushing word tiles into a sentence.
// - Default: 0 (optimistic fallback).

using System;
using System.Collections.Generic;
using BabaRGS.Core.State;
using BabaRGS.Core.Rules;
using BabaRGS.AI.Goals;

namespace BabaRGS.AI.Heuristics
{
    public sealed class Heuristic
    {
        private readonly DistanceField _df = new();

        public int Estimate(WorldState state, RuleIndex rules, IGoal goal)
        {
            var name = goal.DebugName;

            if (name.StartsWith("Reach WIN", StringComparison.Ordinal))
                return EstimateReachWin(state, rules);

            if (name.StartsWith("Form ", StringComparison.Ordinal))
                return EstimateFormSentence(state, rules);

            return 0;
        }

        private int EstimateReachWin(WorldState state, RuleIndex rules)
        {
            var winCells = new List<CellCoord>();
            foreach (var e in state.Entities)
            {
                if (e.Kind != EntityKind.Object || e.ObjectType == null) continue;
                if (rules.HasProperty(e.ObjectType.Value, PropertyType.Win))
                    winCells.Add(e.Pos);
            }

            if (winCells.Count == 0)
                return DistanceField.INF;

            _df.Build(state.Grid, winCells);

            var best = DistanceField.INF;
            foreach (var e in state.Entities)
            {
                if (e.Kind != EntityKind.Object || e.ObjectType == null) continue;
                if (!rules.HasProperty(e.ObjectType.Value, PropertyType.You)) continue;

                var d = _df.Get(e.Pos, state.Grid);
                if (d < best) best = d;
            }

            return best;
        }

        // Heuristic for sentence formation:
        // Find positions of all NOUN, IS, and PROPERTY word tiles.
        // Estimate minimum total displacement to arrange any valid triple into a line.
        // Add distance from nearest YOU to nearest tile that needs pushing.
        private int EstimateFormSentence(WorldState state, RuleIndex rules)
        {
            // Collect word tile positions by category.
            var nouns = new List<CellCoord>();
            var isTiles = new List<CellCoord>();
            var properties = new List<CellCoord>();
            CellCoord? youPos = null;

            foreach (var e in state.Entities)
            {
                if (e.Kind == EntityKind.WordTile && e.WordType != null)
                {
                    var w = e.WordType.Value;
                    if (WordCategoryTable.IsNoun(w))
                        nouns.Add(e.Pos);
                    else if (WordCategoryTable.IsVerb(w))
                        isTiles.Add(e.Pos);
                    else if (WordCategoryTable.IsProperty(w))
                        properties.Add(e.Pos);
                }

                // Track nearest YOU object for "approach" cost.
                if (e.Kind == EntityKind.Object && e.ObjectType != null)
                {
                    if (rules.HasProperty(e.ObjectType.Value, PropertyType.You))
                        youPos = e.Pos;
                }
            }

            if (nouns.Count == 0 || isTiles.Count == 0 || properties.Count == 0)
                return DistanceField.INF;

            // Try all combinations of (noun, is, property) and both orientations.
            // For each triple, compute displacement to align them adjacent.
            int bestCost = DistanceField.INF;

            for (int n = 0; n < nouns.Count; n++)
            {
                for (int s = 0; s < isTiles.Count; s++)
                {
                    for (int p = 0; p < properties.Count; p++)
                    {
                        var nPos = nouns[n];
                        var sPos = isTiles[s];
                        var pPos = properties[p];

                        // Horizontal alignment: noun at (x,y), is at (x+1,y), property at (x+2,y).
                        // Use the IS tile position as anchor.
                        int hCost = Manhattan(nPos, sPos.Offset(-1, 0))
                                  + Manhattan(pPos, sPos.Offset(1, 0));

                        // Vertical alignment: noun at (x,y), is at (x,y+1), property at (x,y+2).
                        int vCost = Manhattan(nPos, sPos.Offset(0, -1))
                                  + Manhattan(pPos, sPos.Offset(0, 1));

                        int tileCost = Math.Min(hCost, vCost);

                        // Add distance from YOU to the nearest tile (approach cost).
                        if (youPos != null)
                        {
                            int approachCost = Math.Min(
                                Math.Min(Manhattan(youPos.Value, nPos), Manhattan(youPos.Value, sPos)),
                                Manhattan(youPos.Value, pPos));
                            tileCost += approachCost;
                        }

                        if (tileCost < bestCost)
                            bestCost = tileCost;
                    }
                }
            }

            return bestCost;
        }

        private static int Manhattan(CellCoord a, CellCoord b)
            => Math.Abs(a.X - b.X) + Math.Abs(a.Y - b.Y);
    }
}
