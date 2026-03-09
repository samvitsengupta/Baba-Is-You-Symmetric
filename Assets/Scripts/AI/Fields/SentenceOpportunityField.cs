// SentenceOpportunityField.cs
// Global field showing where sentences are easy to form.
// Built once per tick from 3 BFS passes (noun, verb, property sources).
//
// Low distance = sentence hotspot (near complementary word tiles).
// High distance = safe for displacement (far from word tiles).
//
// Consumers:
// - ConfigurationScanner: formation opportunity scoring.
// - AgentController: config scoring, displacement direction.

using System.Collections.Generic;
using BabaRGS.Core.State;
using BabaRGS.Core.Rules;
using BabaRGS.AI.Heuristics;

namespace BabaRGS.AI.Fields
{
    public sealed class SentenceOpportunityField
    {
        private readonly DistanceField _distToNoun = new();
        private readonly DistanceField _distToVerb = new();
        private readonly DistanceField _distToProp = new();

        private readonly List<CellCoord> _nounSources = new();
        private readonly List<CellCoord> _verbSources = new();
        private readonly List<CellCoord> _propSources = new();

        public DistanceField DistToNoun => _distToNoun;
        public DistanceField DistToVerb => _distToVerb;
        public DistanceField DistToProp => _distToProp;

        /// <summary>
        /// Build 3 BFS fields from current word tile positions.
        /// </summary>
        public void Build(WorldState state)
        {
            _nounSources.Clear();
            _verbSources.Clear();
            _propSources.Clear();

            foreach (var e in state.Entities)
            {
                if (e.Kind != EntityKind.WordTile || e.WordType == null) continue;
                var wt = e.WordType.Value;

                if (WordCategoryTable.IsNoun(wt))        _nounSources.Add(e.Pos);
                else if (WordCategoryTable.IsVerb(wt))   _verbSources.Add(e.Pos);
                else if (WordCategoryTable.IsProperty(wt)) _propSources.Add(e.Pos);
            }

            _distToNoun.Build(state.Grid, _nounSources);
            _distToVerb.Build(state.Grid, _verbSources);
            _distToProp.Build(state.Grid, _propSources);
        }

        /// <summary>
        /// Combined distance: sum of distances to nearest noun, verb, property.
        /// Low = sentence hotspot. High = far from word tiles (good for displacement).
        /// </summary>
        public int GetCombinedDist(CellCoord c, GridConfig grid)
        {
            int n = _distToNoun.Get(c, grid);
            int v = _distToVerb.Get(c, grid);
            int p = _distToProp.Get(c, grid);
            if (n >= DistanceField.INF || v >= DistanceField.INF || p >= DistanceField.INF)
                return DistanceField.INF;
            return n + v + p;
        }
    }
}
