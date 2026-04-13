// RewardDensityField.cs
// Per-cell reward density: sum of (opportunity.DynamicReward / (1 + dist_to_target)).
// Used as fallback navigation when no opportunity scores well (replaces random walk).
// Provides gradient descent toward reward-dense areas of the board.

using System;
using System.Collections.Generic;
using BabaRGS.Core.State;
using BabaRGS.AI.Rewards;

namespace BabaRGS.AI.Fields
{
    public sealed class RewardDensityField
    {
        private float[,] _density;

        /// <summary>Density value at a cell. Higher = more nearby reward.</summary>
        public float Get(CellCoord c, GridConfig grid)
        {
            if (_density == null || !grid.InBounds(c)) return 0f;
            return _density[c.X, c.Y];
        }

        /// <summary>
        /// Build density map from current opportunities.
        /// Each opportunity radiates its DynamicReward with inverse-distance falloff.
        /// </summary>
        public void Build(GridConfig grid, IReadOnlyList<RewardOpportunity> opportunities)
        {
            int w = grid.Width, h = grid.Height;

            if (_density == null || _density.GetLength(0) != w || _density.GetLength(1) != h)
                _density = new float[w, h];

            // Clear.
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                    _density[x, y] = 0f;

            // Accumulate density from each opportunity.
            for (int i = 0; i < opportunities.Count; i++)
            {
                var opp = opportunities[i];
                if (!opp.IsAvailable) continue;
                if (opp.DynamicReward <= 0f) continue;

                var tc = opp.TargetCell;
                if (!grid.InBounds(tc)) continue;

                // Radiate reward to all cells within a reasonable radius.
                int radius = Math.Min(w + h, 20); // cap for performance
                int minX = Math.Max(0, tc.X - radius);
                int maxX = Math.Min(w - 1, tc.X + radius);
                int minY = Math.Max(0, tc.Y - radius);
                int maxY = Math.Min(h - 1, tc.Y + radius);

                for (int y = minY; y <= maxY; y++)
                {
                    for (int x = minX; x <= maxX; x++)
                    {
                        int dist = Math.Abs(x - tc.X) + Math.Abs(y - tc.Y);
                        _density[x, y] += opp.DynamicReward / (1f + dist);
                    }
                }
            }
        }

        /// <summary>
        /// Returns the adjacent cell with the highest density (gradient ascent).
        /// Returns null if no neighbor has positive density.
        /// </summary>
        public CellCoord? BestNeighbor(CellCoord pos, GridConfig grid)
        {
            if (_density == null) return null;

            float bestDensity = Get(pos, grid);
            CellCoord? best = null;

            CheckNeighbor(pos.Offset(1, 0), grid, ref bestDensity, ref best);
            CheckNeighbor(pos.Offset(-1, 0), grid, ref bestDensity, ref best);
            CheckNeighbor(pos.Offset(0, 1), grid, ref bestDensity, ref best);
            CheckNeighbor(pos.Offset(0, -1), grid, ref bestDensity, ref best);

            return best;
        }

        private void CheckNeighbor(CellCoord n, GridConfig grid, ref float bestDensity, ref CellCoord? best)
        {
            if (!grid.InBounds(n)) return;
            float d = _density[n.X, n.Y];
            if (d > bestDensity)
            {
                bestDensity = d;
                best = n;
            }
        }
    }
}
