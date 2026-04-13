// AgentSoundBank.cs
// ScriptableObject mapping ObjectType → BeatInstrument config.
// Each instrument defines a clip, tick interval, offset, volume, and trim length.
// Create via Assets > Create > BabaRGS > AgentSoundBank.

using System;
using System.Collections.Generic;
using UnityEngine;
using BabaRGS.Core.State;

namespace BabaRGS.UnityView.Audio
{
    [CreateAssetMenu(menuName = "BabaRGS/AgentSoundBank", fileName = "AgentSoundBank")]
    public sealed class AgentSoundBank : ScriptableObject
    {
        [Serializable]
        public class BeatInstrument
        {
            public ObjectType Type;
            public AudioClip Clip;
            [Range(1, 8)] public int TickInterval = 1;
            [Range(0, 7)] public int TickOffset;
            [Range(0f, 1f)] public float Volume = 0.5f;
            public float ClipLengthSec; // 0 = full clip
        }

        [SerializeField] private List<BeatInstrument> instruments = new();

        private Dictionary<ObjectType, BeatInstrument> _map;

        private void OnEnable() => BuildMap();

        private void BuildMap()
        {
            _map = new Dictionary<ObjectType, BeatInstrument>();
            for (int i = 0; i < instruments.Count; i++)
                _map[instruments[i].Type] = instruments[i];
        }

        public BeatInstrument Get(ObjectType type)
        {
            if (_map == null) BuildMap();
            return _map.TryGetValue(type, out var inst) ? inst : null;
        }

        public void SetClip(ObjectType type, AudioClip clip)
        {
            if (_map == null) BuildMap();
            if (_map.TryGetValue(type, out var inst))
                inst.Clip = clip;
        }

        public IReadOnlyList<BeatInstrument> All => instruments;
    }
}
