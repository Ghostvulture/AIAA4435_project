using System;
using UnityEngine;

namespace TempoGuide
{
    // A local speech-band activity gate for the prototype. Unity keeps a one-second microphone ring in memory.
    internal sealed class LocalVoiceActivityDetector : IDisposable
    {
        const int SampleRate = 16000;
        const float FrameSeconds = 0.02f;
        const float SyllableGap = 0.22f;
        const float StartupTimeout = 5f;

        AudioClip microphone;
        string device;
        float[] frame;
        int frameSamples, readPosition;
        float startedAt, lastVoice, noiseRms = 0.003f, low, high;
        bool receivedSamples;

        public bool Enabled => microphone != null;
        public string Status { get; private set; } = "Microphone off";

        public bool Start(float now)
        {
            if (Enabled) return true;
            try
            {
                var devices = Microphone.devices;
                if (devices.Length > 0)
                {
                    device = devices[0];
                    microphone = Microphone.Start(device, true, 1, SampleRate);
                }
                if (!Enabled)
                {
                    Status = "Microphone unavailable";
                    return false;
                }
                frameSamples = Mathf.RoundToInt(microphone.frequency * FrameSeconds);
                frame = new float[frameSamples * microphone.channels];
                readPosition = 0;
                startedAt = now;
                lastVoice = float.NegativeInfinity;
                noiseRms = 0.003f;
                low = high = 0f;
                receivedSamples = false;
                Status = "Starting microphone";
                return true;
            }
            catch (Exception)
            {
                Dispose();
                Status = "Microphone unavailable";
                return false;
            }
        }

        public bool Sample(float now, bool guideAudio)
        {
            if (!Enabled) return false;
            int writePosition = Microphone.GetPosition(device);
            if (writePosition <= 0 && !receivedSamples && now - startedAt >= StartupTimeout ||
                receivedSamples && !Microphone.IsRecording(device))
            {
                Dispose();
                Status = "Microphone unavailable";
                return false;
            }
            if (writePosition < 0) return false;
            if (writePosition > 0)
            {
                receivedSamples = true;
                Status = "Microphone active";
            }

            int available = (writePosition - readPosition + microphone.samples) % microphone.samples;
            if (guideAudio)
            {
                readPosition = writePosition;
                lastVoice = float.NegativeInfinity;
                return false;
            }
            while (available >= frameSamples)
            {
                if (!microphone.GetData(frame, readPosition)) break;
                if (ContainsActivity()) lastVoice = now;
                readPosition = (readPosition + frameSamples) % microphone.samples;
                available -= frameSamples;
            }
            return now - lastVoice <= SyllableGap;
        }

        bool ContainsActivity()
        {
            float total = 0f, band = 0f;
            float lowAlpha = 1f - Mathf.Exp(-2f * Mathf.PI * 150f / microphone.frequency);
            float highAlpha = 1f - Mathf.Exp(-2f * Mathf.PI * 3500f / microphone.frequency);
            int channels = microphone.channels;
            for (int index = 0; index < frame.Length; index += channels)
            {
                float value = frame[index];
                low += lowAlpha * (value - low);
                float aboveLow = value - low;
                high += highAlpha * (aboveLow - high);
                total += value * value;
                band += high * high;
            }

            float rms = Mathf.Sqrt(band / frameSamples);
            bool active = rms >= Mathf.Max(0.010f, noiseRms * 3f) && band >= total * 0.18f;
            if (!active) noiseRms = Mathf.Lerp(noiseRms, Mathf.Min(rms, 0.02f), 0.04f);
            return active;
        }

        public void Dispose()
        {
            if (microphone != null)
            {
                Microphone.End(device);
                UnityEngine.Object.Destroy(microphone);
            }
            microphone = null;
            device = null;
            frame = null;
            Status = "Microphone off";
        }
    }
}
