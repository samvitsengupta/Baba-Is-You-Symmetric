// NavigationController.cs
// Provides instant per-tick movement decisions using DistanceField gradient descent.
// No search required — just follow the pre-computed distance gradient toward the target.

using BabaRGS.Core.State;
using BabaRGS.AI.Heuristics;

using Action = BabaRGS.Core.Actions.Action;
using Direction = BabaRGS.Core.Actions.Direction;

namespace BabaRGS.AI.Navigation
{
    public sealed class NavigationController
    {
        private readonly DistanceField _df = new();

        // Weighted (Dijkstra) navigation toward a single target using a cost map.
        public Action? GetMoveTowardWeighted(
            WorldState state,
            CellCoord agentPos,
            CellCoord target,
            int agentId,
            int[,] costMap,
            ObjectType? boundObjectType = null)
        {
            _df.BuildWeighted(state.Grid, new[] { target }, costMap);
            return ActionFromField(_df, agentPos, state.Grid, agentId, boundObjectType);
        }

        private static Action? ActionFromField(DistanceField df, CellCoord pos, GridConfig grid,
            int agentId, ObjectType? boundObjectType = null)
        {
            var best = df.BestNeighbor(pos, grid);
            if (best == null) return null;

            var target = best.Value;
            int ddx = target.X - pos.X;
            int ddy = target.Y - pos.Y;

            Direction dir;
            if (ddx == 1) dir = Direction.Right;
            else if (ddx == -1) dir = Direction.Left;
            else if (ddy == 1) dir = Direction.Up;
            else if (ddy == -1) dir = Direction.Down;
            else return null;

            return new Action(agentId, dir, boundObjectType);
        }
    }
}
