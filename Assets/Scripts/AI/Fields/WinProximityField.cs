// WinProximityField.cs
// BFS distance from every cell to the nearest WIN object.
// Rebuilt each tick. Replaces manual Manhattan distance for TouchWin scoring.

using System.Collections.Generic;
using BabaRGS.Core.State;
using BabaRGS.Core.Rules;
using BabaRGS.AI.Heuristics;

namespace BabaRGS.AI.Fields
{
    public sealed class WinProximityField
    {
        private readonly DistanceField _field = new();
        private readonly List<CellCoord> _targets = new();

        /// <summary>Distance to nearest WIN object. INF if none exist.</summary>
        public int Get(CellCoord c, GridConfig grid) => _field.Get(c, grid);

        public int[,] Dist => _field.Dist;

        public void Build(WorldState state, RuleIndex rules)
        {
            _targets.Clear();

            foreach (var e in state.Entities)
            {
                if (e.Kind != EntityKind.Object || e.ObjectType == null) continue;
                if (rules.HasProperty(e.ObjectType.Value, PropertyType.Win))
                    _targets.Add(e.Pos);
            }

            _field.Build(state.Grid, _targets);
        }
    }
}
