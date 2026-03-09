// CustomCharacterRegistry.cs
// Runtime registry mapping CoreEntityId → custom character sprite + name.
// No slot limits — supports unlimited custom characters.

using System.Collections.Generic;
using UnityEngine;
using BabaRGS.Core.State;
using CoreEntityId = BabaRGS.Core.State.EntityId;

namespace BabaRGS.UnityView.CharacterBuilder
{
    public sealed class CustomCharacterRegistry : MonoBehaviour
    {
        public struct CharacterData
        {
            public string Name;
            public Sprite Sprite;
        }

        private readonly Dictionary<CoreEntityId, CharacterData> _entries = new();

        public void Register(CoreEntityId id, string name, Sprite sprite)
        {
            _entries[id] = new CharacterData { Name = name, Sprite = sprite };
        }

        public bool TryGet(CoreEntityId id, out CharacterData data)
        {
            return _entries.TryGetValue(id, out data);
        }

        public void Unregister(CoreEntityId id)
        {
            _entries.Remove(id);
        }

        public int Count => _entries.Count;
    }
}
