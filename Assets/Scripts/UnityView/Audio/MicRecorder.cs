// MicRecorder.cs
// Wraps Unity's Microphone API for recording short clips at runtime.

using UnityEngine;

namespace BabaRGS.UnityView.Audio
{
    public static class MicRecorder
    {
        private static AudioClip _recording;
        private static string _device;
        private static int _maxSeconds;

        public static bool IsRecording { get; private set; }

        public static bool HasMicrophone => Microphone.devices.Length > 0;

        public static void StartRecording(int maxSeconds = 10)
        {
            if (IsRecording) return;
            if (!HasMicrophone)
            {
                Debug.LogWarning("[MicRecorder] No microphone found");
                return;
            }

            _device = Microphone.devices[0];
            _maxSeconds = maxSeconds;
            _recording = Microphone.Start(_device, false, maxSeconds, 44100);
            IsRecording = true;
        }

        public static AudioClip StopRecording()
        {
            if (!IsRecording) return null;

            int lastPos = Microphone.GetPosition(_device);
            Microphone.End(_device);
            IsRecording = false;

            if (_recording == null || lastPos == 0) return null;

            // Trim to actual recorded length.
            int samples = lastPos;
            int channels = _recording.channels;
            var data = new float[samples * channels];
            _recording.GetData(data, 0);

            // Find last non-silent sample (trim trailing silence).
            int lastAudible = data.Length - 1;
            while (lastAudible > 0 && Mathf.Abs(data[lastAudible]) < 0.001f)
                lastAudible--;

            int trimmedSamples = (lastAudible / channels) + 1;
            if (trimmedSamples < 100) return null; // too short

            var trimmedData = new float[trimmedSamples * channels];
            System.Array.Copy(data, trimmedData, trimmedData.Length);

            var clip = AudioClip.Create("mic_recording", trimmedSamples, channels, _recording.frequency, false);
            clip.SetData(trimmedData, 0);

            _recording = null;
            return clip;
        }
    }
}
