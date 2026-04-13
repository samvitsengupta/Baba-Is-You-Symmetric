// RoundTracker.cs
// Tracks per-round reward accumulation and round-over-round comparison.
// Phase A: lifecycle hooks only (rewards recorded in later phases).

using System.Collections.Generic;
using BabaRGS.Core.Rules;
using BabaRGS.Core.State;
using UnityEngine;

namespace BabaRGS.AI.Rewards
{
    public readonly struct RoundRecord
    {
        public readonly int RoundNumber;
        public readonly int TicksElapsed;
        public readonly float StartBoardScore;
        public readonly float EndBoardScore;
        public readonly float TableReward;
        public readonly IReadOnlyDictionary<int, float> AgentRewards;
        public readonly ObjectType? WinnerType;
        public readonly int WinnerAgentId;

        public RoundRecord(
            int roundNumber, int ticksElapsed,
            float startBoardScore, float endBoardScore,
            float tableReward, Dictionary<int, float> agentRewards,
            ObjectType? winnerType, int winnerAgentId)
        {
            RoundNumber = roundNumber;
            TicksElapsed = ticksElapsed;
            StartBoardScore = startBoardScore;
            EndBoardScore = endBoardScore;
            TableReward = tableReward;
            AgentRewards = agentRewards;
            WinnerType = winnerType;
            WinnerAgentId = winnerAgentId;
        }
    }

    public sealed class RoundTracker
    {
        private readonly BoardEvaluator _evaluator;

        private int _roundCount;
        private int _roundStartTick;
        private float _roundStartScore;
        private readonly Dictionary<int, float> _currentRewards = new();

        public RoundRecord? LastRound { get; private set; }
        public int RoundCount => _roundCount;

        public RoundTracker(BoardEvaluator evaluator)
        {
            _evaluator = evaluator;
        }

        public void BeginRound(WorldState state, RuleIndex rules, int tickCount)
        {
            _roundCount++;
            _roundStartTick = tickCount;
            _roundStartScore = _evaluator.Evaluate(state, rules);
            _currentRewards.Clear();

            Debug.Log($"[RoundTracker] Round {_roundCount} started | Board score: {_roundStartScore:F1}");
        }

        public void EndRound(WorldState state, RuleIndex rules, int tickCount,
                             ObjectType? winnerType, int winnerAgentId)
        {
            float endScore = _evaluator.Evaluate(state, rules);
            float tableReward = GetTableReward();

            var record = new RoundRecord(
                _roundCount, tickCount - _roundStartTick,
                _roundStartScore, endScore,
                tableReward, new Dictionary<int, float>(_currentRewards),
                winnerType, winnerAgentId);

            LastRound = record;

            Debug.Log($"[RoundTracker] Round {_roundCount} ended | " +
                      $"Ticks: {record.TicksElapsed} | " +
                      $"Board: {_roundStartScore:F1} → {endScore:F1} | " +
                      $"Table reward: {tableReward:F1} | " +
                      $"Winner: {winnerType?.ToString() ?? "none"} (agent {winnerAgentId})");
        }

        public void RecordReward(int agentId, float reward)
        {
            if (!_currentRewards.TryGetValue(agentId, out float current))
                current = 0f;
            _currentRewards[agentId] = current + reward;
        }

        public float GetAgentReward(int agentId)
        {
            return _currentRewards.TryGetValue(agentId, out float r) ? r : 0f;
        }

        public float GetTableReward()
        {
            float total = 0f;
            foreach (var kv in _currentRewards)
                total += kv.Value;
            return total;
        }

        /// <summary>
        /// Returns true if the current round's table reward is below
        /// the previous round's table reward × threshold.
        /// Always false on round 1 (no previous data).
        /// </summary>
        public bool IsTableBelowTarget(float threshold)
        {
            if (!LastRound.HasValue) return false;
            return GetTableReward() < LastRound.Value.TableReward * threshold;
        }
    }
}
