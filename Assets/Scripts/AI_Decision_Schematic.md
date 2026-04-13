sc# AI Decision-Making Schematic

```
┌─────────────────────────────────────────────────────────┐
│                    EVERY TURN                           │
└────────────────────────┬────────────────────────────────┘
                         │
                         ▼
              ┌─────────────────────┐
              │  1. WHO'S PLAYING?  │
              │                     │
              │  Board sentences    │
              │  decide who acts:   │
              │                     │
              │  "BABA IS YOU" → ✓  │
              │  "ROCK IS US"  → ✓  │
              │  Sentence breaks    │
              │  → agent sleeps     │
              └──────────┬──────────┘
                         │
                         ▼
              ┌─────────────────────┐
              │ 2. WHAT'S POSSIBLE? │
              │                     │
              │  Scan the board:    │
              │  · What sentences   │
              │    can be formed?   │
              │  · What's blocking  │
              │    the path?        │
              │  · What's the chain │
              │    of steps to win? │
              │                     │
              │  Build a MENU of    │
              │  opportunities      │
              └──────────┬──────────┘
                         │
          ┌──────────────┼──────────────┐
          │              │              │
          ▼              ▼              ▼
   ┌─────────────┐┌─────────────┐┌─────────────┐
   │  Agent 1    ││  Agent 2    ││  Agent 3    │
   │  (YOU)      ││  (YOU)      ││  (US)       │
   └──────┬──────┘└──────┬──────┘└──────┬──────┘
          │              │              │
          ▼              ▼              ▼
              ┌─────────────────────┐
              │  3. SCORE & PICK    │
              │                     │
              │  Same menu, but     │
              │  each agent scores  │
              │  differently:       │
              │                     │
              │  + High reward      │
              │  + Close to me      │
              │  + Almost done      │
              │  - Far away         │
              │  - Others going     │
              │    there already    │
              │                     │
              │  YOU → wants to win │
              │  US  → wants to     │
              │        help others  │
              │                     │
              │  Pick best. Stick   │
              │  with it.           │
              └──────────┬──────────┘
                         │
                         ▼
              ┌─────────────────────┐
              │  4. ONE STEP        │
              │                     │
              │  Navigate around    │
              │  obstacles.         │
              │                     │
              │  Move one tile.     │
              │  Push if needed.    │
              │                     │
              │  New sentence? ──→ Reward!    │
              │  Touched WIN?  ──→ Round ends!│
              └─────────────────────┘
```
