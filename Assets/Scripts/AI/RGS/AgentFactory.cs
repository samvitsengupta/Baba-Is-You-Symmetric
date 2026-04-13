// AgentFactory.cs
// Creates AgentControllers on demand for the dynamic agent pool.
// Holds all shared dependencies so RGSController can spawn agents
// whenever a new ObjectType gains the YOU or US property.

using BabaRGS.Core.State;
using BabaRGS.AI.Fields;
using BabaRGS.AI.GOAP;
using BabaRGS.AI.Navigation;
using BabaRGS.AI.Planning;
using BabaRGS.AI.Rewards;

namespace BabaRGS.AI.RGS
{
    public sealed class AgentFactory
    {
        private readonly IPlanner _planner;
        private readonly PlanningBudget _budget;
        private readonly WorldConditionExtractor _condExtractor;
        private readonly GOAPPlanner _goapPlanner;
        private readonly GoalMapper _goalMapper;
        private readonly NavigationController _nav;
        private readonly ConfigurationScanner _scanner;
        private readonly ObstacleMap _obstacleMap;
        private readonly SentenceOpportunityField _opportunityField;
        private readonly FieldConfig _fieldConfig;
        private readonly OpportunityScorer _oppScorer;
        private readonly RoundTracker _roundTracker;
        private readonly RewardWeights _rewardWeights;
        private int _nextId;

        public AgentFactory(
            IPlanner planner,
            PlanningBudget budget,
            WorldConditionExtractor condExtractor,
            GOAPPlanner goapPlanner,
            GoalMapper goalMapper,
            NavigationController nav,
            ConfigurationScanner scanner,
            ObstacleMap obstacleMap,
            SentenceOpportunityField opportunityField,
            FieldConfig fieldConfig,
            OpportunityScorer oppScorer,
            RoundTracker roundTracker,
            RewardWeights rewardWeights)
        {
            _planner = planner;
            _budget = budget;
            _condExtractor = condExtractor;
            _goapPlanner = goapPlanner;
            _goalMapper = goalMapper;
            _nav = nav;
            _scanner = scanner;
            _obstacleMap = obstacleMap;
            _opportunityField = opportunityField;
            _fieldConfig = fieldConfig;
            _oppScorer = oppScorer;
            _roundTracker = roundTracker;
            _rewardWeights = rewardWeights;
        }

        public AgentController Create(EntityId tileId, ObjectType boundType, AgentRole role)
        {
            return new AgentController(
                agentId: _nextId++,
                youTileId: tileId,
                boundObjectType: boundType,
                planner: _planner,
                budget: _budget,
                condExtractor: _condExtractor,
                goapPlanner: _goapPlanner,
                goalMapper: _goalMapper,
                nav: _nav,
                scanner: _scanner,
                obstacleMap: _obstacleMap,
                opportunityField: _opportunityField,
                fieldConfig: _fieldConfig,
                role: role,
                oppScorer: _oppScorer,
                roundTracker: _roundTracker,
                rewardWeights: _rewardWeights
            );
        }
    }
}
