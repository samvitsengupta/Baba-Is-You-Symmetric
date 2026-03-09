// WorldSimulator.cs
// Implements the deterministic "step function":
//    (state, action) -> nextState
//
// This file is the *core* of your game's logic loop.
// Everything (planner, UI, debug, etc.) must treat this as the single source of truth.

using BabaRGS.Core.Actions;
using BabaRGS.Core.State;
using BabaRGS.Core.Rules;

namespace BabaRGS.Core.Sim
{
    public readonly struct StepResult
    {
        public readonly WorldState NextState;
        public readonly bool IsTerminal;
        public readonly bool IsWin;
        public readonly RuleIndex Rules; // post-step rules, avoids redundant re-extraction

        public StepResult(WorldState nextState, bool isTerminal, bool isWin, RuleIndex rules)
        {
            NextState = nextState;
            IsTerminal = isTerminal;
            IsWin = isWin;
            Rules = rules;
        }
    }

    public sealed class WorldSimulator
    {
        private readonly RuleExtractor _ruleExtractor;
        private readonly MovementResolver _movement;
        private readonly TerminalEvaluator _terminal;
        private readonly StateCloner _cloner;

        public WorldSimulator(RuleExtractor ruleExtractor, MovementResolver movement, TerminalEvaluator terminal, StateCloner cloner)
        {
            _ruleExtractor = ruleExtractor;
            _movement = movement;
            _terminal = terminal;
            _cloner = cloner;
        }

        // Step does not mutate the input state; it returns a new state (clone + applied action).
        public StepResult Step(WorldState state, Action action)
        {
            // 1) Clone the state so planning can simulate futures without touching the real world.
            var next = _cloner.Clone(state);

            // 2) Compile rules from word tiles in the *cloned* state.
            //    In Level 1: only "BABA IS YOU" will be active; "FLAG IS WIN" scattered => inactive.
            var ruleSet = _ruleExtractor.Extract(next);
            var ruleIndex = RuleIndex.Build(ruleSet);

            // 3) Apply movement based on current rules.
            //    In Level 1: only YOU matters (which objects are controllable).
            _movement.Apply(next, action, ruleIndex);

            // 4) Re-compile rules after movement.
            //    (In Baba, pushing word tiles can change rules mid-step. Level 1 doesn't push,
            //     but keeping this pattern makes later iterations straightforward.)
            ruleSet = _ruleExtractor.Extract(next);
            ruleIndex = RuleIndex.Build(ruleSet);

            // 5) Check terminal conditions (win / loss).
            //    In Level 1: win if any YOU overlaps any WIN.
            var win = _terminal.IsWin(next, ruleIndex);
            if (win)
                return new StepResult(next, isTerminal: true, isWin: true, ruleIndex);

            // For Level 1 we don't implement "loss" conditions yet.
            return new StepResult(next, isTerminal: false, isWin: false, ruleIndex);
        }
    }
}
