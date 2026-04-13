// BeatMixerUI.cs
// IMGUI runtime panel for tweaking beat instruments live.
// Toggle with B key. Supports per-instrument sliders, mic recording, and file loading.

using System.Collections;
using UnityEngine;
using UnityEngine.Networking;
using BabaRGS.AI.RGS;
using BabaRGS.Core.State;

namespace BabaRGS.UnityView.Audio
{
    public sealed class BeatMixerUI : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private AgentTickAudio tickAudio;
        [SerializeField] private RGSController rgs;

        private bool _visible;
        private Vector2 _scroll;
        private ObjectType? _recordingFor;
        private readonly string[] _filePathBuffers = new string[16];

        // Track which instruments have an open file-path text field.
        private readonly bool[] _fileInputOpen = new bool[16];

        private GUIStyle _headerStyle;
        private GUIStyle _activeLabel;
        private GUIStyle _inactiveLabel;

        private void Update()
        {
            if (UnityEngine.InputSystem.Keyboard.current != null
                && UnityEngine.InputSystem.Keyboard.current.bKey.wasPressedThisFrame)
            {
                _visible = !_visible;
            }
        }

        private void OnGUI()
        {
            if (!_visible || tickAudio == null) return;
            var bank = tickAudio.SoundBank;
            if (bank == null) return;

            InitStyles();

            float w = 420f;
            float h = Mathf.Min(Screen.height - 40f, 600f);
            var rect = new Rect(Screen.width - w - 10f, 10f, w, h);

            GUI.Box(rect, "");
            GUILayout.BeginArea(rect);
            _scroll = GUILayout.BeginScrollView(_scroll);

            GUILayout.Label("Beat Mixer", _headerStyle);
            GUILayout.Space(4);

            // Master volume.
            GUILayout.BeginHorizontal();
            GUILayout.Label("Master Volume", GUILayout.Width(100));
            tickAudio.MasterVolume = GUILayout.HorizontalSlider(tickAudio.MasterVolume, 0f, 1f);
            GUILayout.Label(tickAudio.MasterVolume.ToString("F2"), GUILayout.Width(36));
            GUILayout.EndHorizontal();

            GUILayout.Space(8);

            // Per-instrument rows.
            var instruments = bank.All;
            var activeTypes = GetActiveTypes();

            for (int i = 0; i < instruments.Count; i++)
            {
                var inst = instruments[i];
                bool active = activeTypes != null && activeTypes.Contains(inst.Type);

                GUILayout.BeginVertical(GUI.skin.box);

                // Header row.
                GUILayout.Label(
                    $"{inst.Type} {(active ? "(active)" : "(inactive)")}",
                    active ? _activeLabel : _inactiveLabel);

                // Clip info.
                string clipName = inst.Clip != null ? inst.Clip.name : "none";
                GUILayout.Label($"  Clip: {clipName}");

                // Interval.
                GUILayout.BeginHorizontal();
                GUILayout.Label("  Interval", GUILayout.Width(80));
                inst.TickInterval = Mathf.Max(1, Mathf.RoundToInt(
                    GUILayout.HorizontalSlider(inst.TickInterval, 1f, 8f)));
                GUILayout.Label(inst.TickInterval.ToString(), GUILayout.Width(20));
                GUILayout.EndHorizontal();

                // Offset.
                GUILayout.BeginHorizontal();
                GUILayout.Label("  Offset", GUILayout.Width(80));
                int maxOffset = Mathf.Max(0, inst.TickInterval - 1);
                inst.TickOffset = Mathf.Clamp(Mathf.RoundToInt(
                    GUILayout.HorizontalSlider(inst.TickOffset, 0f, maxOffset)), 0, maxOffset);
                GUILayout.Label(inst.TickOffset.ToString(), GUILayout.Width(20));
                GUILayout.EndHorizontal();

                // Volume.
                GUILayout.BeginHorizontal();
                GUILayout.Label("  Volume", GUILayout.Width(80));
                inst.Volume = GUILayout.HorizontalSlider(inst.Volume, 0f, 1f);
                GUILayout.Label(inst.Volume.ToString("F2"), GUILayout.Width(36));
                GUILayout.EndHorizontal();

                // Clip length.
                if (inst.Clip != null)
                {
                    GUILayout.BeginHorizontal();
                    GUILayout.Label("  Length", GUILayout.Width(80));
                    float maxLen = inst.Clip.length;
                    float prev = inst.ClipLengthSec;
                    inst.ClipLengthSec = GUILayout.HorizontalSlider(inst.ClipLengthSec, 0f, maxLen);
                    string lenLabel = inst.ClipLengthSec <= 0.001f ? "full" : $"{inst.ClipLengthSec:F2}s";
                    GUILayout.Label(lenLabel, GUILayout.Width(40));
                    GUILayout.EndHorizontal();

                    if (!Mathf.Approximately(prev, inst.ClipLengthSec))
                        tickAudio.InvalidateTrimCache(inst.Type);
                }

                // Record / Load buttons.
                GUILayout.BeginHorizontal();
                GUILayout.Space(8);

                bool isRecordingThis = _recordingFor.HasValue && _recordingFor.Value == inst.Type;

                if (MicRecorder.HasMicrophone)
                {
                    if (isRecordingThis && MicRecorder.IsRecording)
                    {
                        GUI.color = Color.red;
                        if (GUILayout.Button("Stop Rec", GUILayout.Width(80)))
                        {
                            var clip = MicRecorder.StopRecording();
                            if (clip != null)
                            {
                                inst.Clip = clip;
                                tickAudio.InvalidateTrimCache(inst.Type);
                            }
                            _recordingFor = null;
                        }
                        GUI.color = Color.white;
                    }
                    else
                    {
                        if (GUILayout.Button("Record", GUILayout.Width(80)))
                        {
                            // Stop any other recording first.
                            if (MicRecorder.IsRecording) MicRecorder.StopRecording();
                            _recordingFor = inst.Type;
                            MicRecorder.StartRecording();
                        }
                    }
                }

                if (i < _fileInputOpen.Length)
                {
                    if (!_fileInputOpen[i])
                    {
                        if (GUILayout.Button("Load File", GUILayout.Width(80)))
                        {
                            _fileInputOpen[i] = true;
                            if (i < _filePathBuffers.Length)
                                _filePathBuffers[i] ??= "";
                        }
                    }
                    else
                    {
                        _filePathBuffers[i] = GUILayout.TextField(_filePathBuffers[i] ?? "", GUILayout.Width(200));
                        if (GUILayout.Button("OK", GUILayout.Width(30)))
                        {
                            _fileInputOpen[i] = false;
                            if (!string.IsNullOrEmpty(_filePathBuffers[i]))
                                StartCoroutine(LoadAudioFile(_filePathBuffers[i], inst));
                        }
                    }
                }

                GUILayout.EndHorizontal();

                GUILayout.EndVertical();
                GUILayout.Space(4);
            }

            GUILayout.EndScrollView();
            GUILayout.EndArea();
        }

        private System.Collections.Generic.HashSet<ObjectType> GetActiveTypes()
        {
            if (rgs == null) return null;
            var agents = rgs.Agents;
            if (agents.Count == 0) return null;

            var set = new System.Collections.Generic.HashSet<ObjectType>();
            for (int i = 0; i < agents.Count; i++)
                set.Add(agents[i].BoundObjectType);
            return set;
        }

        private IEnumerator LoadAudioFile(string path, AgentSoundBank.BeatInstrument inst)
        {
            string url = path.StartsWith("file://") ? path : "file://" + path;

            // Determine audio type from extension.
            AudioType audioType = AudioType.WAV;
            string lower = path.ToLowerInvariant();
            if (lower.EndsWith(".ogg")) audioType = AudioType.OGGVORBIS;
            else if (lower.EndsWith(".mp3")) audioType = AudioType.MPEG;

            using var req = UnityWebRequestMultimedia.GetAudioClip(url, audioType);
            yield return req.SendWebRequest();

            if (req.result != UnityWebRequest.Result.Success)
            {
                Debug.LogWarning($"[BeatMixer] Failed to load {path}: {req.error}");
                yield break;
            }

            var clip = DownloadHandlerAudioClip.GetContent(req);
            if (clip != null)
            {
                clip.name = System.IO.Path.GetFileNameWithoutExtension(path);
                inst.Clip = clip;
                tickAudio.InvalidateTrimCache(inst.Type);
                Debug.Log($"[BeatMixer] Loaded {clip.name} ({clip.length:F2}s) for {inst.Type}");
            }
        }

        private void InitStyles()
        {
            if (_headerStyle != null) return;

            _headerStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 16,
                fontStyle = FontStyle.Bold
            };

            _activeLabel = new GUIStyle(GUI.skin.label)
            {
                fontStyle = FontStyle.Bold
            };
            _activeLabel.normal.textColor = Color.green;

            _inactiveLabel = new GUIStyle(GUI.skin.label);
            _inactiveLabel.normal.textColor = Color.gray;
        }
    }
}
