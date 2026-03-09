// RGSController.cs
// The "executive loop" that makes the world solve itself.
//
// Loop (per tick):
//  1) Compile rules from current state.
//  2) Reconcile agent pool against active YOU types.
//  3) Compute shared fields.
//  4) Each active agent proposes a plan.
//  5) Execute all successful proposals sequentially.
//  6) Stop if terminal.
//
// Agents are created dynamically: any ObjectType that gains the YOU property
// gets an AgentController spawned via the AgentFactory. Agents persist in a
// pool (preserving state like config persistence) and go dormant when their
// YOU rule is broken.

using System.Collections.Generic;
using System.Text;
using BabaRGS.Core.Actions;
using BabaRGS.Core.State;
using BabaRGS.Core.Sim;
using BabaRGS.Core.Rules;
using BabaRGS.AI.Fields;
using BabaRGS.AI.GOAP;

namespace BabaRGS.AI.RGS
{
    public sealed class RGSController
    {
        public WorldState State { get; private set; }

        public bool IsTerminal { get; private set; }
        public bool IsWin { get; private set; }

        // Debug: last chosen proposal/action.
        public Proposal LastChosenProposal { get; private set; }
        public BabaRGS.Core.Actions.Action LastAction { get; private set; }

        // Exposed for debug overlay visualization.
        public IReadOnlyList<AgentController> Agents => _activeAgents;

        // How many times the agent has achieved the win condition.
        public int WinCount { get; private set; }

        private readonly WorldSimulator _sim;
        private readonly RuleExtractor _ruleExtractor;
        private readonly AgentFactory _factory;
        private readonly SentenceScanner _sentenceScanner = new();
        private readonly System.Random _rng = new();

        // Dynamic agent pool: ObjectType → cached AgentController.
        // Agents persist here even when dormant (YOU rule broken).
        private readonly Dictionary<ObjectType, AgentController> _agentPool = new();
        private readonly List<AgentController> _activeAgents = new();

        // Shared field infrastructure (computed once per tick, read by all agents).
        private readonly ObstacleMap _obstacleMap;
        private readonly ConfigurationScanner _scanner;
        private readonly SentenceOpportunityField _opportunityField;
        private readonly DynamicActionGenerator _actionGen;
        private readonly ReachabilityFilter _reachFilter;

        private int _tickCount;
        private readonly StringBuilder _logSb = new(512);

        public ObstacleMap ObstacleMap => _obstacleMap;
        public ConfigurationScanner Scanner => _scanner;
        public SentenceOpportunityField OpportunityField => _opportunityField;

        public RGSController(
            WorldState initialState, WorldSimulator sim, RuleExtractor ruleExtractor,
            AgentFactory factory,
            ObstacleMap obstacleMap, ConfigurationScanner scanner,
            SentenceOpportunityField opportunityField,
            DynamicActionGenerator actionGen, ReachabilityFilter reachFilter)
        {
            State = initialState;
            _sim = sim;
            _ruleExtractor = ruleExtractor;
            _factory = factory;
            _obstacleMap = obstacleMap;
            _scanner = scanner;
            _opportunityField = opportunityField;
            _actionGen = actionGen;
            _reachFilter = reachFilter;

            IsTerminal = false;
            IsWin = false;
            LastChosenProposal = default;
            LastAction = default;
        }

        // Advance one AI tick. Call this from Unity (Step button) or on a timer.
        public void Tick()
        {
            if (IsTerminal) return;
            _tickCount++;

            // 1) Compile rules for the current state.
            var rs = _ruleExtractor.Extract(State);
            var ri = RuleIndex.Build(rs);

            // 2) Reconcile agent pool against active YOU types.
            ReconcileAgents(ri);

            // Log tick header: rules + agents.
            LogTickHeader(rs, ri);
            // Log board state: all entity positions.
            LogBoardState();

            // 3) Compute shared fields (obstacle map + opportunity field + configuration scanner).
            _obstacleMap.Build(State, ri);
            _opportunityField.Build(State);
            var dynamicActions = _actionGen.GenerateActions(State, ri);
            var viableActions = _reachFilter.Filter(dynamicActions, State, ri);
            _scanner.Scan(State, ri, _obstacleMap, _opportunityField, viableActions);

            // 3b) Feed real spatial costs back into GOAP actions.
            _actionGen.UpdateCostsFromScanner(dynamicActions, _scanner);

            // 4) Collect proposals from all active agents.
            var proposals = new List<Proposal>(_activeAgents.Count);
            for (int i = 0; i < _activeAgents.Count; i++)
            {
                proposals.Add(_activeAgents[i].MakeProposal(State, ri, _sim, viableActions));
            }

            // 5) Execute all successful proposals sequentially.
            //    Each agent's action modifies state; the next agent sees the result.
            bool anyAction = false;
            for (int i = 0; i < proposals.Count; i++)
            {
                var p = proposals[i];
                if (!p.Plan.Success) continue;
                if (p.Plan.Actions == null || p.Plan.Actions.Count == 0) continue;

                var action = p.Plan.Actions[0];
                var step = _sim.Step(State, action);
                State = step.NextState;
                anyAction = true;

                LastAction = action;
                LastChosenProposal = p;

                UnityEngine.Debug.Log($"[RGS] Executed: Agent {p.AgentId} ({action.BoundObjectType?.ToString() ?? "?"}) → {action.Dir}");

                if (step.IsWin)
                {
                    WinCount++;
                    UnityEngine.Debug.Log($"[RGS] WIN #{WinCount} by Agent {p.AgentId} ({action.BoundObjectType?.ToString() ?? "?"})");
                    ScatterWinCondition(step.Rules);
                    return;
                }

                if (step.IsTerminal)
                {
                    IsTerminal = true;
                    IsWin = false;
                    UnityEngine.Debug.Log("[RGS] TERMINAL (loss)");
                    return;
                }
            }

            if (!anyAction)
            {
                LastAction = default;
                LastChosenProposal = default;
                UnityEngine.Debug.Log("[RGS] No agent produced an action this tick");
            }
        }

        /// <summary>
        /// Ensure an agent exists for each ObjectType with YOU.
        /// Agents are created on demand and cached; dormant agents are reused when YOU returns.
        /// </summary>
        private void ReconcileAgents(RuleIndex ri)
        {
            _activeAgents.Clear();
            foreach (var type in ri.YouTypes)
            {
                if (!_agentPool.TryGetValue(type, out var agent))
                {
                    agent = _factory.Create(type);
                    _agentPool[type] = agent;
                    UnityEngine.Debug.Log($"[RGS] Agent spawned: {type} (id={agent.AgentId})");
                }
                _activeAgents.Add(agent);
            }
        }

        private void LogTickHeader(RuleSet rs, RuleIndex ri)
        {
            _logSb.Clear();
            _logSb.Append("[RGS] Tick ").Append(_tickCount).Append(" | Rules: ");
            var rules = rs.Rules;
            for (int i = 0; i < rules.Count; i++)
            {
                if (i > 0) _logSb.Append(", ");
                _logSb.Append(rules[i].Subject).Append('=').Append(rules[i].Property);
            }
            _logSb.Append(" | Agents: [");
            for (int i = 0; i < _activeAgents.Count; i++)
            {
                if (i > 0) _logSb.Append(", ");
                _logSb.Append(_activeAgents[i].BoundObjectType);
            }
            _logSb.Append(']');
            UnityEngine.Debug.Log(_logSb.ToString());
        }

        private void LogBoardState()
        {
            _logSb.Clear();
            _logSb.Append("[RGS] Board: ");
            bool first = true;
            // Objects first.
            foreach (var e in State.Entities)
            {
                if (e.Kind != EntityKind.Object || e.ObjectType == null) continue;
                if (!first) _logSb.Append(' ');
                _logSb.Append(e.ObjectType.Value).Append('@').Append(e.Pos);
                first = false;
            }
            _logSb.Append(" | ");
            first = true;
            // Word tiles.
            foreach (var e in State.Entities)
            {
                if (e.Kind != EntityKind.WordTile) continue;
                if (!first) _logSb.Append(' ');
                _logSb.Append(e.WordType).Append('@').Append(e.Pos);
                first = false;
            }
            UnityEngine.Debug.Log(_logSb.ToString());
        }

        // On win: scatter the WIN sentence tiles and WIN objects to random empty cells.
        // Tiles shared with non-WIN sentences (e.g., a shared IS) are NOT scattered.
        private void ScatterWinCondition(RuleIndex rules)
        {
            var sentences = _sentenceScanner.Scan(State);
            var toScatter = new List<EntityId>();

            // 1a) Collect cells belonging to non-WIN sentences (protected from scatter).
            var sharedCells = new HashSet<CellCoord>();
            for (int i = 0; i < sentences.Count; i++)
            {
                var s = sentences[i];
                if (!WordMapping.TryMapProperty(s.Property, out var propType)) continue;
                if (propType == PropertyType.Win) continue;

                sharedCells.Add(s.Start);
                sharedCells.Add(s.Start.Offset(s.Dx, s.Dy));
                sharedCells.Add(s.Start.Offset(2 * s.Dx, 2 * s.Dy));
            }

            // 1b) Collect word tiles from active WIN sentences, skipping shared cells.
            for (int i = 0; i < sentences.Count; i++)
            {
                var s = sentences[i];
                if (!WordMapping.TryMapProperty(s.Property, out var propType)) continue;
                if (propType != PropertyType.Win) continue;

                var c0 = s.Start;
                var c1 = s.Start.Offset(s.Dx, s.Dy);
                var c2 = s.Start.Offset(2 * s.Dx, 2 * s.Dy);

                if (!sharedCells.Contains(c0)) AddWordTilesAt(c0, toScatter);
                if (!sharedCells.Contains(c1)) AddWordTilesAt(c1, toScatter);
                if (!sharedCells.Contains(c2)) AddWordTilesAt(c2, toScatter);
            }

            // 2) Collect WIN objects (e.g., FLAG).
            foreach (var e in State.Entities)
            {
                if (e.Kind != EntityKind.Object || e.ObjectType == null) continue;
                if (rules.HasProperty(e.ObjectType.Value, PropertyType.Win))
                    toScatter.Add(e.Id);
            }

            // 3) Find empty cells on the grid (exclude edges so tiles aren't pinned against walls).
            var emptyCells = new List<CellCoord>();
            for (int x = 1; x < State.Grid.Width - 1; x++)
            {
                for (int y = 1; y < State.Grid.Height - 1; y++)
                {
                    var c = new CellCoord(x, y);
                    if (State.GetOccupants(c).Count == 0)
                        emptyCells.Add(c);
                }
            }

            // 4) Move each entity to a random empty cell.
            foreach (var id in toScatter)
            {
                if (emptyCells.Count == 0) break;
                int idx = _rng.Next(emptyCells.Count);
                State.MoveEntity(id, emptyCells[idx]);
                emptyCells.RemoveAt(idx);
            }
        }

        private void AddWordTilesAt(CellCoord cell, List<EntityId> list)
        {
            var occ = State.GetOccupants(cell);
            for (int i = 0; i < occ.Count; i++)
            {
                if (!State.TryGetEntity(occ[i], out var e)) continue;
                if (e.Kind == EntityKind.WordTile)
                    list.Add(e.Id);
            }
        }
    }
}
