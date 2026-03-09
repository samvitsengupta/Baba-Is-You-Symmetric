// GameBootstrap.cs
// Composition root: builds Core simulator, GOAP AI, and wires UnityView components at runtime.

using System;
using System.Reflection;
using UnityEngine;

using BabaRGS.Core.Actions;
using BabaRGS.Core.Rules;
using BabaRGS.Core.Sim;
using BabaRGS.Core.State;

using BabaRGS.AI.Fields;
using BabaRGS.AI.GOAP;
using BabaRGS.AI.Heuristics;
using BabaRGS.AI.Navigation;
using BabaRGS.AI.Planning;
using BabaRGS.AI.RGS;

using BabaRGS.UnityView.CharacterBuilder;
using BabaRGS.UnityView.DebugUI;
using BabaRGS.UnityView.Rendering;

namespace BabaRGS.UnityView.Data
{
    public sealed class GameBootstrap : MonoBehaviour
    {
        [Header("Level + View")]
        [SerializeField] private LevelLoader levelLoader;
        [SerializeField] private GridRenderer gridRenderer;
        [SerializeField] private WorldViewSync worldViewSync;

        [Header("Character Builder (optional)")]
        [SerializeField] private CustomCharacterRegistry characterRegistry;
        [SerializeField] private CharacterBuilderUI characterBuilderUI;

        [Header("Debug / Controls (optional)")]
        [SerializeField] private DebugRulesOverlay debugRulesOverlay;
        [SerializeField] private DebugAIOverlay debugAIOverlay;
        [SerializeField] private StepControls stepControls;

        [Header("Planning (local A* budget)")]
        [SerializeField] private int maxExpansions = 500;
        [SerializeField] private int maxDepth = 8;
        [SerializeField] private int maxTimeMs = 200;

        [Header("Field Config (tweak AI weights here)")]
        [SerializeField] private FieldConfig fieldConfig = FieldConfig.Default();

        public RGSController Rgs { get; private set; }
        public RuleExtractor RuleExtractor { get; private set; }

        private void Awake()
        {
            if (levelLoader == null)
                throw new InvalidOperationException($"{nameof(GameBootstrap)}: levelLoader is not set");

            // ---- Build initial Core state ----
            WorldState initial = levelLoader.BuildInitialState();

            if (gridRenderer != null)
            {
                gridRenderer.Width = initial.Grid.Width;
                gridRenderer.Height = initial.Grid.Height;
            }

            // ---- Core services ----
            var ruleExtractor = new RuleExtractor();
            RuleExtractor = ruleExtractor;
            var movement = new MovementResolver();
            var terminal = new TerminalEvaluator();
            var cloner = new StateCloner();
            var sim = new WorldSimulator(ruleExtractor, movement, terminal, cloner);
            var hasher = new StateHasher();
            var actionGen = new ActionGenerator();

            // ---- GOAP services ----
            var condExtractor = new WorldConditionExtractor();
            var goapPlanner = new GOAPPlanner();
            var goalMapper = new GoalMapper();
            var dynamicActionGen = new DynamicActionGenerator();
            var reachFilter = new ReachabilityFilter();

            // ---- AI services ----
            var heuristic = new Heuristic();
            var planner = new BFSPlanner(hasher, actionGen, ruleExtractor, heuristic);
            var budget = new PlanningBudget(maxExpansions, maxDepth, maxTimeMs);
            var nav = new NavigationController();

            // ---- Field infrastructure (shared, agent-independent) ----
            var obstacleMap = new ObstacleMap(fieldConfig);
            var opportunityField = new SentenceOpportunityField();
            fieldConfig.BoardDiagonal = Mathf.Sqrt(
                initial.Grid.Width * initial.Grid.Width +
                initial.Grid.Height * initial.Grid.Height);
            var scanner = new ConfigurationScanner(fieldConfig);

            // ---- Agent factory (creates agents on demand when ObjectTypes gain YOU) ----
            var factory = new AgentFactory(
                planner, budget, condExtractor, goapPlanner, goalMapper,
                nav, scanner, obstacleMap, opportunityField, fieldConfig);

            // ---- RGS controller ----
            Rgs = new RGSController(
                initial, sim, ruleExtractor, factory,
                obstacleMap, scanner, opportunityField, dynamicActionGen, reachFilter);

            // ---- Wire UnityView components (private [SerializeField] fields) ----
            if (worldViewSync != null)
            {
                SetPrivateField(worldViewSync, "rgs", Rgs);
                if (characterRegistry != null)
                    SetPrivateField(worldViewSync, "characterRegistry", characterRegistry);
            }

            if (characterBuilderUI != null)
                characterBuilderUI.SetReferences(this, characterRegistry, gridRenderer);

            if (debugRulesOverlay != null)
            {
                SetPrivateField(debugRulesOverlay, "rgs", Rgs);
                SetPrivateField(debugRulesOverlay, "ruleExtractor", ruleExtractor);
            }

            if (debugAIOverlay != null)
            {
                SetPrivateField(debugAIOverlay, "rgs", Rgs);
                debugAIOverlay.InjectDiagnostics(condExtractor, ruleExtractor);
            }

            if (stepControls != null)
                SetPrivateField(stepControls, "rgs", Rgs);

            if (levelLoader != null)
                levelLoader.SetRuntimeState(Rgs.State);
        }

        private static void SetPrivateField(object obj, string fieldName, object value)
        {
            if (obj == null) return;

            var t = obj.GetType();
            var f = t.GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic);
            if (f == null)
                throw new MissingFieldException(t.FullName, fieldName);

            f.SetValue(obj, value);
        }
    }
}
