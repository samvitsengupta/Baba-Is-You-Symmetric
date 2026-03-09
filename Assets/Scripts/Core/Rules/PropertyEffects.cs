// PropertyEffects.cs
// Central place where "properties" get their operational meaning.
//
// In full Baba, this grows into the heart of semantics:
//  - STOP blocks movement
//  - PUSH allows pushing
//  - WIN ends the game when overlapped by YOU
//  - SINK/DEFEAT/etc. cause deletions or losses
//
// Level 1 uses only:
//  - YOU: which object types are controllable
//  - WIN: what counts as a win target
//
// This file is mostly a placeholder right now, but keeping it from day 1 prevents
// property behavior from being scattered all over the simulator later.

using BabaRGS.Core.State;

namespace BabaRGS.Core.Rules
{
    public sealed class PropertyEffects
    {
        // In Level 1, the simulator just needs to know:
        // - which objects can be controlled (YOU)
        // - which objects are victory targets (WIN)
        //
        // Those are already available via RuleIndex / PropertyResolver.
        // So this is intentionally minimal.

        public bool IsControllable(ObjectType objType, RuleIndex rules)
            => rules.HasProperty(objType, PropertyType.You);

        public bool IsVictoryTarget(ObjectType objType, RuleIndex rules)
            => rules.HasProperty(objType, PropertyType.Win);
    }
}
