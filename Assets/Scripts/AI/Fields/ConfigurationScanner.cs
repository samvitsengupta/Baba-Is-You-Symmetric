// ConfigurationScanner.cs
// Top-down sentence configuration scanner.
// Enumerates all valid NOUN x IS x PROPERTY tile triples, scores each by
// cost-aware Dijkstra distance to grammatical slots, and produces a ranked
// list of SentenceConfig. Replaces JigsawAdvertiser for sentence formation.
//
// Called once per tick by RGSController (shared, agent-independent).
// Agents then score the output through their own GOAP lens.

using System;
using System.Collections.Generic;
using BabaRGS.Core.State;
using BabaRGS.Core.Rules;
using BabaRGS.AI.Heuristics;
using BabaRGS.AI.GOAP;

namespace BabaRGS.AI.Fields
{
    public sealed class ConfigurationScanner
    {
        private readonly FieldConfig _config;
        private readonly DistanceField _df = new();
        private readonly List<SentenceConfig> _configs = new();
        private readonly SentenceScanner _sentenceScanner = new();

        // Tile collection buffers (reused to avoid allocation).
        private readonly List<(EntityId id, WordType word, CellCoord pos)> _nounTiles = new();
        private readonly List<(EntityId id, CellCoord pos)> _verbTiles = new();
        private readonly List<(EntityId id, WordType word, CellCoord pos)> _propTiles = new();

        // Disruption cache: cell -> cost for tiles in active sentences.
        private readonly Dictionary<CellCoord, float> _disruptionCache = new();

        public IReadOnlyList<SentenceConfig> Configs => _configs;

        public ConfigurationScanner(FieldConfig config)
        {
            _config = config;
        }

        /// <summary>
        /// Scan all possible sentence configurations and rank them.
        /// Called once per tick by the environment (RGSController).
        /// </summary>
        public void Scan(
            WorldState state,
            RuleIndex rules,
            ObstacleMap obstacles,
            SentenceOpportunityField opportunityField,
            IReadOnlyList<SymbolicAction> viableActions)
        {
            _configs.Clear();
            CollectWordTiles(state);
            BuildDisruptionCache(state);

            var costMap = obstacles.CostMap;

            // For each viable FormSentence action, enumerate tile triples.
            for (int a = 0; a < viableActions.Count; a++)
            {
                var action = viableActions[a];
                if (action.GoalMapping != GoalMappingKey.FormSentence) continue;

                if (!action.Parameters.TryGetValue("noun", out var nounStr) ||
                    !action.Parameters.TryGetValue("property", out var propStr))
                    continue;

                if (!Enum.TryParse<WordType>(nounStr, out var nounWord) ||
                    !Enum.TryParse<WordType>(propStr, out var propWord))
                    continue;

                int configsForThis = 0;

                // Find matching noun and property tiles.
                for (int ni = 0; ni < _nounTiles.Count; ni++)
                {
                    if (_nounTiles[ni].word != nounWord) continue;

                    for (int vi = 0; vi < _verbTiles.Count; vi++)
                    {
                        for (int pi = 0; pi < _propTiles.Count; pi++)
                        {
                            if (_propTiles[pi].word != propWord) continue;
                            if (configsForThis >= _config.MaxConfigsPerSentence) break;

                            // Skip if any two tiles are the same entity.
                            if (_nounTiles[ni].id == _verbTiles[vi].id ||
                                _nounTiles[ni].id == _propTiles[pi].id ||
                                _verbTiles[vi].id == _propTiles[pi].id)
                                continue;

                            var nounTile = _nounTiles[ni];
                            var verbTile = _verbTiles[vi];
                            var propTile = _propTiles[pi];

                            // Try each anchor × direction combination.
                            for (int anchor = 0; anchor < 3; anchor++)
                            {
                                TryFormation(state, costMap, opportunityField,
                                    nounTile, verbTile, propTile,
                                    anchor, horizontal: true, nounWord, propWord);

                                TryFormation(state, costMap, opportunityField,
                                    nounTile, verbTile, propTile,
                                    anchor, horizontal: false, nounWord, propWord);
                            }

                            configsForThis++;
                        }
                        if (configsForThis >= _config.MaxConfigsPerSentence) break;
                    }
                    if (configsForThis >= _config.MaxConfigsPerSentence) break;
                }
            }

            // Sort by BaseScore descending, cap at MaxTotalConfigs.
            _configs.Sort((a, b) => b.BaseScore.CompareTo(a.BaseScore));
            if (_configs.Count > _config.MaxTotalConfigs)
                _configs.RemoveRange(_config.MaxTotalConfigs, _configs.Count - _config.MaxTotalConfigs);
        }

        /// <summary>
        /// Get the best spatial cost for a given sentence type (for GOAP cost integration).
        /// Returns float.MaxValue if no viable config exists.
        /// </summary>
        public float GetBestSpatialCost(WordType nounWord, WordType propWord)
        {
            float best = float.MaxValue;
            for (int i = 0; i < _configs.Count; i++)
            {
                var c = _configs[i];
                if (c.NounWord == nounWord && c.PropWord == propWord && c.SpatialCost < best)
                    best = c.SpatialCost;
            }
            return best;
        }

        // ---- Formation evaluation ----

        private void TryFormation(
            WorldState state, int[,] costMap, SentenceOpportunityField oppField,
            (EntityId id, WordType word, CellCoord pos) nounTile,
            (EntityId id, CellCoord pos) verbTile,
            (EntityId id, WordType word, CellCoord pos) propTile,
            int anchorIndex, bool horizontal,
            WordType nounWord, WordType propWord)
        {
            // Determine the anchor tile's position.
            CellCoord anchorPos = anchorIndex switch
            {
                0 => nounTile.pos,
                1 => verbTile.pos,
                2 => propTile.pos,
                _ => nounTile.pos
            };

            // Compute slot positions based on grammar: NOUN IS PROPERTY
            // Horizontal: dx=+1, dy=0 (left to right)
            // Vertical: dx=0, dy=-1 (top to bottom, matching SentenceScanner)
            int dx = horizontal ? 1 : 0;
            int dy = horizontal ? 0 : -1;

            CellCoord nounSlotCell, verbSlotCell, propSlotCell;
            switch (anchorIndex)
            {
                case 0: // Noun is anchor
                    nounSlotCell = anchorPos;
                    verbSlotCell = anchorPos.Offset(dx, dy);
                    propSlotCell = anchorPos.Offset(2 * dx, 2 * dy);
                    break;
                case 1: // Verb is anchor
                    nounSlotCell = anchorPos.Offset(-dx, -dy);
                    verbSlotCell = anchorPos;
                    propSlotCell = anchorPos.Offset(dx, dy);
                    break;
                case 2: // Property is anchor
                    nounSlotCell = anchorPos.Offset(-2 * dx, -2 * dy);
                    verbSlotCell = anchorPos.Offset(-dx, -dy);
                    propSlotCell = anchorPos;
                    break;
                default:
                    return;
            }

            // Check all slots are in bounds.
            if (!state.Grid.InBounds(nounSlotCell) ||
                !state.Grid.InBounds(verbSlotCell) ||
                !state.Grid.InBounds(propSlotCell))
                return;

            // Reject impassable slots (unless the assigned tile is already there).
            if (costMap[nounSlotCell.X, nounSlotCell.Y] >= DistanceField.INF && nounTile.pos != nounSlotCell)
                return;
            if (costMap[verbSlotCell.X, verbSlotCell.Y] >= DistanceField.INF && verbTile.pos != verbSlotCell)
                return;
            if (costMap[propSlotCell.X, propSlotCell.Y] >= DistanceField.INF && propTile.pos != propSlotCell)
                return;

            // Lane check: are there at least 3 contiguous non-blocked cells along the formation direction?
            float laneBonus = ComputeLaneBonus(state.Grid, costMap, nounSlotCell, dx, dy);
            if (laneBonus <= 0f) return; // No viable lane — skip.

            // Formation opportunity: how close are the slots to matching word tile types?
            int nounOpp = oppField.DistToNoun.Get(nounSlotCell, state.Grid);
            int verbOpp = oppField.DistToVerb.Get(verbSlotCell, state.Grid);
            int propOpp = oppField.DistToProp.Get(propSlotCell, state.Grid);
            float formationOpportunity = 3f / Math.Max(1, nounOpp + verbOpp + propOpp);

            // Compute weighted distances from each tile to its slot (Dijkstra with cost map).
            int nounDist = ComputeDistance(state.Grid, nounTile.pos, nounSlotCell, costMap);
            int verbDist = ComputeDistance(state.Grid, verbTile.pos, verbSlotCell, costMap);
            int propDist = ComputeDistance(state.Grid, propTile.pos, propSlotCell, costMap);

            // If any tile can't reach its slot, skip.
            if (nounDist >= DistanceField.INF ||
                verbDist >= DistanceField.INF ||
                propDist >= DistanceField.INF)
                return;

            float spatialCost = (nounDist + verbDist + propDist) / _config.BoardDiagonal;

            // Completion: count how many tiles are already placed.
            int placed = 0;
            if (nounDist == 0) placed++;
            if (verbDist == 0) placed++;
            if (propDist == 0) placed++;
            float completionStage = placed / 3f;

            // Availability: penalty for tiles in active sentences (only if the tile needs to move).
            float availCost = 0f;
            if (nounDist > 0) availCost += GetDisruptionCost(nounTile.pos);
            if (verbDist > 0) availCost += GetDisruptionCost(verbTile.pos);
            if (propDist > 0) availCost += GetDisruptionCost(propTile.pos);

            // Penalize non-placed slots proportional to their cost map value.
            if (nounDist > 0) availCost += costMap[nounSlotCell.X, nounSlotCell.Y];
            if (verbDist > 0) availCost += costMap[verbSlotCell.X, verbSlotCell.Y];
            if (propDist > 0) availCost += costMap[propSlotCell.X, propSlotCell.Y];

            // Penalize target slots that overlap active sentences (prevents destroying them).
            if (nounDist > 0) availCost += GetDisruptionCost(nounSlotCell);
            if (verbDist > 0) availCost += GetDisruptionCost(verbSlotCell);
            if (propDist > 0) availCost += GetDisruptionCost(propSlotCell);

            var config = new SentenceConfig(
                nounSlot: new FormationSlot(nounSlotCell, nounTile.id, nounTile.pos, nounDist),
                verbSlot: new FormationSlot(verbSlotCell, verbTile.id, verbTile.pos, verbDist),
                propSlot: new FormationSlot(propSlotCell, propTile.id, propTile.pos, propDist),
                anchorIndex: anchorIndex,
                spatialCost: spatialCost,
                completionStage: completionStage,
                availabilityCost: availCost,
                laneBonus: laneBonus,
                formationOpportunity: formationOpportunity,
                nounWord: nounWord,
                propWord: propWord,
                isHorizontal: horizontal
            );

            _configs.Add(config);
        }

        // ---- Lane bonus ----

        private float ComputeLaneBonus(GridConfig grid, int[,] costMap, CellCoord start, int dx, int dy)
        {
            float totalCost = 0f;
            for (int i = 0; i < 3; i++)
            {
                var cell = start.Offset(i * dx, i * dy);
                if (!grid.InBounds(cell)) return 0f;
                int c = costMap[cell.X, cell.Y];
                if (c >= DistanceField.INF) return 0f;
                totalCost += c;
            }
            // 3 free cells → 3/3 = 1.0; 3 pushable cells → 3/15 = 0.2; sentence tiles → near 0.
            return 3f / totalCost;
        }

        // ---- Weighted distance (Dijkstra) ----

        private int ComputeDistance(GridConfig grid, CellCoord from, CellCoord to, int[,] costMap)
        {
            if (from == to) return 0;

            // A tile on a grid boundary can't be pushed inward — no OOB approach cell.
            if (from.X == 0 && to.X > from.X) return DistanceField.INF;
            if (from.X == grid.Width - 1 && to.X < from.X) return DistanceField.INF;
            if (from.Y == 0 && to.Y > from.Y) return DistanceField.INF;
            if (from.Y == grid.Height - 1 && to.Y < from.Y) return DistanceField.INF;

            // Use Dijkstra from the target slot, read distance at tile position.
            _df.BuildWeighted(grid, new[] { to }, costMap);
            return _df.Get(from, grid);
        }

        // ---- Word tile collection ----

        private void CollectWordTiles(WorldState state)
        {
            _nounTiles.Clear();
            _verbTiles.Clear();
            _propTiles.Clear();

            foreach (var e in state.Entities)
            {
                if (e.Kind != EntityKind.WordTile || e.WordType == null) continue;
                var wt = e.WordType.Value;

                if (WordCategoryTable.IsNoun(wt))
                    _nounTiles.Add((e.Id, wt, e.Pos));
                else if (WordCategoryTable.IsVerb(wt))
                    _verbTiles.Add((e.Id, e.Pos));
                else if (WordCategoryTable.IsProperty(wt))
                    _propTiles.Add((e.Id, wt, e.Pos));
            }
        }

        // ---- Disruption cache ----

        private void BuildDisruptionCache(WorldState state)
        {
            _disruptionCache.Clear();
            var sentences = _sentenceScanner.Scan(state);
            for (int i = 0; i < sentences.Count; i++)
            {
                var s = sentences[i];
                float cost = s.Property == WordType.You ? _config.DisruptionYou
                           : s.Property == WordType.Us  ? _config.DisruptionYou
                           : s.Property == WordType.Win ? _config.DisruptionWin
                           : _config.DisruptionOther;

                MarkDisruption(s.Start, cost);
                MarkDisruption(s.Start.Offset(s.Dx, s.Dy), cost);
                MarkDisruption(s.Start.Offset(2 * s.Dx, 2 * s.Dy), cost);
            }
        }

        private void MarkDisruption(CellCoord cell, float cost)
        {
            if (_disruptionCache.TryGetValue(cell, out var existing))
                _disruptionCache[cell] = Math.Max(existing, cost);
            else
                _disruptionCache[cell] = cost;
        }

        private float GetDisruptionCost(CellCoord cell)
            => _disruptionCache.TryGetValue(cell, out var cost) ? cost : 0f;
    }
}
