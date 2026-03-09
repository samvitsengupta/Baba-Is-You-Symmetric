

# BabaRGS – Project Handoff Document

## 1. Project Overview

This project implements a **self-solving Baba Is You–style system** in Unity using a modular architecture.

The core design principle is:

> The Unity scene is purely a view.
> The Core simulation is the single source of truth.
> The AI solves the world by repeatedly planning and executing one action at a time (Reflexive Goal Search – RGS).

The system is intentionally built to support:

* Modular rule extraction
* Dynamic rule changes (word tiles form sentences)
* Deterministic simulation
* Planning over simulator transitions
* Multi-agent arbitration
* Expandable goal generation
* Utility-based prioritization

This is **Level 1** of a larger architecture.
Level 1 contains:

* 2 object types: `Baba`, `Flag`
* Word tiles: `Baba`, `Flag`, `Is`, `You`, `Win`
* Rule: `BABA IS YOU` (active)
* `FLAG IS WIN` (scattered, not active)
* Game ends when Baba touches Flag (currently hybrid logic)

---

## 2. Architectural Summary

### Core Modules

```
Core/
 ├── State/
 ├── Actions/
 ├── Rules/
 ├── Sim/
AI/
 ├── Goals/
 ├── GoalGen/
 ├── Heuristics/
 ├── Planning/
 ├── Utility/
 ├── RGS/
UnityView/
 ├── Data/
 ├── Rendering/
 ├── Debug/
```

---

## 3. Core Philosophy

### Determinism First

All world transitions happen via:

```
WorldSimulator.Step(state, action) -> nextState
```

The planner never mutates Unity objects.
The Unity view never mutates the core state.

---

## 4. RGS (Reflexive Goal Search)

Each tick:

1. Extract rules
2. Each agent proposes a goal + plan
3. Arbiter selects one action
4. Execute one action
5. Replan next tick

This gives:

* Reflexivity
* Adaptability to rule changes
* Modular multi-agent behavior

---

## 5. What We Want You (Claude) To Do

Please:

1. Review the file structure and architecture.
2. Evaluate whether separation of concerns is clean.
3. Suggest structural improvements if:

   * Dependencies are incorrectly layered.
   * Responsibilities are misplaced.
   * Something should be inverted via interfaces.
4. Suggest performance improvements where relevant.
5. Identify risks for scaling (multi-agent, more rules, pushing, etc.).
6. Identify logical flaws in Level 1 win condition handling.
7. Propose better implementations if any subsystem is suboptimal.

If you amend or rewrite any script:

* Provide full file replacement.
* Add inline comments explaining your reasoning.
* Clearly explain why your approach is superior.

---

## 6. File-Level Summary

Below is the conceptual purpose of each major module.

---

### Core/State

Defines the world model:

* `WorldState`
* `Entity`
* `EntityId`
* `CellCoord`
* `GridConfig`

Constraints:

* Must remain engine-agnostic.
* Must not reference Unity.

---

### Core/Actions

Defines primitive actions:

* `Direction`
* `Action`
* `ActionGenerator`

Constraints:

* Pure data.
* No world mutation.

---

### Core/Rules

Responsible for:

* Scanning word tiles
* Extracting sentences
* Converting to executable rules
* Indexing properties

Key classes:

* `SentenceScanner`
* `RuleExtractor`
* `RuleSet`
* `RuleIndex`
* `PropertyResolver`
* `PropertyEffects`

Review questions:

* Is rule extraction clean?
* Should RuleIndex be cached differently?
* Is mapping WordType → ObjectType correct?

---

### Core/Sim

Implements world transition logic:

* `WorldSimulator`
* `MovementResolver`
* `TerminalEvaluator`
* `StateCloner`
* `StateHasher`

Review questions:

* Is cloning safe and performant?
* Should hashing be structural instead?
* Should TerminalEvaluator be rule-based only?
* Should win condition be fully rule-driven?

---

### AI/Goals

Defines goal predicates:

* `IGoal`
* `GoalReachWin`
* `GoalRestoreYou`

Review questions:

* Is goal abstraction minimal but extensible?
* Should goals carry cost estimates internally?

---

### AI/GoalGen

Generates candidate goals.

Currently:

* Always advertises ReachWin
* Advertises RestoreYou if no YOU

Review questions:

* Should goal generation depend on heuristics?
* Should goals be parameterized?

---

### AI/Heuristics

Implements:

* `DistanceField`
* `Heuristic`

Review questions:

* Should heuristic live inside planner?
* Is BFS-based distance field sufficient?
* Should we support rule-aware obstacles?

---

### AI/Planning

Implements:

* `IPlanner`
* `BFSPlanner`
* `PlanningBudget`
* `PlanResult`

Current planner:

* BFS
* Deterministic
* Reconstructs path

Review questions:

* Should we move to A*?
* Should heuristic be integrated into planner?
* Should we introduce state canonicalization?

---

### AI/Utility

Implements:

* `AgentProfile`
* `NeedModel`
* `UtilityScorer`

Currently minimal.

Review questions:

* Is utility too centralized?
* Should agents own their scorer?
* Should scoring depend on plan length only after planning?

---

### AI/RGS

Implements:

* `AgentController`
* `Arbiter`
* `RGSController`

Review questions:

* Is arbiter correctly separated?
* Should proposals contain more metadata?
* Should RGSController manage planning budgets?

---

### UnityView

Purely visual.

#### Data

* `DefinitionsDB`
* `LevelLoader`
* `GameBootstrap`

Review questions:

* Is GameBootstrap violating dependency boundaries?
* Should reflection be replaced with better injection?

#### Rendering

* `GridRenderer`
* `EntityView`
* `WorldViewSync`

Review questions:

* Is syncing safe?
* Should we decouple via events?

#### Debug

* `DebugRulesOverlay`
* `DebugAIOverlay`
* `StepControls`

Review questions:

* Should debug use observer pattern instead?

---

## 7. Known Issues / Open Design Questions

1. Win condition mismatch:

   * Current system assumes YOU overlaps WIN.
   * Level 1 spec says Baba touching Flag ends game.
   * Should win be rule-based only?

2. StateCloner uses reflection to modify private fields.

   * Is this acceptable?
   * Should WorldState expose a cloning constructor?

3. Planner currently BFS.

   * Might explode in larger grids.
   * Should we replace with A* immediately?

4. Hashing:

   * Is structural hashing sufficient?
   * Should we canonicalize entity order?

5. Rule extraction:

   * Only handles NOUN IS PROPERTY.
   * Should we future-proof grammar?

6. Multi-agent scaling:

   * Is one global arbiter correct?
   * Should we use turn-based scheduling instead?

---

## 8. Constraints for Amendments

If you provide improved implementations:

* Keep deterministic simulation.
* Maintain separation between Core and Unity.
* Do not move Unity dependencies into Core.
* Preserve modular expansion goals.
* Add clear comments explaining design decisions.

---

## 9. Target Evolution

This system is intended to evolve toward:

* Multiple autonomous agents
* Competing goals
* Negotiated rule formation
* Dynamic rule rewriting
* Push/Stop mechanics
* Constraint negotiation models
* Possibly MDP-style value estimation later

Please evaluate current design with long-term extensibility in mind.

---

## 10. What We Expect From You

After reviewing:

1. Provide architectural critique.
2. Suggest prioritized improvements.
3. Identify design risks.
4. Provide refactored versions where appropriate.
5. Comment all amended code thoroughly.
6. Help execute this 


