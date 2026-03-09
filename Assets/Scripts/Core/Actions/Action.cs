// Action.cs
// An Action is one atomic decision taken by an agent.
// Each action carries the agent's BoundObjectType so the MovementResolver
// knows which entity to move (independent control).
//
// NOTE: This is a *data* type only; it does not "do" anything.

using BabaRGS.Core.State;

namespace BabaRGS.Core.Actions
{
    public readonly struct Action
    {
        public readonly int AgentId;
        public readonly Direction Dir;

        // Which ObjectType this action controls. null = legacy all-YOU movement.
        public readonly ObjectType? BoundObjectType;

        public Action(int agentId, Direction dir, ObjectType? boundObjectType = null)
        {
            AgentId = agentId;
            Dir = dir;
            BoundObjectType = boundObjectType;
        }

        public override string ToString() => $"Action(agent={AgentId}, type={BoundObjectType}, dir={Dir})";
    }
}
