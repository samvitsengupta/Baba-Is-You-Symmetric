// AgentController.cs
// Wraps "one agent's brain" for the RGS loop.
//
// Pipeline (field-based):
//  1) RGSController has already computed ObstacleMap + ConfigurationScanner.
//  2) Run GOAP to get a priority overlay (desire map).
//  3) Score scanner configs through GOAP lens + agent position.
//  4) Pick best config with persistence (prevents oscillation).
//  5) Execute: find non-placed tile, navigate to it, push toward slot.
//  6) Fallback: ReachTarget (walk to WIN) or random walk.
//  7) Return single-action Proposal to the Arbiter.

using System;
using System.Collections.Generic;
using BabaRGS.Core.State;
using BabaRGS.Core.Sim;
using BabaRGS.Core.Rules;
using BabaRGS.AI.Fields;
using BabaRGS.AI.Goals;
using BabaRGS.AI.Heuristics;
using BabaRGS.AI.Navigation;
using BabaRGS.AI.Planning;
using BabaRGS.AI.GOAP;
using BabaRGS.AI.Rewards;

using Action = BabaRGS.Core.Actions.Action;
using Direction = BabaRGS.Core.Actions.Direction;

namespace BabaRGS.AI.RGS
{
    public readonly struct Proposal
    {
        public readonly int AgentId;
        public readonly IGoal Goal;
        public readonly float UtilityScore;
        public readonly PlanResult Plan;
        public readonly SymbolicAction SymbolicAction;

        public Proposal(int agentId, IGoal goal, float utilityScore, PlanResult plan, SymbolicAction symbolicAction = null)
        {
            AgentId = agentId;
            Goal = goal;
            UtilityScore = utilityScore;
            Plan = plan;
            SymbolicAction = symbolicAction;
        }

        public override string ToString()
            => $"Proposal(agent={AgentId}, goal={Goal?.DebugName}, symbolic={SymbolicAction?.Name}, util={UtilityScore:F1}, planLen={Plan.Actions?.Count ?? 0}, ok={Plan.Success})";
    }

    public struct AgentDebugState
    {
        public SentenceConfig? ChosenConfig;
        public CellCoord? ChosenTilePos;
        public CellCoord? ApproachCell;
        public Direction? PushDir;
        public CellCoord? YouPos;
        public CellCoord? NavTarget;
    }

    public sealed class AgentController
    {
        public readonly int AgentId;
        public EntityId YouTileId { get; private set; }
        public ObjectType BoundObjectType { get; private set; }
        public AgentDebugState DebugState { get; private set; }

        private readonly IPlanner _planner;
        private readonly PlanningBudget _budget;
        private readonly WorldConditionExtractor _condExtractor;
        private readonly GOAPPlanner _goapPlanner;
        private readonly GoalMapper _goalMapper;
        private readonly NavigationController _nav;
        private readonly ConfigurationScanner _scanner;
        private readonly ObstacleMap _obstacleMap;
        private readonly SentenceOpportunityField _opportunityField;
        private readonly FieldConfig _fieldConfig;
        private readonly WorldConditions _terminalGoal;

        // Reward system (Phase C).
        public AgentRole Role { get; private set; }
        private readonly OpportunityScorer _oppScorer;
        private readonly RoundTracker _roundTracker;
        private readonly RewardWeights _rewardWeights;

        private const int LocalSearchRadius = 3;

        // Target persistence: commit to a config for several ticks.
        private SentenceConfig? _currentConfig;
        private int _targetAge;
        private float _lastPushDistToTarget = float.MaxValue;
        private float _lastNavDistToApproach = float.MaxValue;

        // Desire map: built from GOAP plan each tick.
        private readonly Dictionary<string, float> _desireMap = new();

        private readonly System.Random _rng = new();
        private readonly DistanceField _pushField = new();

        private CellCoord? _lastNavTarget;

        // Oscillation detection: position ring buffer.
        private const int OscWindowSize = 8;
        private const int OscRepeatThreshold = 3;
        private const int OscCooldownTicks = 4;
        private readonly CellCoord[] _posHistory = new CellCoord[OscWindowSize];
        private int _posHistoryIdx;
        private int _posHistoryCount;
        private int _oscCooldown;

        // Temporary storage for self-cost clearing (avoids allocation each tick).
        private readonly List<(CellCoord pos, int saved)> _selfCostBackup = new(2);

        private string LogTag => $"[Agent:{AgentId}:{BoundObjectType}]";

        public void UpdateBinding(ObjectType newType, AgentRole role, EntityId tileId)
        {
            BoundObjectType = newType;
            Role = role;
            YouTileId = tileId;
        }

        public AgentController(
            int agentId,
            EntityId youTileId,
            ObjectType boundObjectType,
            IPlanner planner,
            PlanningBudget budget,
            WorldConditionExtractor condExtractor,
            GOAPPlanner goapPlanner,
            GoalMapper goalMapper,
            NavigationController nav,
            ConfigurationScanner scanner,
            ObstacleMap obstacleMap,
            SentenceOpportunityField opportunityField,
            FieldConfig fieldConfig,
            AgentRole role,
            OpportunityScorer oppScorer,
            RoundTracker roundTracker,
            RewardWeights rewardWeights)
        {
            AgentId = agentId;
            YouTileId = youTileId;
            BoundObjectType = boundObjectType;
            _planner = planner;
            _budget = budget;
            _condExtractor = condExtractor;
            _goapPlanner = goapPlanner;
            _goalMapper = goalMapper;
            _nav = nav;
            _scanner = scanner;
            _obstacleMap = obstacleMap;
            _opportunityField = opportunityField;
            _fieldConfig = fieldConfig;
            _terminalGoal = WorldConditions.From(WorldFact.YouOnWinCell);
            Role = role;
            _oppScorer = oppScorer;
            _roundTracker = roundTracker;
            _rewardWeights = rewardWeights;
        }

        public Proposal MakeProposal(
            WorldState state, RuleIndex rules, WorldSimulator sim,
            IReadOnlyList<SymbolicAction> viableActions,
            IReadOnlyList<RewardOpportunity> opportunities = null,
            IReadOnlyList<CellCoord> otherAgentPositions = null,
            RewardDensityField rewardDensity = null)
        {
            // Clear own entity cost so agent doesn't see itself as an obstacle.
            ClearSelfCost(state, _obstacleMap.CostMap);
            try
            {
                return MakeProposalInner(state, rules, sim, viableActions, opportunities, otherAgentPositions, rewardDensity);
            }
            finally
            {
                RestoreSelfCost(_obstacleMap.CostMap);
            }
        }

        private Proposal MakeProposalInner(
            WorldState state, RuleIndex rules, WorldSimulator sim,
            IReadOnlyList<SymbolicAction> viableActions,
            IReadOnlyList<RewardOpportunity> opportunities,
            IReadOnlyList<CellCoord> otherAgentPositions,
            RewardDensityField rewardDensity)
        {
            // 1) Find the YOU entity position.
            CellCoord? youPos = FindYouPosition(state, rules);
            if (youPos == null)
            {
                UnityEngine.Debug.Log($"{LogTag} No YOU position found — skipping");
                return new Proposal(AgentId, null, -999f, PlanResult.Fail(0, 0));
            }

            // 1b) Oscillation detection: record position and check for cycling.
            _posHistory[_posHistoryIdx] = youPos.Value;
            _posHistoryIdx = (_posHistoryIdx + 1) % OscWindowSize;
            _posHistoryCount = Math.Min(_posHistoryCount + 1, OscWindowSize);

            if (_posHistoryCount >= OscWindowSize)
            {
                int repeatCount = 0;
                for (int i = 0; i < OscWindowSize; i++)
                    if (_posHistory[i].X == youPos.Value.X && _posHistory[i].Y == youPos.Value.Y)
                        repeatCount++;

                if (repeatCount >= OscRepeatThreshold)
                {
                    UnityEngine.Debug.Log($"{LogTag} Oscillation detected at {youPos.Value} ({repeatCount}/{OscWindowSize} repeats) — cooldown {OscCooldownTicks} ticks");
                    _oscCooldown = OscCooldownTicks;
                    ResetPersistence();
                    _posHistoryCount = 0;
                }
            }

            if (_oscCooldown > 0)
            {
                _oscCooldown--;
                var randomMove = GetFallbackMove(state, youPos.Value, rewardDensity);
                if (randomMove != null)
                {
                    UnityEngine.Debug.Log($"{LogTag} Oscillation cooldown ({_oscCooldown} remaining) — fallback move {randomMove.Value.Dir}");
                    return new Proposal(AgentId, null, -500f,
                        PlanResult.SuccessPlan(new List<Action> { randomMove.Value }, 0, 0));
                }
            }

            // 2) Build desire map from opportunities (or legacy GOAP fallback).
            GOAPResult goapResult = default;
            if (opportunities != null && opportunities.Count > 0 && _oppScorer != null)
            {
                var scored = _oppScorer.ScoreAll(
                    opportunities, Role, youPos.Value, BoundObjectType,
                    _rewardWeights, _fieldConfig.BoardDiagonal, _roundTracker,
                    otherAgentPositions);

                // 2b) Dispatch on top-scored opportunity type.
                if (scored.Count > 0)
                {
                    var top = scored[0];
                    switch (top.opp.Type)
                    {
                        case RewardType.TouchWin:
                        {
                            _lastNavTarget = null;
                            var winMove = TryReachTarget(state, rules, sim, youPos.Value, goapResult, top.opp.TargetCell);
                            if (winMove != null)
                            {
                                UnityEngine.Debug.Log($"{LogTag} pos={youPos.Value} | TouchWin (r={top.opp.DynamicReward:F0}) → win={_lastNavTarget} | action={winMove.Value.Dir}");
                                DebugState = new AgentDebugState { YouPos = youPos, NavTarget = _lastNavTarget };
                                var winPlan = PlanResult.SuccessPlan(
                                    new List<Action> { winMove.Value }, expanded: 0, generated: 0);
                                return new Proposal(AgentId, null, top.opp.DynamicReward, winPlan);
                            }
                            break; // Fall through to config scoring.
                        }

                        case RewardType.PreserveSentence:
                        {
                            var preserveAction = ExecutePreserve(state, youPos.Value, top.opp);
                            _roundTracker.RecordReward(AgentId, _rewardWeights.PreservationBase);
                            if (preserveAction == null)
                            {
                                // Idle: guard position reached.
                                DebugState = new AgentDebugState { YouPos = youPos, NavTarget = top.opp.TargetCell };
                                UnityEngine.Debug.Log($"{LogTag} Preserve({top.opp.NounWord} IS {top.opp.PropWord}) → IDLE (guarding)");
                                return new Proposal(AgentId, null, top.score,
                                    PlanResult.SuccessPlan(new List<Action>(), 0, 0));
                            }
                            UnityEngine.Debug.Log($"{LogTag} Preserve({top.opp.NounWord} IS {top.opp.PropWord}) → {preserveAction.Value.Dir}");
                            DebugState = new AgentDebugState { YouPos = youPos, NavTarget = top.opp.TargetCell };
                            return new Proposal(AgentId, null, top.score,
                                PlanResult.SuccessPlan(new List<Action> { preserveAction.Value }, 0, 0));
                        }

                        case RewardType.BlockWinApproach:
                        {
                            var blockAction = ExecuteBlockWin(state, youPos.Value, top.opp);
                            if (blockAction == null)
                            {
                                DebugState = new AgentDebugState { YouPos = youPos, NavTarget = top.opp.TargetCell };
                                UnityEngine.Debug.Log($"{LogTag} BlockWin @ {top.opp.TargetCell} → IDLE (blocking)");
                                return new Proposal(AgentId, null, top.score,
                                    PlanResult.SuccessPlan(new List<Action>(), 0, 0));
                            }
                            UnityEngine.Debug.Log($"{LogTag} BlockWin @ {top.opp.TargetCell} → {blockAction.Value.Dir}");
                            DebugState = new AgentDebugState { YouPos = youPos, NavTarget = top.opp.TargetCell };
                            return new Proposal(AgentId, null, top.score,
                                PlanResult.SuccessPlan(new List<Action> { blockAction.Value }, 0, 0));
                        }

                        case RewardType.BreakWinSentence:
                        {
                            var breakAction = ExecuteBreakSentence(state, youPos.Value, top.opp);
                            if (breakAction != null)
                            {
                                UnityEngine.Debug.Log($"{LogTag} BreakWin({top.opp.NounWord} IS {top.opp.PropWord}) → {breakAction.Value.Dir}");
                                DebugState = new AgentDebugState { YouPos = youPos, NavTarget = top.opp.TargetCell };
                                return new Proposal(AgentId, null, top.score,
                                    PlanResult.SuccessPlan(new List<Action> { breakAction.Value }, 0, 0));
                            }
                            break; // Fall through to config scoring.
                        }
                    }
                }

                BuildDesireMapFromOpportunities(scored);
            }
            else
            {
                // Legacy: per-agent GOAP.
                var worldConds = _condExtractor.Extract(state, rules);
                goapResult = _goapPlanner.Plan(worldConds, _terminalGoal, viableActions);
                BuildDesireMap(goapResult);
            }

            // 3) Score scanner configs through GOAP lens.
            var scoredConfigs = ScoreConfigs(youPos.Value, rules);

            if (scoredConfigs.Count == 0)
            {
                // No configs — try ReachTarget or random walk.
                _lastNavTarget = null;
                var fallback = TryReachTarget(state, rules, sim, youPos.Value, goapResult);
                if (fallback != null)
                {
                    UnityEngine.Debug.Log($"{LogTag} pos={youPos.Value} | No configs — fallback ReachTarget → win={_lastNavTarget} | action={fallback.Value.Dir}");
                    DebugState = new AgentDebugState { YouPos = youPos, NavTarget = _lastNavTarget };
                    var fbPlan = PlanResult.SuccessPlan(
                        new List<Action> { fallback.Value }, expanded: 0, generated: 0);
                    return new Proposal(AgentId, null, 0f, fbPlan);
                }

                var randomMove = GetFallbackMove(state, youPos.Value, rewardDensity);
                if (randomMove == null)
                {
                    UnityEngine.Debug.Log($"{LogTag} pos={youPos.Value} | No configs, no fallback — stuck");
                    return new Proposal(AgentId, null, -999f, PlanResult.Fail(0, 0));
                }
                UnityEngine.Debug.Log($"{LogTag} pos={youPos.Value} | No configs — fallback density/random | action={randomMove.Value.Dir}");
                var idlePlan = PlanResult.SuccessPlan(
                    new List<Action> { randomMove.Value }, expanded: 0, generated: 0);
                return new Proposal(AgentId, null, -500f, idlePlan);
            }

            // 4) Pick config with persistence.
            var prevConfig = _currentConfig;
            var (config, score) = PickConfigWithPersistence(scoredConfigs);

            // Log config switch if it changed.
            if (prevConfig.HasValue &&
                (prevConfig.Value.NounWord != config.NounWord ||
                 prevConfig.Value.PropWord != config.PropWord ||
                 prevConfig.Value.IsHorizontal != config.IsHorizontal))
            {
                UnityEngine.Debug.Log($"{LogTag} Config switched: was {prevConfig.Value.NounWord} IS {prevConfig.Value.PropWord} ({(prevConfig.Value.IsHorizontal ? "H" : "V")}), now {config.NounWord} IS {config.PropWord} ({(config.IsHorizontal ? "H" : "V")})");
            }

            // 5) Execute: push tiles toward their slots.
            var dbg = new AgentDebugState { YouPos = youPos, ChosenConfig = config };
            Action? move = ExecuteConfig(state, rules, config, youPos.Value, ref dbg);

            if (move == null)
            {
                // Config execution failed — try ReachTarget or random walk.
                ResetPersistence();
                _lastNavTarget = null;
                move = TryReachTarget(state, rules, sim, youPos.Value, goapResult);
                dbg.NavTarget = _lastNavTarget;
                if (move == null)
                    move = GetFallbackMove(state, youPos.Value, rewardDensity);
                if (move == null)
                {
                    UnityEngine.Debug.Log($"{LogTag} pos={youPos.Value} | config={config.NounWord} IS {config.PropWord} — exec failed, no fallback — stuck");
                    DebugState = dbg;
                    return new Proposal(AgentId, null, -999f, PlanResult.Fail(0, 0));
                }

                UnityEngine.Debug.Log($"{LogTag} pos={youPos.Value} | config={config.NounWord} IS {config.PropWord} — exec failed | fallback={(_lastNavTarget != null ? $"ReachTarget→{_lastNavTarget}" : "density/random")} | action={move.Value.Dir}");
                DebugState = dbg;
                var fallbackPlan = PlanResult.SuccessPlan(
                    new List<Action> { move.Value }, expanded: 0, generated: 0);
                return new Proposal(AgentId, null, score, fallbackPlan);
            }

            // Log the full decision chain.
            var tileInfo = dbg.ChosenTilePos != null
                ? $"tile={dbg.ChosenTilePos.Value}→slot={dbg.ChosenConfig?.GetSlot(0).Cell}" : "";
            var approachInfo = dbg.ApproachCell != null
                ? $" approach={dbg.ApproachCell.Value}" : "";
            var pushInfo = dbg.PushDir != null
                ? $" pushDir={dbg.PushDir.Value}" : "";
            UnityEngine.Debug.Log(
                $"{LogTag} pos={youPos.Value} | config={config.NounWord} IS {config.PropWord} ({(config.IsHorizontal ? "H" : "V")}) score={score:F1} spatial={config.SpatialCost:F1} complete={config.CompletionStage:F2}" +
                (tileInfo.Length > 0 ? $" | {tileInfo}{approachInfo}{pushInfo}" : "") +
                $" | action={move.Value.Dir}");

            DebugState = dbg;

            var singleActionPlan = PlanResult.SuccessPlan(
                new List<Action> { move.Value }, expanded: 0, generated: 0);
            return new Proposal(AgentId, null, score, singleActionPlan);
        }

        // ---- Config scoring ----

        private void BuildDesireMap(GOAPResult goapResult)
        {
            _desireMap.Clear();
            if (!goapResult.Success || goapResult.Actions.Count == 0) return;

            for (int i = 0; i < goapResult.Actions.Count; i++)
            {
                var action = goapResult.Actions[i];
                if (action.GoalMapping != GoalMappingKey.FormSentence) continue;

                float urgency = _fieldConfig.PlanStepBaseUrgency
                    * MathF.Pow(_fieldConfig.PlanStepDecay, i);
                _desireMap[action.Name] = urgency;
            }
        }

        private void BuildDesireMapFromOpportunities(
            IReadOnlyList<(RewardOpportunity opp, float score)> scored)
        {
            _desireMap.Clear();
            for (int i = 0; i < scored.Count; i++)
            {
                var (opp, score) = scored[i];
                if (opp.Type != RewardType.FormSentence && opp.Type != RewardType.ReviveAgent)
                    continue;
                if (score <= 0f) continue;

                // Map to the same key format that ScoreConfigs expects.
                string key = $"FormSentence_{opp.NounWord}_{opp.PropWord}";
                if (!_desireMap.ContainsKey(key))
                    _desireMap[key] = score;
            }
        }

        private List<(SentenceConfig config, float score)> ScoreConfigs(CellCoord agentPos, RuleIndex rules)
        {
            var result = new List<(SentenceConfig config, float score)>();
            var configs = _scanner.Configs;
            float diag = Math.Max(_fieldConfig.BoardDiagonal, 1f);

            for (int i = 0; i < configs.Count; i++)
            {
                var c = configs[i];

                // Skip configs for sentences that are already active rules.
                if (WordMapping.TryMapNoun(c.NounWord, out var objType) &&
                    WordMapping.TryMapProperty(c.PropWord, out var propType) &&
                    rules.HasProperty(objType, propType))
                {
                    continue;
                }

                // GOAP utility for this sentence.
                string key = $"FormSentence_{c.NounWord}_{c.PropWord}";
                float goapUtility = _desireMap.TryGetValue(key, out var u) ? u : _fieldConfig.FallbackUrgency;

                // Agent distance to nearest non-placed tile.
                float agentDist = float.MaxValue;
                for (int s = 0; s < 3; s++)
                {
                    var slot = c.GetSlot(s);
                    if (slot.AlreadyPlaced) continue;
                    int d = Math.Abs(agentPos.X - slot.TilePos.X)
                          + Math.Abs(agentPos.Y - slot.TilePos.Y);
                    if (d < agentDist) agentDist = d;
                }
                if (agentDist >= float.MaxValue) agentDist = 0f;

                float score = goapUtility
                    - c.SpatialCost * _fieldConfig.W_SpatialCost
                    + c.CompletionStage * _fieldConfig.W_Completion
                    - c.AvailabilityCost * _fieldConfig.W_Availability
                    + c.LaneBonus * _fieldConfig.W_LaneBonus
                    - (agentDist / diag) * _fieldConfig.W_AgentDistance
                    + c.FormationOpportunity * _fieldConfig.W_Opportunity;

                result.Add((c, score));
            }

            result.Sort((a, b) => b.score.CompareTo(a.score));
            return result;
        }

        // ---- Config persistence ----

        private (SentenceConfig config, float score) PickConfigWithPersistence(
            List<(SentenceConfig config, float score)> scoredConfigs)
        {
            float bestScore = float.NegativeInfinity;
            int bestIdx = 0;
            for (int i = 0; i < scoredConfigs.Count; i++)
            {
                float s = scoredConfigs[i].score
                    + (float)_rng.NextDouble() * _fieldConfig.ScoringNoise;
                if (s > bestScore)
                {
                    bestScore = s;
                    bestIdx = i;
                }
            }
            var best = scoredConfigs[bestIdx];

            if (_currentConfig.HasValue && _targetAge < _fieldConfig.TargetMaxAge)
            {
                var cur = _currentConfig.Value;
                float curScore = float.NegativeInfinity;
                bool found = false;
                for (int i = 0; i < scoredConfigs.Count; i++)
                {
                    var c = scoredConfigs[i].config;
                    if (c.NounWord == cur.NounWord && c.PropWord == cur.PropWord &&
                        c.IsHorizontal == cur.IsHorizontal &&
                        c.NounSlot.Cell == cur.NounSlot.Cell)
                    {
                        curScore = scoredConfigs[i].score;
                        found = true;
                        _targetAge++;

                        if (bestScore <= curScore * _fieldConfig.SwitchThreshold)
                        {
                            _currentConfig = scoredConfigs[i].config;
                            return (scoredConfigs[i].config, curScore);
                        }
                        break;
                    }
                }

                if (!found)
                    ResetPersistence();
            }

            _currentConfig = best.config;
            _targetAge = 0;
            _lastPushDistToTarget = float.MaxValue;
            _lastNavDistToApproach = float.MaxValue;
            return best;
        }

        private void ResetPersistence()
        {
            _currentConfig = null;
            _targetAge = 0;
            _lastPushDistToTarget = float.MaxValue;
            _lastNavDistToApproach = float.MaxValue;
        }

        // ---- Config execution ----

        private Action? ExecuteConfig(
            WorldState state, RuleIndex rules, SentenceConfig config, CellCoord youPos,
            ref AgentDebugState dbg)
        {
            // Build Dijkstra from agent to get obstacle-aware distances to each tile.
            var costMap = _obstacleMap.CostMap;
            _pushField.BuildWeighted(state.Grid, new[] { youPos }, costMap);

            var pending = new List<(FormationSlot slot, int index, int agentDist)>();
            for (int i = 0; i < 3; i++)
            {
                var slot = config.GetSlot(i);
                if (slot.AlreadyPlaced) continue;
                int d = _pushField.Get(slot.TilePos, state.Grid);
                pending.Add((slot, i, d));
            }

            if (pending.Count == 0) return null;

            pending.Sort((a, b) => a.agentDist.CompareTo(b.agentDist));

            // Displacement: check if any config slot is occupied by a wrong tile.
            // If so, displace it perpendicular to the config axis before proceeding.
            for (int pi = 0; pi < pending.Count; pi++)
            {
                var slot = pending[pi].slot;
                var occupants = state.GetOccupants(slot.Cell);
                for (int oi = 0; oi < occupants.Count; oi++)
                {
                    var occId = occupants[oi];
                    if (occId == slot.TileId) continue; // correct tile — skip
                    if (IsOwnEntity(state, occId)) continue; // agent itself — skip

                    // Wrong tile at this slot. Find its target (if it's a config tile).
                    if (!state.TryGetEntity(occId, out var occEntity)) continue;
                    var displacePos = occEntity.Pos;

                    // If the occupant is another pending config tile, use its target slot
                    // so displacement makes progress toward its goal.
                    CellCoord tileTarget = displacePos; // default: no preference
                    for (int j = 0; j < pending.Count; j++)
                    {
                        if (pending[j].slot.TileId == occId)
                        {
                            tileTarget = pending[j].slot.Cell;
                            break;
                        }
                    }

                    var displaceAction = TryDisplace(state, config, youPos, displacePos, tileTarget, ref dbg);
                    if (displaceAction != null) return displaceAction;
                }
            }

            var target = pending[0].slot;
            var tilePos = target.TilePos;
            var targetSlot = target.Cell;

            // Progress-based commitment extension.
            float curDist = Math.Abs(tilePos.X - targetSlot.X)
                          + Math.Abs(tilePos.Y - targetSlot.Y);
            if (curDist < _lastPushDistToTarget)
                _targetAge = Math.Max(0, _targetAge - 2);
            _lastPushDistToTarget = curDist;

            var (approachCell, pushDir) = ComputeApproach(tilePos, targetSlot, state, youPos);

            dbg.ChosenTilePos = tilePos;
            dbg.ApproachCell = approachCell;
            dbg.PushDir = pushDir;

            int dist = Math.Abs(youPos.X - approachCell.X)
                     + Math.Abs(youPos.Y - approachCell.Y);

            if (dist < _lastNavDistToApproach)
                _targetAge = Math.Max(0, _targetAge - 2);
            _lastNavDistToApproach = dist;

            bool pushBlocked = !IsPushPathClear(state, tilePos, pushDir);

            if (pushBlocked)
            {
                int ddx = pushDir == Direction.Right ? 1 : pushDir == Direction.Left ? -1 : 0;
                int ddy = pushDir == Direction.Up ? 1 : pushDir == Direction.Down ? -1 : 0;
                var blockerCell = tilePos.Offset(ddx, ddy);

                if (blockerCell == youPos && state.GetOccupants(blockerCell).Count <= 1)
                {
                    // Agent will vacate — not a real blocker.
                }
                else
                {
                    UnityEngine.Debug.Log($"{LogTag} Push blocked at {tilePos} {pushDir} — resolving");
                    return ResolveBlockedPush(state, youPos, tilePos, targetSlot, pushDir, ref dbg);
                }
            }

            if (dist == 0)
                return new Action(AgentId, pushDir, BoundObjectType);

            return NavigateAvoidingTile(state, youPos, approachCell, tilePos);
        }

        // ---- Displacement ----

        /// <summary>
        /// Displace a tile at displacePos perpendicular to the config axis.
        /// Picks direction closest to tile's target slot. No hard IsPushPathClear
        /// filter — just requires in bounds and not impassable.
        /// </summary>
        private Action? TryDisplace(
            WorldState state, SentenceConfig config, CellCoord youPos,
            CellCoord displacePos, CellCoord tileTarget, ref AgentDebugState dbg)
        {
            Direction[] dirs = config.IsHorizontal
                ? new[] { Direction.Up, Direction.Down }
                : new[] { Direction.Right, Direction.Left };

            Direction bestDir = default;
            CellCoord bestApproach = default;
            int bestScore = int.MaxValue;
            bool found = false;

            foreach (var dir in dirs)
            {
                int ddx = dir == Direction.Right ? 1 : dir == Direction.Left ? -1 : 0;
                int ddy = dir == Direction.Up ? 1 : dir == Direction.Down ? -1 : 0;

                var pushDest = displacePos.Offset(ddx, ddy);
                if (!state.Grid.InBounds(pushDest)) continue;

                // Hard reject: STOP / impassable
                if (_obstacleMap.CostMap[pushDest.X, pushDest.Y] >= DistanceField.INF) continue;

                var approach = displacePos.Offset(-ddx, -ddy);
                if (!state.Grid.InBounds(approach)) continue;

                // Score: distance to target + approach cell cost (penalize occupied approach).
                int dist = Math.Abs(pushDest.X - tileTarget.X)
                         + Math.Abs(pushDest.Y - tileTarget.Y);
                int approachCost = _obstacleMap.CostMap[approach.X, approach.Y];
                int score = dist * 1000 + approachCost; // primary: target dist, tiebreak: approach cost

                if (score < bestScore)
                {
                    bestScore = score;
                    bestDir = dir;
                    bestApproach = approach;
                    found = true;
                }
            }

            if (!found) return null;

            dbg.ChosenTilePos = displacePos;
            dbg.ApproachCell = bestApproach;
            dbg.PushDir = bestDir;

            UnityEngine.Debug.Log($"{LogTag} Displacing {displacePos} push={bestDir} approach={bestApproach}");

            int navDist = Math.Abs(youPos.X - bestApproach.X)
                        + Math.Abs(youPos.Y - bestApproach.Y);
            if (navDist == 0)
                return new Action(AgentId, bestDir, BoundObjectType);

            return NavigateAvoidingTile(state, youPos, bestApproach, displacePos);
        }

        // ---- ComputeApproach ----

        private (CellCoord approachCell, Direction pushDir) ComputeApproach(
            CellCoord tilePos, CellCoord target, WorldState state, CellCoord agentPos)
        {
            if (tilePos == target)
                return (tilePos, Direction.Right);

            // Build weighted distance field from the target slot.
            var costMap = _obstacleMap.CostMap;
            _pushField.BuildWeighted(state.Grid, new[] { target }, costMap);

            // Correct tile's Dijkstra distance: subtract excess cost of the tile's own cell.
            // The tile will move away from this cell, so its cost shouldn't count against it.
            int tileCost = costMap[tilePos.X, tilePos.Y];
            int tileExcess = tileCost > 1 ? tileCost - 1 : 0;
            int tileDist = _pushField.Get(tilePos, state.Grid) - tileExcess;

            // Try all 4 neighbors. Only consider directions where both the
            // push destination AND the approach cell (opposite side) are in bounds.
            int bestDist = int.MaxValue;
            CellCoord bestNext = default;
            bool found = false;

            for (int i = 0; i < 4; i++)
            {
                int ox = i == 0 ? 1 : i == 1 ? -1 : 0;
                int oy = i == 2 ? 1 : i == 3 ? -1 : 0;
                var neighbor = tilePos.Offset(ox, oy);
                if (!state.Grid.InBounds(neighbor)) continue;
                var approach = tilePos.Offset(-ox, -oy);
                if (!state.Grid.InBounds(approach)) continue;
                int d = _pushField.Get(neighbor, state.Grid);
                if (d < bestDist) { bestDist = d; bestNext = neighbor; found = true; }
            }

            if (!found || bestDist >= tileDist)
                return FallbackDirectApproach(tilePos, target, state, agentPos);

            // Derive push direction from best neighbor delta.
            int ddx = bestNext.X - tilePos.X;
            int ddy = bestNext.Y - tilePos.Y;

            Direction pushDir;
            if      (ddx ==  1) pushDir = Direction.Right;
            else if (ddx == -1) pushDir = Direction.Left;
            else if (ddy ==  1) pushDir = Direction.Up;
            else                pushDir = Direction.Down;

            var approachCell = tilePos.Offset(-ddx, -ddy);

            // If agent is already adjacent and pushing from there follows the gradient, prefer that.
            if (IsAdjacentTo(agentPos, tilePos))
            {
                int adx = tilePos.X - agentPos.X;
                int ady = tilePos.Y - agentPos.Y;
                Direction agentPushDir;
                if      (adx ==  1) agentPushDir = Direction.Right;
                else if (adx == -1) agentPushDir = Direction.Left;
                else if (ady ==  1) agentPushDir = Direction.Up;
                else                agentPushDir = Direction.Down;

                var pushDest = tilePos.Offset(adx, ady);
                if (state.Grid.InBounds(pushDest) &&
                    _pushField.Get(pushDest, state.Grid) < tileDist &&
                    IsPushPathClear(state, tilePos, agentPushDir))
                {
                    return (agentPos, agentPushDir);
                }
            }

            return (approachCell, pushDir);
        }

        private static (CellCoord approachCell, Direction pushDir) FallbackDirectApproach(
            CellCoord tilePos, CellCoord target, WorldState state, CellCoord agentPos)
        {
            int dx = target.X - tilePos.X;
            int dy = target.Y - tilePos.Y;

            if (dx == 0 && dy == 0)
                return (tilePos, Direction.Right);

            (CellCoord cell, Direction dir)? xOption = null;
            (CellCoord cell, Direction dir)? yOption = null;

            if (dx != 0)
            {
                var dir = dx > 0 ? Direction.Right : Direction.Left;
                var cell = tilePos.Offset(dx > 0 ? -1 : 1, 0);
                if (state.Grid.InBounds(cell))
                    xOption = (cell, dir);
            }

            if (dy != 0)
            {
                var dir = dy > 0 ? Direction.Up : Direction.Down;
                var cell = tilePos.Offset(0, dy > 0 ? -1 : 1);
                if (state.Grid.InBounds(cell))
                    yOption = (cell, dir);
            }

            bool agentOnX = (agentPos.Y == tilePos.Y) && Math.Abs(agentPos.X - tilePos.X) == 1;
            bool agentOnY = (agentPos.X == tilePos.X) && Math.Abs(agentPos.Y - tilePos.Y) == 1;

            if (agentOnX && xOption.HasValue && IsPushPathClear(state, tilePos, xOption.Value.dir))
                return xOption.Value;
            if (agentOnY && yOption.HasValue && IsPushPathClear(state, tilePos, yOption.Value.dir))
                return yOption.Value;

            var primary = Math.Abs(dx) >= Math.Abs(dy) ? xOption : yOption;
            var secondary = Math.Abs(dx) >= Math.Abs(dy) ? yOption : xOption;

            bool pClear = primary.HasValue && IsPushPathClear(state, tilePos, primary.Value.dir);
            bool sClear = secondary.HasValue && IsPushPathClear(state, tilePos, secondary.Value.dir);

            if (pClear) return primary.Value;
            if (sClear) return secondary.Value;
            if (primary.HasValue) return primary.Value;
            if (secondary.HasValue) return secondary.Value;

            return (tilePos, Direction.Right);
        }

        private static bool IsAdjacentTo(CellCoord a, CellCoord b)
            => (Math.Abs(a.X - b.X) + Math.Abs(a.Y - b.Y)) == 1;

        private static bool IsPushPathClear(WorldState state, CellCoord tilePos, Direction pushDir)
        {
            int ddx = pushDir == Direction.Right ? 1 : pushDir == Direction.Left ? -1 : 0;
            int ddy = pushDir == Direction.Up ? 1 : pushDir == Direction.Down ? -1 : 0;

            var ahead = tilePos.Offset(ddx, ddy);
            if (!state.Grid.InBounds(ahead)) return false;
            return state.GetOccupants(ahead).Count == 0;
        }

        // ---- Blocked-push resolution (cost-aware) ----

        /// <summary>
        /// Evaluates ALL options for resolving a blocked push (clear blocker + dodge/alternate)
        /// and picks the lowest-cost approach using the obstacle cost map.
        /// </summary>
        private Action? ResolveBlockedPush(
            WorldState state, CellCoord youPos,
            CellCoord tilePos, CellCoord targetSlot, Direction mainPushDir,
            ref AgentDebugState dbg)
        {
            int ddx = mainPushDir == Direction.Right ? 1 : mainPushDir == Direction.Left ? -1 : 0;
            int ddy = mainPushDir == Direction.Up ? 1 : mainPushDir == Direction.Down ? -1 : 0;
            var blockerCell = tilePos.Offset(ddx, ddy);
            var costMap = _obstacleMap.CostMap;

            CellCoord bestApproach = default;
            Direction bestDir = default;
            int bestCost = int.MaxValue;

            // --- Blocker-clear candidates (push blocker perpendicular) ---
            // Prefer pushing blocker toward low-opportunity zones (away from word tiles).
            Direction[] perpDirs = (mainPushDir == Direction.Left || mainPushDir == Direction.Right)
                ? new[] { Direction.Up, Direction.Down }
                : new[] { Direction.Left, Direction.Right };

            foreach (var clearDir in perpDirs)
            {
                int cdx = clearDir == Direction.Right ? 1 : clearDir == Direction.Left ? -1 : 0;
                int cdy = clearDir == Direction.Up ? 1 : clearDir == Direction.Down ? -1 : 0;
                var approach = blockerCell.Offset(-cdx, -cdy);
                var pushDest = blockerCell.Offset(cdx, cdy);

                if (!state.Grid.InBounds(approach)) continue;
                if (!IsPushPathClear(state, blockerCell, clearDir)) continue;

                int cost = EvalApproachCost(youPos, approach, costMap);

                // Displacement bonus: prefer pushing blocker away from word tiles.
                if (state.Grid.InBounds(pushDest))
                {
                    int oppDist = _opportunityField.GetCombinedDist(pushDest, state.Grid);
                    if (oppDist < DistanceField.INF)
                        cost -= oppDist; // Higher oppDist = farther from tiles = better displacement.
                }

                if (cost < bestCost)
                {
                    bestCost = cost;
                    bestApproach = approach;
                    bestDir = clearDir;
                }
            }

            // --- Alternate/dodge candidates (push tile in different direction) ---
            var alt = ComputeAlternateApproach(tilePos, targetSlot, mainPushDir, state);
            if (alt.HasValue)
            {
                int cost = EvalApproachCost(youPos, alt.Value.approachCell, costMap);
                if (cost < bestCost)
                {
                    bestCost = cost;
                    bestApproach = alt.Value.approachCell;
                    bestDir = alt.Value.pushDir;
                }
            }

            if (bestCost >= int.MaxValue) return null;

            dbg.ApproachCell = bestApproach;
            dbg.PushDir = bestDir;

            int dist = Math.Abs(youPos.X - bestApproach.X)
                     + Math.Abs(youPos.Y - bestApproach.Y);
            if (dist == 0)
                return new Action(AgentId, bestDir, BoundObjectType);

            return _nav.GetMoveTowardWeighted(state, youPos, bestApproach, AgentId, costMap, BoundObjectType);
        }

        /// <summary>
        /// Cost-aware approach evaluation: Manhattan distance + cell traversal cost.
        /// High-cost cells (sentence tiles) are penalized. Impassable cells return MaxValue.
        /// </summary>
        private static int EvalApproachCost(CellCoord agentPos, CellCoord approach, int[,] costMap)
        {
            int cellCost = costMap[approach.X, approach.Y];
            if (cellCost >= DistanceField.INF) return int.MaxValue;
            int manhattan = Math.Abs(agentPos.X - approach.X)
                          + Math.Abs(agentPos.Y - approach.Y);
            return manhattan + cellCost;
        }

        private static (CellCoord approachCell, Direction pushDir)? ComputeAlternateApproach(
            CellCoord tilePos, CellCoord target, Direction currentDir, WorldState state)
        {
            int dx = target.X - tilePos.X;
            int dy = target.Y - tilePos.Y;

            Direction altDir;
            CellCoord altApproach;

            if (currentDir == Direction.Left || currentDir == Direction.Right)
            {
                if (dy != 0)
                {
                    altDir = dy > 0 ? Direction.Up : Direction.Down;
                    altApproach = tilePos.Offset(0, dy > 0 ? -1 : 1);
                }
                else
                {
                    // Same row, horizontal push blocked — dodge vertically.
                    var dodge = PickDodgeDirection(state, tilePos, Direction.Up, Direction.Down);
                    if (dodge == null) return null;
                    altDir = dodge.Value;
                    altApproach = tilePos.Offset(0, altDir == Direction.Up ? -1 : 1);
                }
            }
            else
            {
                if (dx != 0)
                {
                    altDir = dx > 0 ? Direction.Right : Direction.Left;
                    altApproach = tilePos.Offset(dx > 0 ? -1 : 1, 0);
                }
                else
                {
                    // Same column, vertical push blocked — dodge sideways.
                    var dodge = PickDodgeDirection(state, tilePos, Direction.Left, Direction.Right);
                    if (dodge == null) return null;
                    altDir = dodge.Value;
                    altApproach = tilePos.Offset(altDir == Direction.Right ? -1 : 1, 0);
                }
            }

            if (!state.Grid.InBounds(altApproach)) return null;
            if (!IsPushPathClear(state, tilePos, altDir)) return null;
            return (altApproach, altDir);
        }

        /// <summary>Pick a dodge direction (perpendicular escape) preferring more open space.</summary>
        private static Direction? PickDodgeDirection(
            WorldState state, CellCoord tilePos, Direction a, Direction b)
        {
            bool aClear = CanDodge(state, tilePos, a);
            bool bClear = CanDodge(state, tilePos, b);

            if (!aClear && !bClear) return null;
            if (aClear && !bClear) return a;
            if (!aClear && bClear) return b;

            // Both clear — prefer direction with more room (farther from edge).
            int aRoom = RoomInDirection(state.Grid, tilePos, a);
            int bRoom = RoomInDirection(state.Grid, tilePos, b);
            return aRoom >= bRoom ? a : b;
        }

        private static bool CanDodge(WorldState state, CellCoord tilePos, Direction dir)
        {
            int ddx = dir == Direction.Right ? 1 : dir == Direction.Left ? -1 : 0;
            int ddy = dir == Direction.Up ? 1 : dir == Direction.Down ? -1 : 0;
            var dest = tilePos.Offset(ddx, ddy);
            return state.Grid.InBounds(dest) && IsPushPathClear(state, tilePos, dir);
        }

        private static int RoomInDirection(GridConfig grid, CellCoord pos, Direction dir)
        {
            return dir switch
            {
                Direction.Left => pos.X,
                Direction.Right => grid.Width - 1 - pos.X,
                Direction.Down => pos.Y,
                Direction.Up => grid.Height - 1 - pos.Y,
                _ => 0
            };
        }

        // ---- ReachTarget fallback ----

        private Action? TryReachTarget(
            WorldState state, RuleIndex rules, WorldSimulator sim,
            CellCoord youPos, GOAPResult goapResult, CellCoord? overrideTarget = null)
        {
            CellCoord winPos;
            if (overrideTarget.HasValue)
            {
                winPos = overrideTarget.Value;
            }
            else
            {
                bool hasWin = false;
                winPos = default;
                foreach (var e in state.Entities)
                {
                    if (e.Kind != EntityKind.Object || e.ObjectType == null) continue;
                    if (rules.HasProperty(e.ObjectType.Value, PropertyType.Win))
                    {
                        hasWin = true;
                        winPos = e.Pos;
                        break;
                    }
                }
                if (!hasWin) return null;
            }

            _lastNavTarget = winPos;
            int dist = Math.Abs(youPos.X - winPos.X) + Math.Abs(youPos.Y - winPos.Y);

            if (dist <= LocalSearchRadius)
            {
                SymbolicAction reachAction = null;
                if (goapResult.Success)
                {
                    for (int i = 0; i < goapResult.Actions.Count; i++)
                    {
                        if (goapResult.Actions[i].GoalMapping == GoalMappingKey.ReachWin)
                        { reachAction = goapResult.Actions[i]; break; }
                    }
                }

                if (reachAction != null)
                {
                    var goal = _goalMapper.Map(reachAction);
                    var plan = _planner.Plan(state, goal, _budget, sim, AgentId, BoundObjectType);
                    if (plan.Success && plan.Actions.Count > 0)
                        return plan.Actions[0];
                }
            }

            return _nav.GetMoveTowardWeighted(state, youPos, winPos, AgentId, _obstacleMap.CostMap, BoundObjectType);
        }

        // ---- Navigation helpers ----

        /// <summary>
        /// Navigate to navTarget while treating avoidTile as impassable.
        /// Falls back to normal nav if no path exists with the tile blocked.
        /// </summary>
        private Action? NavigateAvoidingTile(WorldState state, CellCoord agentPos,
            CellCoord navTarget, CellCoord avoidTile)
        {
            var costMap = _obstacleMap.CostMap;
            int saved = costMap[avoidTile.X, avoidTile.Y];
            costMap[avoidTile.X, avoidTile.Y] = DistanceField.INF;
            var action = _nav.GetMoveTowardWeighted(state, agentPos, navTarget, AgentId, costMap, BoundObjectType);
            costMap[avoidTile.X, avoidTile.Y] = saved;
            if (action == null)
                action = _nav.GetMoveTowardWeighted(state, agentPos, navTarget, AgentId, _obstacleMap.CostMap, BoundObjectType);
            return action;
        }

        // ---- Opportunity execution methods ----

        /// <summary>
        /// Guard a sentence by standing near its IS tile. Returns null when in guard position (idle).
        /// </summary>
        private Action? ExecutePreserve(WorldState state, CellCoord youPos, RewardOpportunity opp)
        {
            var target = opp.TargetCell;
            int dist = Math.Abs(youPos.X - target.X) + Math.Abs(youPos.Y - target.Y);
            if (dist <= 1) return null; // Guard position reached — idle.
            return _nav.GetMoveTowardWeighted(state, youPos, target, AgentId, _obstacleMap.CostMap, BoundObjectType);
        }

        /// <summary>
        /// Body-block a WIN object by standing adjacent to it. Never onto it (triggers win).
        /// Returns null when in blocking position (idle).
        /// </summary>
        private Action? ExecuteBlockWin(WorldState state, CellCoord youPos, RewardOpportunity opp)
        {
            var winCell = opp.TargetCell;
            int dist = Math.Abs(youPos.X - winCell.X) + Math.Abs(youPos.Y - winCell.Y);
            if (dist <= 1) return null; // Adjacent or on WIN — idle (blocking position).

            // Navigate to the adjacent cell closest to the agent.
            CellCoord bestAdj = winCell;
            int bestAdjDist = int.MaxValue;
            for (int i = 0; i < 4; i++)
            {
                int ox = i == 0 ? 1 : i == 1 ? -1 : 0;
                int oy = i == 2 ? 1 : i == 3 ? -1 : 0;
                var adj = winCell.Offset(ox, oy);
                if (!state.Grid.InBounds(adj)) continue;
                int d = Math.Abs(youPos.X - adj.X) + Math.Abs(youPos.Y - adj.Y);
                if (d < bestAdjDist) { bestAdjDist = d; bestAdj = adj; }
            }
            return _nav.GetMoveTowardWeighted(state, youPos, bestAdj, AgentId, _obstacleMap.CostMap, BoundObjectType);
        }

        /// <summary>
        /// Break a WIN sentence by pushing its IS tile perpendicular to the sentence axis.
        /// </summary>
        private Action? ExecuteBreakSentence(WorldState state, CellCoord youPos, RewardOpportunity opp)
        {
            var isCell = opp.TargetCell;
            int sentDx = opp.SentenceDx;
            int sentDy = opp.SentenceDy;

            // Perpendicular directions to the sentence axis.
            Direction[] perpDirs = sentDx != 0
                ? new[] { Direction.Up, Direction.Down }
                : new[] { Direction.Left, Direction.Right };

            Direction bestPushDir = perpDirs[0];
            CellCoord bestApproach = default;
            int bestCost = int.MaxValue;
            bool found = false;

            foreach (var dir in perpDirs)
            {
                int ddx = dir == Direction.Right ? 1 : dir == Direction.Left ? -1 : 0;
                int ddy = dir == Direction.Up ? 1 : dir == Direction.Down ? -1 : 0;

                var pushDest = isCell.Offset(ddx, ddy);
                if (!state.Grid.InBounds(pushDest)) continue;
                if (_obstacleMap.CostMap[pushDest.X, pushDest.Y] >= DistanceField.INF) continue;

                var approach = isCell.Offset(-ddx, -ddy);
                if (!state.Grid.InBounds(approach)) continue;

                int cost = EvalApproachCost(youPos, approach, _obstacleMap.CostMap);
                if (state.GetOccupants(pushDest).Count > 0) cost += 1000;

                if (cost < bestCost)
                {
                    bestCost = cost;
                    bestPushDir = dir;
                    bestApproach = approach;
                    found = true;
                }
            }

            if (!found) return null;

            int dist = Math.Abs(youPos.X - bestApproach.X)
                     + Math.Abs(youPos.Y - bestApproach.Y);
            if (dist == 0)
                return new Action(AgentId, bestPushDir, BoundObjectType);

            return NavigateAvoidingTile(state, youPos, bestApproach, isCell);
        }

        // ---- Helpers ----

        private void ClearSelfCost(WorldState state, int[,] costMap)
        {
            _selfCostBackup.Clear();
            foreach (var e in state.Entities)
            {
                if (e.Kind != EntityKind.Object || e.ObjectType == null) continue;
                if (e.ObjectType.Value != BoundObjectType) continue;
                _selfCostBackup.Add((e.Pos, costMap[e.Pos.X, e.Pos.Y]));
                costMap[e.Pos.X, e.Pos.Y] = 1;
            }
        }

        private void RestoreSelfCost(int[,] costMap)
        {
            for (int i = 0; i < _selfCostBackup.Count; i++)
            {
                var (pos, saved) = _selfCostBackup[i];
                costMap[pos.X, pos.Y] = saved;
            }
        }

        private CellCoord? FindYouPosition(WorldState state, RuleIndex rules)
        {
            var prop = Role == AgentRole.Us ? PropertyType.Us : PropertyType.You;
            if (!rules.HasProperty(BoundObjectType, prop))
                return null;
            foreach (var e in state.Entities)
            {
                if (e.Kind != EntityKind.Object || e.ObjectType == null) continue;
                if (e.ObjectType.Value == BoundObjectType)
                    return e.Pos;
            }
            return null;
        }

        private bool IsOwnEntity(WorldState state, EntityId id)
        {
            if (!state.TryGetEntity(id, out var e)) return false;
            return e.Kind == EntityKind.Object
                && e.ObjectType.HasValue
                && e.ObjectType.Value == BoundObjectType;
        }

        /// <summary>
        /// Navigate toward reward-dense areas. Falls back to random walk
        /// if density field is unavailable or has no gradient.
        /// </summary>
        private Action? GetFallbackMove(WorldState state, CellCoord youPos, RewardDensityField rewardDensity)
        {
            // Try density-guided navigation first.
            if (rewardDensity != null)
            {
                var best = rewardDensity.BestNeighbor(youPos, state.Grid);
                if (best.HasValue)
                {
                    int dx = best.Value.X - youPos.X;
                    int dy = best.Value.Y - youPos.Y;
                    var dir = dx > 0 ? Direction.Right : dx < 0 ? Direction.Left
                            : dy > 0 ? Direction.Up : Direction.Down;
                    UnityEngine.Debug.Log($"{LogTag} Density-guided move toward ({best.Value.X},{best.Value.Y})");
                    return new Action(AgentId, dir, BoundObjectType);
                }
            }

            // Final fallback: random walk.
            var dirs = new[] { Direction.Up, Direction.Down, Direction.Left, Direction.Right };
            for (int i = dirs.Length - 1; i > 0; i--)
            {
                int j = _rng.Next(i + 1);
                (dirs[i], dirs[j]) = (dirs[j], dirs[i]);
            }

            foreach (var dir in dirs)
            {
                int ddx = dir == Direction.Right ? 1 : dir == Direction.Left ? -1 : 0;
                int ddy = dir == Direction.Up ? 1 : dir == Direction.Down ? -1 : 0;
                var target = youPos.Offset(ddx, ddy);
                if (state.Grid.InBounds(target))
                    return new Action(AgentId, dir, BoundObjectType);
            }
            return null;
        }

    }
}
