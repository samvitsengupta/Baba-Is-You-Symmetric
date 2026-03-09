// ActionGenerator.cs
// Produces candidate actions available to an agent.
//
// For Baba-style movement, the primitive action set is always 4 directions.
// (You might later add Wait or Undo, but the core remains the same.)
//
// Important: the generator does not decide which action is "best".
// It only enumerates what is possible at the action-space level.
// The planner/agent will filter/evaluate these actions via simulation.

using System.Collections.Generic;
using BabaRGS.Core.State;

namespace BabaRGS.Core.Actions
{
    public sealed class ActionGenerator
    {
        private readonly Dictionary<(int, ObjectType?), List<Action>> _cache = new();

        public List<Action> GeneratePrimitiveActions(int agentId, ObjectType? boundType = null)
        {
            var key = (agentId, boundType);
            if (!_cache.TryGetValue(key, out var list))
            {
                list = new List<Action>
                {
                    new Action(agentId, Direction.Up, boundType),
                    new Action(agentId, Direction.Down, boundType),
                    new Action(agentId, Direction.Left, boundType),
                    new Action(agentId, Direction.Right, boundType),
                };
                _cache[key] = list;
            }
            return list;
        }
    }
}
