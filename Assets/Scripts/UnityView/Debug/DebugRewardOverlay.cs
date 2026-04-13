// DebugRewardOverlay.cs
// Debug HUD showing per-agent reward scores, round info, and table totals.
// Wire to a UI Text in the inspector. Dependencies injected by GameBootstrap.

using System.Text;
using UnityEngine;
using UnityEngine.UI;
using BabaRGS.AI.RGS;

namespace BabaRGS.UnityView.DebugUI
{
    public sealed class DebugRewardOverlay : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private Text uiText;
        [SerializeField] private RGSController rgs;

        private readonly StringBuilder _sb = new(256);

        private void Start()
        {
            if (uiText == null) Debug.LogWarning($"{nameof(DebugRewardOverlay)}: uiText not set");
            if (rgs == null) Debug.LogWarning($"{nameof(DebugRewardOverlay)}: rgs not set");
        }

        private void Update()
        {
            if (uiText == null || rgs == null) return;

            var tracker = rgs.RoundTracker;
            var agents = rgs.Agents;

            _sb.Clear();

            // Round header.
            float tableReward = tracker.GetTableReward();
            float prevTable = tracker.LastRound?.TableReward ?? 0f;
            _sb.Append("Round ").Append(tracker.RoundCount)
               .Append(" | Table: ").Append(tableReward.ToString("F1"));
            if (tracker.LastRound.HasValue)
                _sb.Append(" (prev: ").Append(prevTable.ToString("F1")).Append(')');
            _sb.Append(" | Wins: ").Append(rgs.WinCount);
            _sb.AppendLine();

            // Per-agent scores.
            for (int i = 0; i < agents.Count; i++)
            {
                var a = agents[i];
                float reward = tracker.GetAgentReward(a.AgentId);
                _sb.Append("YOU#").Append(a.YouTileId)
                   .Append(" → ").Append(a.BoundObjectType)
                   .Append(" (").Append(a.Role).Append("): ")
                   .Append(reward.ToString("F1"))
                   .AppendLine();
            }

            uiText.text = _sb.ToString();
        }
    }
}
