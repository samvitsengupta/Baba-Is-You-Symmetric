// DebugAIOverlay.cs
// Debug HUD + spatial Gizmo visualization for the field-based AI system.
//
// Text HUD: world conditions, GOAP state, chosen config info.
// Gizmos: field map (cost map), formation slots, tile→slot lines, approach cell, nav target.

using System.Text;
using UnityEngine;
using UnityEngine.UI;
#if UNITY_EDITOR
using UnityEditor;
#endif
using BabaRGS.AI.RGS;
using BabaRGS.AI.GOAP;
using BabaRGS.AI.Fields;
using BabaRGS.AI.Heuristics;
using BabaRGS.Core.Rules;
using BabaRGS.Core.Actions;
using BabaRGS.UnityView.Rendering;

namespace BabaRGS.UnityView.DebugUI
{
    public sealed class DebugAIOverlay : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private Text uiText;
        [SerializeField] private RGSController rgs;
        [SerializeField] private GridRenderer gridRenderer;

        [Header("Gizmo Settings")]
        [SerializeField] private bool drawGizmos = true;
        [SerializeField] private bool drawFieldMap = true;
#if UNITY_EDITOR
        [SerializeField] private bool drawCostNumbers = true;
#endif

        private WorldConditionExtractor _condExtractor;
        private RuleExtractor _ruleExtractor;

        private readonly StringBuilder _sb = new StringBuilder(2048);

        public void InjectDiagnostics(WorldConditionExtractor condExtractor, RuleExtractor ruleExtractor)
        {
            _condExtractor = condExtractor;
            _ruleExtractor = ruleExtractor;
        }

        private void Start()
        {
            if (uiText == null) Debug.LogWarning($"{nameof(DebugAIOverlay)}: uiText not set");
            if (rgs == null) Debug.LogWarning($"{nameof(DebugAIOverlay)}: rgs not set");
        }

        private void Update()
        {
            if (uiText == null || rgs == null) return;

            _sb.Clear();
            _sb.AppendLine("AI Debug:");

            _sb.Append("  Terminal: ").Append(rgs.IsTerminal).AppendLine();
            _sb.Append("  Win: ").Append(rgs.IsWin).AppendLine();

            AppendWorldConditions();
            _sb.AppendLine();

            _sb.Append("  Last Action: ").Append(rgs.LastAction.ToString()).AppendLine();

            var p = rgs.LastChosenProposal;
            if (p.Goal == null && p.SymbolicAction == null)
            {
                _sb.AppendLine("  Last Proposal: (none)");
            }
            else
            {
                _sb.Append("  Agent: ").Append(p.AgentId).AppendLine();
                _sb.Append("  GOAP Action: ").Append(p.SymbolicAction?.Name ?? "(none)").AppendLine();
                _sb.Append("  Goal: ").Append(p.Goal?.DebugName ?? "(config)").AppendLine();
                _sb.Append("  Utility: ").Append(p.UtilityScore.ToString("0.###")).AppendLine();
            }

            // Config debug info from all active agents.
            if (rgs.Agents != null && rgs.Agents.Count > 0)
            {
                _sb.Append("  Scanner configs: ").Append(rgs.Scanner?.Configs?.Count ?? 0).AppendLine();

                for (int a = 0; a < rgs.Agents.Count; a++)
                {
                    var agent = rgs.Agents[a];
                    var dbg = agent.DebugState;
                    _sb.AppendLine();
                    _sb.Append("  --- Agent ").Append(agent.AgentId)
                       .Append(" (").Append(agent.BoundObjectType).Append(") ---").AppendLine();

                    if (dbg.ChosenConfig != null)
                    {
                        var cfg = dbg.ChosenConfig.Value;
                        _sb.Append("  Chosen: ").Append(cfg.NounWord)
                           .Append(" IS ").Append(cfg.PropWord)
                           .Append(cfg.IsHorizontal ? " (H)" : " (V)").AppendLine();
                        _sb.Append("  Spatial: ").Append(cfg.SpatialCost.ToString("F1"))
                           .Append(" Complete: ").Append(cfg.CompletionStage.ToString("F2"))
                           .Append(" Avail: ").Append(cfg.AvailabilityCost.ToString("F0")).AppendLine();
                    }

                    if (dbg.ChosenTilePos != null)
                        _sb.Append("  Tile: ").Append(dbg.ChosenTilePos.Value).AppendLine();
                    if (dbg.ApproachCell != null)
                        _sb.Append("  Approach: ").Append(dbg.ApproachCell.Value).AppendLine();
                    if (dbg.PushDir != null)
                        _sb.Append("  PushDir: ").Append(dbg.PushDir.Value).AppendLine();
                    if (dbg.NavTarget != null)
                        _sb.Append("  NavTarget: ").Append(dbg.NavTarget.Value).AppendLine();
                }
            }

            uiText.text = _sb.ToString();
        }

        private void OnDrawGizmos()
        {
            if (!drawGizmos || rgs == null || gridRenderer == null) return;

            // Draw field map (cost map overlay).
            if (drawFieldMap)
                DrawFieldMap();

            if (rgs.Agents == null || rgs.Agents.Count == 0) return;
            float cs = gridRenderer.CellSize;

            // Per-agent gizmo colors (cycle through palette).
            Color[] agentColors = {
                Color.magenta,
                Color.green,
                new Color(0f, 0.7f, 1f),
                Color.yellow
            };

            for (int a = 0; a < rgs.Agents.Count; a++)
            {
                var dbg = rgs.Agents[a].DebugState;
                var agentColor = agentColors[a % agentColors.Length];

                // Draw formation slots for the chosen config.
                if (dbg.ChosenConfig != null)
                {
                    var cfg = dbg.ChosenConfig.Value;
                    DrawSlot(cfg.NounSlot, new Color(0f, 0.7f, 1f, 0.6f), cs);
                    DrawSlot(cfg.VerbSlot, new Color(1f, 1f, 0f, 0.6f), cs);
                    DrawSlot(cfg.PropSlot, new Color(1f, 0.6f, 0f, 0.6f), cs);

                    DrawTileToSlot(cfg.NounSlot, Color.cyan, cs);
                    DrawTileToSlot(cfg.VerbSlot, Color.cyan, cs);
                    DrawTileToSlot(cfg.PropSlot, Color.cyan, cs);
                }

                // Draw approach cell.
                if (dbg.ApproachCell != null)
                {
                    var approachWorld = gridRenderer.CellToWorldCenter(dbg.ApproachCell.Value.X, dbg.ApproachCell.Value.Y);
                    Gizmos.color = new Color(0f, 1f, 0.5f, 0.8f);
                    Gizmos.DrawWireCube(approachWorld, new Vector3(cs * 0.7f, cs * 0.7f, 0f));

                    if (dbg.PushDir != null && dbg.ChosenTilePos != null)
                    {
                        var tileWorld = gridRenderer.CellToWorldCenter(dbg.ChosenTilePos.Value.X, dbg.ChosenTilePos.Value.Y);
                        Gizmos.color = Color.yellow;
                        Gizmos.DrawLine(approachWorld, tileWorld);
                    }
                }

                // Draw YOU position (per-agent color).
                if (dbg.YouPos != null)
                {
                    var youWorld = gridRenderer.CellToWorldCenter(dbg.YouPos.Value.X, dbg.YouPos.Value.Y);
                    Gizmos.color = agentColor;
                    Gizmos.DrawWireSphere(youWorld, cs * 0.35f);

                    if (dbg.ApproachCell != null)
                    {
                        var approachWorld = gridRenderer.CellToWorldCenter(dbg.ApproachCell.Value.X, dbg.ApproachCell.Value.Y);
                        Gizmos.color = new Color(agentColor.r, agentColor.g, agentColor.b, 0.4f);
                        Gizmos.DrawLine(youWorld, approachWorld);
                    }
                }

                // Draw nav target.
                if (dbg.NavTarget != null)
                {
                    var targetWorld = gridRenderer.CellToWorldCenter(dbg.NavTarget.Value.X, dbg.NavTarget.Value.Y);
                    Gizmos.color = new Color(0f, 1f, 0f, 0.9f);
                    float d = cs * 0.4f;
                    Gizmos.DrawLine(targetWorld + Vector3.up * d, targetWorld + Vector3.right * d);
                    Gizmos.DrawLine(targetWorld + Vector3.right * d, targetWorld + Vector3.down * d);
                    Gizmos.DrawLine(targetWorld + Vector3.down * d, targetWorld + Vector3.left * d);
                    Gizmos.DrawLine(targetWorld + Vector3.left * d, targetWorld + Vector3.up * d);

                    if (dbg.YouPos != null)
                    {
                        var youWorld = gridRenderer.CellToWorldCenter(dbg.YouPos.Value.X, dbg.YouPos.Value.Y);
                        Gizmos.color = new Color(0f, 1f, 0f, 0.3f);
                        Gizmos.DrawLine(youWorld, targetWorld);
                    }
                }
            }
        }

        // Draw cost map as colored cell overlays.
        private void DrawFieldMap()
        {
            var obstacleMap = rgs.ObstacleMap;
            if (obstacleMap == null) return;
            var costMap = obstacleMap.CostMap;
            if (costMap == null) return;

            var state = rgs.State;
            if (state == null) return;

            int w = state.Grid.Width, h = state.Grid.Height;
            float cs = gridRenderer.CellSize;

            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    int cost = costMap[x, y];
                    if (cost <= 1) continue; // Skip free cells.

                    Gizmos.color = CostToColor(cost);
                    var pos = gridRenderer.CellToWorldCenter(x, y);
                    Gizmos.DrawCube(pos, new Vector3(cs * 0.9f, cs * 0.9f, 0f));

#if UNITY_EDITOR
                    if (drawCostNumbers)
                    {
                        var style = new GUIStyle();
                        style.normal.textColor = cost >= 100 ? Color.white : Color.black;
                        style.fontSize = 10;
                        style.alignment = TextAnchor.MiddleCenter;
                        string label = cost >= DistanceField.INF ? "INF" : cost.ToString();
                        Handles.Label(pos, label, style);
                    }
#endif
                }
            }
        }

        private static Color CostToColor(int cost)
        {
            if (cost >= DistanceField.INF) return new Color(0f, 0f, 0f, 0.7f);       // Blocked: black
            if (cost >= 500)               return new Color(0.6f, 0f, 0f, 0.6f);      // YOU sentence: dark red
            if (cost >= 100)               return new Color(1f, 0.2f, 0.2f, 0.5f);    // WIN sentence: red
            if (cost >= 20)                return new Color(1f, 0.5f, 0f, 0.4f);       // Other sentence: orange
            if (cost >= 10)                return new Color(0.4f, 0.6f, 1f, 0.3f);     // Edge: light blue
            return new Color(1f, 1f, 0f, 0.3f);                                        // Pushable: yellow
        }

        private void DrawSlot(FormationSlot slot, Color color, float cs)
        {
            var pos = gridRenderer.CellToWorldCenter(slot.Cell.X, slot.Cell.Y);
            float markerSize = cs * 0.4f;
            Gizmos.color = color;
            Gizmos.DrawCube(pos, new Vector3(markerSize, markerSize, 0f));

            if (slot.AlreadyPlaced)
            {
                Gizmos.color = Color.white;
                Gizmos.DrawWireCube(pos, new Vector3(cs * 0.5f, cs * 0.5f, 0f));
            }
        }

        private void DrawTileToSlot(FormationSlot slot, Color color, float cs)
        {
            if (slot.AlreadyPlaced) return;
            var tileWorld = gridRenderer.CellToWorldCenter(slot.TilePos.X, slot.TilePos.Y);
            var slotWorld = gridRenderer.CellToWorldCenter(slot.Cell.X, slot.Cell.Y);
            Gizmos.color = color;
            Gizmos.DrawLine(tileWorld, slotWorld);
            Gizmos.DrawWireSphere(tileWorld, cs * 0.2f);
        }

        private void AppendWorldConditions()
        {
            if (_condExtractor == null || _ruleExtractor == null) return;

            var state = rgs.State;
            if (state == null) return;

            var rs = _ruleExtractor.Extract(state);
            var ri = RuleIndex.Build(rs);
            var wc = _condExtractor.Extract(state, ri);

            _sb.AppendLine("  --- World Facts ---");
            AppendFact(wc, WorldFact.HasYou, "HasYou");
            AppendFact(wc, WorldFact.HasWin, "HasWin");
            AppendFact(wc, WorldFact.YouOnWinCell, "YouOnWinCell");
            AppendFact(wc, WorldFact.CanFormYouSentence, "CanFormYouSentence");
            AppendFact(wc, WorldFact.CanFormWinSentence, "CanFormWinSentence");
        }

        private void AppendFact(WorldConditions wc, WorldFact fact, string label)
        {
            _sb.Append("  ").Append(wc.Has(fact) ? "[x] " : "[ ] ").AppendLine(label);
        }
    }
}
