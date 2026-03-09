// AgentFactory.cs
// Creates AgentControllers on demand for the dynamic agent pool.
// Holds all shared dependencies so RGSController can spawn agents
// whenever a new ObjectType gains the YOU property.

using BabaRGS.Core.State;
using BabaRGS.AI.Fields;
using BabaRGS.AI.GOAP;
using BabaRGS.AI.Navigation;
using BabaRGS.AI.Planning;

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
            FieldConfig fieldConfig)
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
        }

        public AgentController Create(ObjectType boundType)
        {
            return new AgentController(
                agentId: _nextId++,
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
                fieldConfig: _fieldConfig
            );
        }
    }
}
