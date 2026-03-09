// DebugRulesOverlay.cs
// Small debug HUD that shows the currently active rules (sentences compiled into rules).
//
// This is intentionally "Unity-side": it reads Core state through the RuleExtractor and prints it.
// Wire this to a UI Text (UGUI) or TMP_Text in the inspector.

using System.Text;
using UnityEngine;
using UnityEngine.UI;
using BabaRGS.Core.Rules;
using BabaRGS.AI.RGS;

namespace BabaRGS.UnityView.DebugUI
{
    public sealed class DebugRulesOverlay : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private Text uiText;              // Assign a Unity UI Text
        [SerializeField] private RuleExtractor ruleExtractor;
        [SerializeField] private RGSController rgs;        // The running AI controller

        private readonly StringBuilder _sb = new StringBuilder(512);

        // Validate in Start() instead of Awake() because GameBootstrap injects
        // rgs/ruleExtractor during its own Awake() via reflection.
        // Start() runs after all Awake() calls are complete.
        private void Start()
        {
            if (uiText == null) Debug.LogWarning($"{nameof(DebugRulesOverlay)}: uiText not set");
            if (ruleExtractor == null) Debug.LogWarning($"{nameof(DebugRulesOverlay)}: ruleExtractor not set");
            if (rgs == null) Debug.LogWarning($"{nameof(DebugRulesOverlay)}: rgs not set");
        }

        private void Update()
        {
            if (uiText == null || ruleExtractor == null || rgs == null) return;

            // Extract rules from the *current* state.
            // (Rules can change every tick once you implement pushing word tiles.)
            var rs = ruleExtractor.Extract(rgs.State);

            _sb.Clear();
            _sb.AppendLine("Active Rules:");

            var list = rs.Rules;
            if (list.Count == 0)
            {
                _sb.AppendLine("  (none)");
            }
            else
            {
                for (int i = 0; i < list.Count; i++)
                {
                    _sb.Append("  - ");
                    _sb.AppendLine(list[i].ToString());
                }
            }

            uiText.text = _sb.ToString();
        }
    }
}
