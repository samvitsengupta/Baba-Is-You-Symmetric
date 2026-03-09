// StepControls.cs
// Simple controls for stepping the RGSController.
// Uses the new Input System package (UnityEngine.InputSystem).
//
// Controls:
// - Space: step once
// - Return: toggle auto-run
// - R: reset (placeholder)

using UnityEngine;
using UnityEngine.InputSystem;
using BabaRGS.AI.RGS;
using BabaRGS.UnityView.Data;

namespace BabaRGS.UnityView.DebugUI
{
    public sealed class StepControls : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private RGSController rgs;
        [SerializeField] private LevelLoader levelLoader;

        [Header("Controls")]
        [SerializeField] private bool autoRun = true;
        [SerializeField] private float stepsPerSecond = 4f;

        private float _accum;

        private void Start()
        {
            if (rgs == null) Debug.LogWarning($"{nameof(StepControls)}: rgs not set");
            if (levelLoader == null) Debug.LogWarning($"{nameof(StepControls)}: levelLoader not set (reset disabled)");
        }

        private void Update()
        {
            if (rgs == null) return;

            var kb = Keyboard.current;
            if (kb == null) return;

            // Manual single-step.
            if (kb.spaceKey.wasPressedThisFrame)
            {
                rgs.Tick();
                return;
            }

            // Toggle autorun.
            if (kb.enterKey.wasPressedThisFrame)
            {
                autoRun = !autoRun;
            }

            // Reset.
            if (kb.rKey.wasPressedThisFrame)
            {
                TryReset();
                return;
            }

            // Auto-run: advance at a fixed step rate.
            if (!autoRun) return;
            if (rgs.IsTerminal) return;

            if (stepsPerSecond <= 0f) return;
            _accum += Time.deltaTime;

            float dt = 1f / stepsPerSecond;

            while (_accum >= dt)
            {
                _accum -= dt;
                rgs.Tick();

                if (rgs.IsTerminal)
                    break;
            }
        }

        private void TryReset()
        {
            if (levelLoader == null)
            {
                Debug.LogWarning($"{nameof(StepControls)}: reset requested but levelLoader is null");
                return;
            }

            Debug.LogWarning($"{nameof(StepControls)}: reset needs a bootstrapper that rebuilds the RGSController.");
        }

        public void UIButton_StepOnce() => rgs?.Tick();
        public void UIButton_ToggleAutoRun() => autoRun = !autoRun;
    }
}
