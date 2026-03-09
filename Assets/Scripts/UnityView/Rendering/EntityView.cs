// EntityView.cs
// A tiny component attached to each instantiated entity GameObject.
// It stores the EntityId so the sync system can match core entities to Unity objects.

using UnityEngine;
using CoreEntityId = BabaRGS.Core.State.EntityId;

namespace BabaRGS.UnityView.Rendering
{
    public sealed class EntityView : MonoBehaviour
    {
        // This links the Unity GameObject to the Core Entity.
        public CoreEntityId Id { get; private set; }

        public void Init(CoreEntityId id)
        {
            Id = id;
            gameObject.name = $"EntityView_{id.Value}";
        }
    }
}
