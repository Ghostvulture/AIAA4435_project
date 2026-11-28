using System;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace TempoGuide
{
    internal static class AdaptiveTimingFile
    {
        public const string FileName = "TempoGuideAdaptiveTiming.json";

        public static AdaptiveTiming Load(string path, AdaptiveTiming defaults)
        {
            string json;
            try { json = File.ReadAllText(path); }
            catch (FileNotFoundException) { return defaults; }
            catch (DirectoryNotFoundException) { return defaults; }
            return Apply(json, defaults);
        }

        internal static AdaptiveTiming Apply(string json, AdaptiveTiming defaults)
        {
            var overrides = JObject.Parse(json, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
            var values = JObject.FromObject(defaults);
            foreach (var entry in overrides.Properties())
            {
                if (values.Property(entry.Name) == null)
                    throw new JsonSerializationException("Unknown parameter: " + entry.Name);

                bool integer = entry.Value.Type == JTokenType.Integer;
                if (entry.Name == nameof(AdaptiveTiming.NavigationChanges) && !integer)
                    throw new JsonSerializationException(entry.Name + " must be an integer.");
                if (!integer && entry.Value.Type != JTokenType.Float)
                    throw new JsonSerializationException(entry.Name + " must be a number.");
                double number = entry.Value.ToObject<double>();
                if (double.IsNaN(number) || Math.Abs(number) > float.MaxValue)
                    throw new JsonSerializationException(entry.Name + " must be a finite number in the supported range.");
                values[entry.Name] = entry.Value;
            }

            var timing = values.ToObject<AdaptiveTiming>();
            Validate(timing);
            return timing;
        }

        static void Validate(AdaptiveTiming timing)
        {
            if (timing.UnitsPerMetre <= 0f || timing.SpeedWindow <= 0f)
                throw new JsonSerializationException("UnitsPerMetre and SpeedWindow must be positive.");
            if (timing.Proximity <= 0f || timing.ExitProximity < timing.Proximity)
                throw new JsonSerializationException("Use 0 < Proximity <= ExitProximity.");
            if (timing.DirectionDwell < 0f || timing.DirectionDwell >= timing.FocusedDwell)
                throw new JsonSerializationException("Use 0 <= DirectionDwell < FocusedDwell.");
            if (timing.DepartureCandidate <= 0f || timing.DepartureCandidate > timing.ConfirmedDeparture)
                throw new JsonSerializationException("Use 0 < DepartureCandidate <= ConfirmedDeparture.");
            if (timing.DepartureWrapUpMax < 0f)
                throw new JsonSerializationException("DepartureWrapUpMax must be nonnegative.");
            if (timing.NavigationWindow <= 0f || timing.NavigationProgress <= 0f || timing.NavigationChanges < 1)
                throw new JsonSerializationException("NavigationWindow and NavigationProgress must be positive, and NavigationChanges at least 1.");
            if (!IsAngle(timing.FacingAngle) || !IsAngle(timing.RouteTurnAngle) || !IsAngle(timing.ViewSweepAngle))
                throw new JsonSerializationException("FacingAngle, RouteTurnAngle and ViewSweepAngle must be between 0 and 180.");
            if (timing.SettledSpeed < 0f || timing.SnoozeDuration < 0f || timing.SpeechOn <= 0f || timing.SpeechOff <= 0f)
                throw new JsonSerializationException("SettledSpeed and SnoozeDuration must be nonnegative; SpeechOn and SpeechOff must be positive.");
        }

        static bool IsAngle(float value) => value >= 0f && value <= 180f;
    }
}
