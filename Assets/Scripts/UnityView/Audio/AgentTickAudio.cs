// AgentTickAudio.cs
// Conductor: plays per-agent sounds each tick based on BeatInstrument config.
// Subscribes to RGSController.OnTickCompleted.

using System.Collections.Generic;
using UnityEngine;
using BabaRGS.AI.RGS;
using BabaRGS.Core.State;

namespace BabaRGS.UnityView.Audio
{
    public sealed class AgentTickAudio : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private RGSController rgs;
        [SerializeField] private AgentSoundBank soundBank;

        [Header("Settings")]
        [SerializeField, Range(0f, 1f)] private float masterVolume = 0.7f;

        private AudioSource _source;

        // Cache trimmed clips so we don't rebuild every tick.
        private readonly Dictionary<ObjectType, AudioClip> _trimCache = new();
        private readonly Dictionary<ObjectType, float> _trimLengths = new();

        public AgentSoundBank SoundBank => soundBank;
        public float MasterVolume { get => masterVolume; set => masterVolume = Mathf.Clamp01(value); }

        private void Awake()
        {
            _source = gameObject.AddComponent<AudioSource>();
            _source.playOnAwake = false;
            _source.spatialBlend = 0f;
        }

        private void OnEnable()
        {
            if (rgs != null) rgs.OnTickCompleted += HandleTick;
        }

        private void OnDisable()
        {
            if (rgs != null) rgs.OnTickCompleted -= HandleTick;
        }

        public void LateInit()
        {
            if (rgs != null) rgs.OnTickCompleted += HandleTick;
        }

        private void OnDestroy()
        {
            if (rgs != null) rgs.OnTickCompleted -= HandleTick;
        }

        private void HandleTick()
        {
            if (soundBank == null || rgs == null) return;

            var agents = rgs.Agents;
            if (agents.Count == 0) return;

            int tick = rgs.TickCount;

            // Count how many instruments will fire this tick for volume scaling.
            int firingCount = 0;
            for (int i = 0; i < agents.Count; i++)
            {
                var inst = soundBank.Get(agents[i].BoundObjectType);
                if (inst == null || inst.Clip == null) continue;
                if (inst.TickInterval < 1) continue;
                if (tick % inst.TickInterval == inst.TickOffset % inst.TickInterval)
                    firingCount++;
            }

            if (firingCount == 0) return;
            float volumeScale = firingCount > 1 ? 1f / Mathf.Sqrt(firingCount) : 1f;

            for (int i = 0; i < agents.Count; i++)
            {
                var inst = soundBank.Get(agents[i].BoundObjectType);
                if (inst == null || inst.Clip == null) continue;
                if (inst.TickInterval < 1) continue;
                if (tick % inst.TickInterval != inst.TickOffset % inst.TickInterval) continue;

                var clip = GetTrimmedClip(inst);
                _source.PlayOneShot(clip, inst.Volume * masterVolume * volumeScale);
            }
        }

        private AudioClip GetTrimmedClip(AgentSoundBank.BeatInstrument inst)
        {
            // No trimming needed — use full clip.
            if (inst.ClipLengthSec <= 0f || inst.ClipLengthSec >= inst.Clip.length)
                return inst.Clip;

            // Check if we have a valid cached trim.
            if (_trimCache.TryGetValue(inst.Type, out var cached)
                && cached != null
                && _trimLengths.TryGetValue(inst.Type, out var cachedLen)
                && Mathf.Approximately(cachedLen, inst.ClipLengthSec)
                && cached.name.StartsWith(inst.Clip.name))
            {
                return cached;
            }

            // Build trimmed clip.
            int samples = Mathf.Min(
                Mathf.CeilToInt(inst.ClipLengthSec * inst.Clip.frequency),
                inst.Clip.samples);
            var data = new float[samples * inst.Clip.channels];
            inst.Clip.GetData(data, 0);

            var trimmed = AudioClip.Create(
                inst.Clip.name + "_trim",
                samples, inst.Clip.channels, inst.Clip.frequency, false);
            trimmed.SetData(data, 0);

            _trimCache[inst.Type] = trimmed;
            _trimLengths[inst.Type] = inst.ClipLengthSec;
            return trimmed;
        }

        public void InvalidateTrimCache(ObjectType type)
        {
            _trimCache.Remove(type);
            _trimLengths.Remove(type);
        }
    }
}
