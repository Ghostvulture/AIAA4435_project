using System;
using System.IO;
using UnityEngine;

namespace TempoGuide
{
    [Serializable]
    internal sealed class StudyEvent
    {
        public int schema_version, event_id, round;
        public string run_id, participant, condition, exhibit_set, kind, exhibit_id, navigation_target_id,
            reason, user_action, value, origin, channel, audio_asset;
        public double time_s;
        public float audio_seconds;
        public bool context_valid, vad_enabled, speech_active, voice_activity, facing_exhibit, paused, brief,
            guide_off, exhibit_opt_out;
        public string attention, departure, navigation, social, receptivity, confidence, action;
        public Vector3 position, head_direction;
        public float distance_m, dwell_s, speed_mps, departure_s, route_distance_m, snooze_remaining_s;
    }

    internal sealed class StudyEventLog
    {
        readonly string path, runId, participant, condition, exhibitSet;
        readonly int round;
        readonly double started = Time.realtimeSinceStartupAsDouble;
        double lastTime;
        int eventId;
        bool failed;

        public StudyEventLog(string path, string participant, string condition, string exhibitSet, int round)
        {
            this.path = path;
            runId = Path.GetFileName(path).Replace(".study.jsonl", "");
            this.participant = participant;
            this.condition = condition;
            this.exhibitSet = exhibitSet;
            this.round = round;
        }

        public static string ExhibitId(int index) => index < 0 ? "" : $"exhibit_{index + 1:D2}";

        public void Write(StudyEvent row)
        {
            if (failed) return;
            row.schema_version = 1;
            row.run_id = runId;
            row.participant = participant;
            row.condition = condition;
            row.exhibit_set = exhibitSet;
            row.round = round;
            row.event_id = ++eventId;
            lastTime = Math.Max(lastTime, Time.realtimeSinceStartupAsDouble - started);
            row.time_s = lastTime;
            try { File.AppendAllText(path, JsonUtility.ToJson(row) + "\n"); }
            catch (IOException error) { ReportFailure(error); }
            catch (UnauthorizedAccessException error) { ReportFailure(error); }
        }

        void ReportFailure(Exception error)
        {
            failed = true;
            Debug.LogError("TempoGuide could not write study events: " + error.Message);
        }
    }
}
