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
using BabaRGS.AI.Rewards;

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
        // Each ObjectType gets one agent; activates when YOU or US is attached.
        private readonly Dictionary<ObjectType, AgentController> _agentPool = new();
        private readonly RewardWeights _rewardWeights;
        private readonly List<AgentController> _activeAgents = new();

        // Shared field infrastructure (computed once per tick, read by all agents).
        private readonly ObstacleMap _obstacleMap;
        private readonly ConfigurationScanner _scanner;
        private readonly SentenceOpportunityField _opportunityField;
        private readonly DynamicActionGenerator _actionGen;
        private readonly ReachabilityFilter _reachFilter;

        // Reward system.
        private readonly RoundTracker _roundTracker;
        private readonly BoardEvaluator _boardEvaluator;
        private readonly OpportunityScanner _oppScanner;
        private readonly WorldConditionExtractor _condExtractor;
        private readonly GOAPPlanner _goapPlanner;
        private readonly WorldConditions _terminalGoal = WorldConditions.From(WorldFact.YouOnWinCell);

        // Phase E fields.
        private readonly WinProximityField _winProximity = new();
        private readonly SentenceThreatField _sentenceThreat = new();
        private readonly RewardDensityField _rewardDensity = new();

        private int _tickCount;
        private readonly StringBuilder _logSb = new(512);

        public System.Action OnTickCompleted;
        public int TickCount => _tickCount;

        public ObstacleMap ObstacleMap => _obstacleMap;
        public ConfigurationScanner Scanner => _scanner;
        public SentenceOpportunityField OpportunityField => _opportunityField;
        public RoundTracker RoundTracker => _roundTracker;
        public OpportunityScanner OpportunityScanner => _oppScanner;
        public WinProximityField WinProximity => _winProximity;
        public SentenceThreatField SentenceThreat => _sentenceThreat;
        public RewardDensityField RewardDensity => _rewardDensity;

        public RGSController(
            WorldState initialState, WorldSimulator sim, RuleExtractor ruleExtractor,
            AgentFactory factory,
            ObstacleMap obstacleMap, ConfigurationScanner scanner,
            SentenceOpportunityField opportunityField,
            DynamicActionGenerator actionGen, ReachabilityFilter reachFilter,
            RoundTracker roundTracker, BoardEvaluator boardEvaluator,
            OpportunityScanner oppScanner,
            WorldConditionExtractor condExtractor, GOAPPlanner goapPlanner,
            RewardWeights rewardWeights)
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
            _roundTracker = roundTracker;
            _boardEvaluator = boardEvaluator;
            _oppScanner = oppScanner;
            _condExtractor = condExtractor;
            _goapPlanner = goapPlanner;
            _rewardWeights = rewardWeights;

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
            _winProximity.Build(State, ri);
            _sentenceThreat.Build(State, ri);
            _opportunityField.Build(State);
            var dynamicActions = _actionGen.GenerateActions(State, ri);
            var viableActions = _reachFilter.Filter(dynamicActions, State, ri);
            _scanner.Scan(State, ri, _obstacleMap, _opportunityField, viableActions);

            // 3b) Feed real spatial costs back into GOAP actions.
            _actionGen.UpdateCostsFromScanner(dynamicActions, _scanner);

            // 3c) Run global GOAP to find dependency chain to WIN.
            var worldConds = _condExtractor.Extract(State, ri);
            var globalGoap = _goapPlanner.Plan(worldConds, _terminalGoal, viableActions);

            // 3d) Generate reward opportunities from GOAP chain + board state.
            _oppScanner.Scan(State, ri, globalGoap, _scanner, viableActions,
                _roundTracker, _opportunityField);

            // 3e) Build reward density field from opportunities (for fallback navigation).
            _rewardDensity.Build(State.Grid, _oppScanner.Opportunities);

            // 4) Collect proposals from all active agents.
            //    Each agent receives positions of other agents for congestion scoring.
            var proposals = new List<Proposal>(_activeAgents.Count);
            for (int i = 0; i < _activeAgents.Count; i++)
            {
                var otherPositions = new List<CellCoord>();
                for (int j = 0; j < _activeAgents.Count; j++)
                {
                    if (j == i) continue;
                    var pos = FindAgentPosition(State, _activeAgents[j]);
                    if (pos.HasValue) otherPositions.Add(pos.Value);
                }

                proposals.Add(_activeAgents[i].MakeProposal(
                    State, ri, _sim, viableActions,
                    _oppScanner.Opportunities, otherPositions, _rewardDensity));
            }

            // 5) Execute all successful proposals sequentially.
            //    Each agent's action modifies state; the next agent sees the result.
            //    Track rules to credit agents for newly formed sentences.
            bool anyAction = false;
            var currentRi = ri; // running rules baseline for reward tracking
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

                // Credit agent for any newly formed sentences.
                var stepRs = _ruleExtractor.Extract(State);
                var stepRi = RuleIndex.Build(stepRs);
                for (int r = 0; r < stepRs.Rules.Count; r++)
                {
                    var rule = stepRs.Rules[r];
                    if (!currentRi.HasProperty(rule.Subject, rule.Property))
                        _roundTracker.RecordReward(p.AgentId, _rewardWeights.SentenceFormedReward);
                }
                currentRi = stepRi;

                UnityEngine.Debug.Log($"[RGS] Executed: Agent {p.AgentId} ({action.BoundObjectType?.ToString() ?? "?"}) → {action.Dir}");

                if (step.IsWin)
                {
                    WinCount++;
                    // Credit the winning agent for touching WIN.
                    _roundTracker.RecordReward(p.AgentId, _rewardWeights.TouchWinBase);
                    UnityEngine.Debug.Log($"[RGS] WIN #{WinCount} by Agent {p.AgentId} ({action.BoundObjectType?.ToString() ?? "?"})");

                    // End round before scatter (score the board as it is now).
                    _roundTracker.EndRound(State, step.Rules, _tickCount,
                        action.BoundObjectType, p.AgentId);

                    ScatterWinCondition(step.Rules);

                    // Begin next round after scatter (new baseline).
                    var postRs = _ruleExtractor.Extract(State);
                    var postRi = RuleIndex.Build(postRs);
                    _roundTracker.BeginRound(State, postRi, _tickCount);

                    OnTickCompleted?.Invoke();
                    return;
                }

                if (step.IsTerminal)
                {
                    IsTerminal = true;
                    IsWin = false;
                    UnityEngine.Debug.Log("[RGS] TERMINAL (loss)");
                    OnTickCompleted?.Invoke();
                    return;
                }
            }

            if (!anyAction)
            {
                LastAction = default;
                LastChosenProposal = default;
                UnityEngine.Debug.Log("[RGS] No agent produced an action this tick");
            }

            OnTickCompleted?.Invoke();
        }

        /// <summary>
        /// Ensure an agent exists for each YOU/US word tile on the board.
        /// Agents are keyed by the EntityId of the property word tile (stable identity).
        /// Role is determined by the property: YOU → AgentRole.You, US → AgentRole.Us.
        /// If the same ObjectType has both YOU and US, YOU takes priority.
        /// </summary>
        private void ReconcileAgents(RuleIndex ri)
        {
            _activeAgents.Clear();
            var sentences = _sentenceScanner.Scan(State);

            // Track which ObjectTypes already have a YOU agent (YOU takes priority over US).
            var youObjTypes = new HashSet<ObjectType>();

            // First pass: collect YOU sentences.
            for (int i = 0; i < sentences.Count; i++)
            {
                var s = sentences[i];
                if (!WordMapping.TryMapProperty(s.Property, out var propType)) continue;
                if (propType != PropertyType.You) continue;
                if (WordMapping.TryMapNoun(s.Noun, out var ot)) youObjTypes.Add(ot);
            }

            // Second pass: create/update agents for both YOU and US.
            for (int i = 0; i < sentences.Count; i++)
            {
                var s = sentences[i];
                if (!WordMapping.TryMapProperty(s.Property, out var propType)) continue;
                if (propType != PropertyType.You && propType != PropertyType.Us) continue;

                // Map noun to ObjectType.
                if (!WordMapping.TryMapNoun(s.Noun, out var objType)) continue;

                // If this is US but the ObjectType already has a YOU agent, skip.
                if (propType == PropertyType.Us && youObjTypes.Contains(objType)) continue;

                var role = propType == PropertyType.You ? AgentRole.You : AgentRole.Us;

                // Find the property word tile (YOU or US) at the property position.
                var propCell = s.Start.Offset(2 * s.Dx, 2 * s.Dy);
                var expectedWordType = propType == PropertyType.You ? WordType.You : WordType.Us;
                EntityId? tileId = null;
                var occ = State.GetOccupants(propCell);
                for (int j = 0; j < occ.Count; j++)
                {
                    if (!State.TryGetEntity(occ[j], out var e)) continue;
                    if (e.Kind == EntityKind.WordTile && e.WordType == expectedWordType)
                    {
                        tileId = e.Id;
                        break;
                    }
                }

                if (!tileId.HasValue) continue;

                if (!_agentPool.TryGetValue(objType, out var agent))
                {
                    agent = _factory.Create(tileId.Value, objType, role);
                    _agentPool[objType] = agent;
                    UnityEngine.Debug.Log($"[RGS] Agent spawned: {propType}#{tileId.Value} → {objType} (id={agent.AgentId}, role={role})");
                }
                else
                {
                    agent.UpdateBinding(objType, role, tileId.Value);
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
                var a = _activeAgents[i];
                _logSb.Append(a.Role).Append(':').Append(a.BoundObjectType)
                    .Append("(tile#").Append(a.YouTileId).Append(')');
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

        private static CellCoord? FindAgentPosition(WorldState state, AgentController agent)
        {
            foreach (var e in state.Entities)
            {
                if (e.Kind == EntityKind.Object && e.ObjectType == agent.BoundObjectType)
                    return e.Pos;
            }
            return null;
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
