// BFSPlanner.cs
// A* search over WorldState transitions, guided by the Heuristic class.
//
// Uses f = g + h ordering (g = depth, h = heuristic estimate).
// Falls back to BFS behavior when heuristic returns 0.
//
// Key detail for Baba-like games:
// - The "meaning" of actions depends on rules, which depend on word tiles (part of state).
// - Therefore: we never apply hand-written symbolic effects.
// - We always advance by calling the real simulator: sim.Step(state, action).

using System.Collections.Generic;
using System.Diagnostics;
using BabaRGS.Core.Actions;
using BabaRGS.Core.State;
using BabaRGS.Core.Sim;
using BabaRGS.Core.Rules;
using BabaRGS.AI.Goals;
using BabaRGS.AI.Heuristics;

namespace BabaRGS.AI.Planning
{
    public sealed class BFSPlanner : IPlanner
    {
        private readonly StateHasher _hasher;
        private readonly ActionGenerator _actionGen;
        private readonly RuleExtractor _ruleExtractor;
        private readonly Heuristic _heuristic;

        public BFSPlanner(StateHasher hasher, ActionGenerator actionGen, RuleExtractor ruleExtractor, Heuristic heuristic)
        {
            _hasher = hasher;
            _actionGen = actionGen;
            _ruleExtractor = ruleExtractor;
            _heuristic = heuristic;
        }

        private sealed class Node
        {
            public readonly WorldState State;
            public readonly RuleIndex Rules;
            public readonly int Depth;
            public readonly int ParentIndex;
            public readonly Action ActionFromParent;

            public Node(WorldState state, RuleIndex rules, int depth, int parentIndex, Action actionFromParent)
            {
                State = state;
                Rules = rules;
                Depth = depth;
                ParentIndex = parentIndex;
                ActionFromParent = actionFromParent;
            }
        }

        public PlanResult Plan(WorldState start, IGoal goal, PlanningBudget budget, WorldSimulator sim,
            int agentId, ObjectType? boundType = null)
        {
            var startRules = _ruleExtractor.Extract(start);
            var startIdx = RuleIndex.Build(startRules);
            if (goal.IsSatisfied(start, startIdx))
                return PlanResult.SuccessPlan(new List<Action>(), expanded: 0, generated: 0);

            var nodes = new List<Node>(capacity: 1024);
            var open = new MinHeap();
            var visited = new HashSet<int>();

            int h0 = _heuristic.Estimate(start, startIdx, goal);
            nodes.Add(new Node(start, startIdx, depth: 0, parentIndex: -1, actionFromParent: default));
            open.Push(0, h0);
            visited.Add(_hasher.Hash(start));

            int expanded = 0;
            int generated = 0;

            var actions = _actionGen.GeneratePrimitiveActions(agentId, boundType);
            var sw = Stopwatch.StartNew();

            while (open.Count > 0)
            {
                if (expanded >= budget.MaxExpansions)
                    break;
                if (sw.ElapsedMilliseconds >= budget.MaxTimeMs)
                    break;

                var curIdx = open.Pop();
                var cur = nodes[curIdx];
                expanded++;

                if (cur.Depth >= budget.MaxDepth)
                    continue;

                for (int i = 0; i < actions.Count; i++)
                {
                    var a = actions[i];
                    var step = sim.Step(cur.State, a);
                    var next = step.NextState;
                    var ri = step.Rules; // reuse post-step rules from simulator

                    generated++;

                    if (goal.IsSatisfied(next, ri))
                    {
                        var goalNodeIndex = nodes.Count;
                        nodes.Add(new Node(next, ri, cur.Depth + 1, curIdx, a));
                        return PlanResult.SuccessPlan(Reconstruct(nodes, goalNodeIndex), expanded, generated);
                    }

                    var h = _hasher.Hash(next);
                    if (visited.Contains(h))
                        continue;
                    visited.Add(h);

                    int heurVal = _heuristic.Estimate(next, ri, goal);
                    int fCost = cur.Depth + 1 + heurVal;

                    var nextIndex = nodes.Count;
                    nodes.Add(new Node(next, ri, cur.Depth + 1, curIdx, a));
                    open.Push(nextIndex, fCost);
                }
            }

            return PlanResult.Fail(expanded, generated);
        }

        private static List<Action> Reconstruct(List<Node> nodes, int goalIndex)
        {
            var rev = new List<Action>();
            var idx = goalIndex;

            while (idx != -1)
            {
                var n = nodes[idx];
                if (n.ParentIndex == -1) break;
                rev.Add(n.ActionFromParent);
                idx = n.ParentIndex;
            }

            rev.Reverse();
            return rev;
        }

        // Minimal binary min-heap for A* open set.
        private sealed class MinHeap
        {
            private readonly List<(int index, int priority)> _data = new(256);

            public int Count => _data.Count;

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
