// DistanceField.cs
// Builds a grid "distance-to-target" map using BFS on cells.
//
// Used for:
// - Heuristic estimates ("how far is BABA from the FLAG?")
// - NavigationController gradient descent (instant pathfinding)
// - Reachability checks ("can any X reach any Y?")
//
// Output:
// - Distance[x,y] = minimum number of moves from (x,y) to *any* target cell.
// - Unreachable cells get a large sentinel (INF).

using System.Collections.Generic;
using BabaRGS.Core.State;

namespace BabaRGS.AI.Heuristics
{
    public sealed class DistanceField
    {
        public int[,] Dist { get; private set; }

        public const int INF = int.MaxValue / 4;

        // Build distances from every cell to the nearest target.
        // blocked: optional set of impassable cells (e.g., STOP entities).
        public void Build(GridConfig grid, IReadOnlyList<CellCoord> targets, HashSet<CellCoord> blocked = null)
        {
            Dist = new int[grid.Width, grid.Height];

            for (int y = 0; y < grid.Height; y++)
                for (int x = 0; x < grid.Width; x++)
                    Dist[x, y] = INF;

            var q = new Queue<CellCoord>(capacity: grid.Width * grid.Height);

            for (int i = 0; i < targets.Count; i++)
            {
                var t = targets[i];
                if (!grid.InBounds(t)) continue;
                if (Dist[t.X, t.Y] == 0) continue;

                Dist[t.X, t.Y] = 0;
                q.Enqueue(t);
            }

            while (q.Count > 0)
            {
                var cur = q.Dequeue();
                var baseD = Dist[cur.X, cur.Y];

                ExpandNeighbor(grid, q, cur.Offset(1, 0), baseD + 1, blocked);
                ExpandNeighbor(grid, q, cur.Offset(-1, 0), baseD + 1, blocked);
                ExpandNeighbor(grid, q, cur.Offset(0, 1), baseD + 1, blocked);
                ExpandNeighbor(grid, q, cur.Offset(0, -1), baseD + 1, blocked);
            }
        }

        public int Get(CellCoord c, GridConfig grid)
        {
            if (!grid.InBounds(c) || Dist == null) return INF;
            return Dist[c.X, c.Y];
        }

        // Returns the adjacent cell with the lowest distance value (gradient descent).
        // Returns null if already at a target (distance 0) or no valid neighbor exists.
        public CellCoord? BestNeighbor(CellCoord pos, GridConfig grid)
        {
            if (Dist == null) return null;

            int bestDist = Get(pos, grid);
            CellCoord? best = null;

            CheckNeighbor(pos.Offset(1, 0), grid, ref bestDist, ref best);
            CheckNeighbor(pos.Offset(-1, 0), grid, ref bestDist, ref best);
            CheckNeighbor(pos.Offset(0, 1), grid, ref bestDist, ref best);
            CheckNeighbor(pos.Offset(0, -1), grid, ref bestDist, ref best);

            return best;
        }

        private void CheckNeighbor(CellCoord n, GridConfig grid, ref int bestDist, ref CellCoord? best)
        {
            var d = Get(n, grid);
            if (d < bestDist)
            {
                bestDist = d;
                best = n;
            }
        }

        private void ExpandNeighbor(GridConfig grid, Queue<CellCoord> q, CellCoord n, int newD, HashSet<CellCoord> blocked)
        {
            if (!grid.InBounds(n)) return;
            if (blocked != null && blocked.Contains(n)) return;
            if (Dist[n.X, n.Y] <= newD) return;
            Dist[n.X, n.Y] = newD;
            q.Enqueue(n);
        }

        // ---- Dijkstra (weighted) ----

        /// <summary>
        /// Build weighted distance field using Dijkstra.
        /// costMap[x,y] = traversal cost for that cell (1 = free, INF = impassable).
        /// </summary>
        public void BuildWeighted(GridConfig grid, IReadOnlyList<CellCoord> targets, int[,] costMap)
        {
            int w = grid.Width, h = grid.Height;
            Dist = new int[w, h];

            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                    Dist[x, y] = INF;

            var heap = new MinHeap(w * h);

            for (int i = 0; i < targets.Count; i++)
            {
                var t = targets[i];
                if (!grid.InBounds(t)) continue;
                if (Dist[t.X, t.Y] == 0) continue;
                Dist[t.X, t.Y] = 0;
                heap.Push(t.X + t.Y * w, 0);
            }

            while (heap.Count > 0)
            {
                int packed = heap.Pop();
                int cx = packed % w;
                int cy = packed / w;
                int curDist = Dist[cx, cy];

                ExpandWeighted(grid, heap, w, new CellCoord(cx + 1, cy), curDist, costMap);
                ExpandWeighted(grid, heap, w, new CellCoord(cx - 1, cy), curDist, costMap);
                ExpandWeighted(grid, heap, w, new CellCoord(cx, cy + 1), curDist, costMap);
                ExpandWeighted(grid, heap, w, new CellCoord(cx, cy - 1), curDist, costMap);
            }
        }

        private void ExpandWeighted(GridConfig grid, MinHeap heap, int w, CellCoord n, int curDist, int[,] costMap)
        {
            if (!grid.InBounds(n)) return;
            int cost = costMap[n.X, n.Y];
            if (cost >= INF) return;
            int newDist = curDist + cost;
            if (newDist >= Dist[n.X, n.Y]) return;
            Dist[n.X, n.Y] = newDist;
            heap.Push(n.X + n.Y * w, newDist);
        }

        // Minimal binary min-heap for Dijkstra.
        private sealed class MinHeap
        {
            private readonly List<(int index, int priority)> _data;

            public int Count => _data.Count;

            public MinHeap(int capacity)
            {
                _data = new List<(int, int)>(capacity);
            }

            public void Push(int nodeIndex, int priority)
            {
                _data.Add((nodeIndex, priority));
                SiftUp(_data.Count - 1);
            }

            public int Pop()
            {
                var top = _data[0].index;
                int last = _data.Count - 1;
                _data[0] = _data[last];
                _data.RemoveAt(last);
                if (_data.Count > 0)
                    SiftDown(0);
                return top;
            }

            private void SiftUp(int i)
            {
                while (i > 0)
                {
                    int parent = (i - 1) / 2;
                    if (_data[i].priority >= _data[parent].priority) break;
                    (_data[i], _data[parent]) = (_data[parent], _data[i]);
                    i = parent;
                }
            }

            private void SiftDown(int i)
            {
                int count = _data.Count;
                while (true)
                {
                    int smallest = i;
                    int left = 2 * i + 1;
                    int right = 2 * i + 2;

                    if (left < count && _data[left].priority < _data[smallest].priority)
                        smallest = left;
                    if (right < count && _data[right].priority < _data[smallest].priority)
                        smallest = right;

                    if (smallest == i) break;
                    (_data[i], _data[smallest]) = (_data[smallest], _data[i]);
                    i = smallest;
                }
            }
        }
    }
}
