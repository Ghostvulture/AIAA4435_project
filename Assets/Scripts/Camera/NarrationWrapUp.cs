using System.Collections.Generic;
using Newtonsoft.Json;
using UnityEngine;

namespace TempoGuide
{
    internal readonly struct NarrationWrapUp
    {
        const float FadeSeconds = 1f;
        const float MinimumLead = 0.05f;
        public readonly string Boundary;
        public readonly float Remaining;
        public bool Fade => Boundary == "fade_out";

        NarrationWrapUp(string boundary, float remaining)
        {
            Boundary = boundary;
            Remaining = remaining;
        }

        internal sealed class Stops
        {
            public float[] Sentence = System.Array.Empty<float>();
            public float[] Pause = System.Array.Empty<float>();
        }

        static Dictionary<string, Stops> stopsByAsset;

        public static NarrationWrapUp Plan(string asset, float position, float duration, float maximum)
        {
            if (stopsByAsset == null)
            {
                var source = Resources.Load<TextAsset>("StudyNarration/DepartureStops");
                stopsByAsset = source != null ? JsonConvert.DeserializeObject<Dictionary<string, Stops>>(source.text) :
                    new Dictionary<string, Stops>();
            }
            if (!stopsByAsset.TryGetValue(asset, out var stops))
                stopsByAsset.TryGetValue(asset.Substring(asset.LastIndexOf('/') + 1), out stops);
            return Plan(stops, position, duration, maximum);
        }

        internal static NarrationWrapUp Plan(Stops stops, float position, float duration, float maximum)
        {
            float remaining = duration - position;
            if (maximum <= 0f || remaining <= 0f) return default;

            float limit = position + Mathf.Min(remaining, maximum);
            float sentence = NextStop(stops?.Sentence, position, limit);
            float pause = NextStop(stops?.Pause, position, limit);
            // If confirmation lands inside an existing pause, stop there instead of beginning the next sentence.
            if (pause > 0f && pause - position <= MinimumLead)
                return new NarrationWrapUp("speech_pause", pause - position);
            if (sentence > 0f) return new NarrationWrapUp("sentence_end", sentence - position);
            if (pause > 0f) return new NarrationWrapUp("speech_pause", pause - position);
            if (remaining <= maximum) return new NarrationWrapUp("clip_end", remaining);
            return new NarrationWrapUp("fade_out", Mathf.Min(FadeSeconds, maximum));
        }

        static float NextStop(float[] stops, float position, float limit)
        {
            if (stops == null) return -1f;
            foreach (float stop in stops)
                if (stop > position && stop <= limit) return stop;
            return -1f;
        }
    }
}
