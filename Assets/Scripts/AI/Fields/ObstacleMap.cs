// ObstacleMap.cs
// Shared weighted cost map, recomputed each tick from active rules.
// Consumers: ConfigurationScanner (slot viability), NavigationController (Dijkstra), AgentController.

using System.Collections.Generic;
using BabaRGS.Core.State;
using BabaRGS.Core.Rules;
using BabaRGS.AI.Heuristics;

namespace BabaRGS.AI.Fields
{
    public sealed class ObstacleMap
    {
        private readonly FieldConfig _config;
        private readonly SentenceScanner _sentenceScanner = new();

        private int[,] _costMap;

        /// <summary>Cost map for navigation, push routing, and scanner.</summary>
        public int[,] CostMap => _costMap;

        public ObstacleMap(FieldConfig config)
        {
            _config = config;
        }

        public void Build(WorldState state, RuleIndex rules)
        {
            int w = state.Grid.Width, h = state.Grid.Height;

            if (_costMap == null || _costMap.GetLength(0) != w || _costMap.GetLength(1) != h)
            {
                _costMap = new int[w, h];
            }

            // Pass 1: set base costs.
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    _costMap[x, y] = 1; // base step cost
                }
            }

            // Pass 1b: edge penalties — discourage routing tiles to grid boundaries.
            for (int y = 0; y < h; y++)
            {
                ElevateCost(new CellCoord(0, y), _config.NavCostEdge);
                ElevateCost(new CellCoord(w - 1, y), _config.NavCostEdge);
            }
            for (int x = 1; x < w - 1; x++)
            {
                ElevateCost(new CellCoord(x, 0), _config.NavCostEdge);
                ElevateCost(new CellCoord(x, h - 1), _config.NavCostEdge);
            }

            foreach (var e in state.Entities)
            {
                if (e.Kind == EntityKind.WordTile)
                {
                    ElevateCost(e.Pos, _config.NavCostPushable);
                }
                else if (e.Kind == EntityKind.Object && e.ObjectType != null)
                {
                    var ot = e.ObjectType.Value;

                    if (rules.HasProperty(ot, PropertyType.You)
                        || rules.HasProperty(ot, PropertyType.Us))
                    {
                        ElevateCost(e.Pos, _config.NavCostAgent);
                        continue;
                    }

                    if (rules.HasProperty(ot, PropertyType.Push))
                    {
                        ElevateCost(e.Pos, _config.NavCostPushable);
                    }
                    else if (rules.HasProperty(ot, PropertyType.Stop))
                    {
                        _costMap[e.Pos.X, e.Pos.Y] = DistanceField.INF;
                    }
                }
            }

            // Pass 2: overlay sentence costs.
            var sentences = _sentenceScanner.Scan(state);
            for (int i = 0; i < sentences.Count; i++)
            {
                var s = sentences[i];
                if (!WordMapping.TryMapProperty(s.Property, out var propType)) continue;

                int cost = propType switch
                {
                    PropertyType.You => _config.NavCostSentenceYou,
                    PropertyType.Us  => _config.NavCostSentenceYou,
                    PropertyType.Win => _config.NavCostSentenceWin,
                    _ => _config.NavCostSentenceOther
                };

                ElevateCost(s.Start, cost);
                ElevateCost(s.Start.Offset(s.Dx, s.Dy), cost);
                ElevateCost(s.Start.Offset(2 * s.Dx, 2 * s.Dy), cost);
            }

        }

        /// <summary>Elevate cost to the higher value (keeps max cost if multiple entities overlap).</summary>
        private void ElevateCost(CellCoord c, int cost)
        {
            if (cost > _costMap[c.X, c.Y])
                _costMap[c.X, c.Y] = cost;
        }

    }
}
