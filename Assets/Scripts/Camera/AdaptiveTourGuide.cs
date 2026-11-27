using System;
using System.IO;
using UnityEngine;

namespace TempoGuide
{
    internal sealed class AdaptiveTourGuide : IDisposable
    {
        readonly VisitorSensorManager sensors;
        readonly VisitorContextEstimator estimator;
        readonly AdaptivePolicyEngine policy = new AdaptivePolicyEngine();
        readonly PreferenceManager preferences = new PreferenceManager();
        readonly LocalVoiceActivityDetector vad = new LocalVoiceActivityDetector();
        readonly GuideInteractionManager narration;
        readonly string eventPath, participantCode;
        VisitorSignals signals;
        VisitorContext context;
        GuideDecision decision;
        float now, nextSample, lastAudioAt = float.NegativeInfinity;
        int routeTarget = -1;
        bool overviewOffered, detailPending, navigationOffered, engaged, eventLogFailed;
        Receptivity receptivity;

        public AdaptiveTiming Timing { get; }
        public GuideAction Cue { get; private set; }
        public int Exhibit { get; private set; } = -1;
        public bool CanRequestExhibit => context.InViewingArea && !GuideOff;
        public bool CanSkipExhibit => context.InViewingArea && Exhibit == routeTarget;
        public bool Playing => narration.Playing;
        public bool Paused => narration.Paused;
        public bool Brief => preferences.Brief;
        public bool GuideOff => preferences.GlobalOff;
        public bool OptedOut => preferences.ExhibitOptedOut(Exhibit);
        public bool VadEnabled => vad.Enabled;
        public string MicrophoneStatus => vad.Status;
        public string Caption => narration.Caption;
        public bool DirectionsVisible { get; private set; }
        public float SnoozeRemaining => Mathf.Max(0f, preferences.SnoozeUntil - now);

        public event Action<int, string> VisitCompleted;
        public event Func<bool> DirectionsRequested;
        public event Action DirectionsCleared;

        public AdaptiveTourGuide(AudioSource voice, Vector3 startPosition, AdaptiveTiming timing, string eventPath, string participantCode)
        {
            Timing = timing;
            sensors = new VisitorSensorManager(Timing, startPosition);
            estimator = new VisitorContextEstimator(Timing);
            narration = new GuideInteractionManager(voice);
            this.eventPath = eventPath;
            this.participantCode = participantCode;
            now = Time.realtimeSinceStartup;
            Record("tour_start");
        }

        public bool IsNear(Vector3 position, Vector3 anchor) => sensors.Distance(position, anchor) <= Timing.Proximity;

        public void Tick(Transform view, Vector3 position, int nearby, Vector3[] anchors, Vector3[] artworks,
            int nextExhibit, float time, float dt, GuideCommand? command = null)
        {
            if (dt <= 0f) return;
            now = time;
            if (routeTarget != nextExhibit)
            {
                routeTarget = nextExhibit;
                navigationOffered = false;
                ClearDirections();
                if (Cue == GuideAction.OfferNavigation) SetCue(GuideAction.Silent, "new_route_leg");
            }
            bool entered = Exhibit < 0 && nearby >= 0;
            if (entered)
            {
                Exhibit = nearby;
                overviewOffered = detailPending = engaged = false;
                receptivity = Receptivity.Unknown;
            }

            if (Playing && !narration.Finished) lastAudioAt = now;
            bool vadWasEnabled = vad.Enabled;
            var voiceActivity = vad.Sample(now, now - lastAudioAt < 0.25f);
            signals = sensors.Sample(view, position, Exhibit >= 0 ? anchors[Exhibit] : (Vector3?)null,
                Exhibit >= 0 ? artworks[Exhibit] : Vector3.zero,
                routeTarget >= 0 ? anchors[routeTarget] : (Vector3?)null, voiceActivity, dt);
            var previous = context;
            context = estimator.Estimate(signals, Exhibit, routeTarget, vad.Enabled, dt);
            engaged |= context.Settled;
            if (vadWasEnabled && !vad.Enabled) Record("vad_unavailable");
            if (entered) Record("exhibit_entered");

            // A command sampled this frame precedes an inferred intervention.
            if (command.HasValue) Handle(command.Value);
            if (narration.Finished && context.Departure != DepartureStatus.Left)
            {
                detailPending = !narration.Detail;
                EndNarration("finished");
                VisitCompleted?.Invoke(Exhibit, "narration_finished");
            }

            var nextDecision = policy.Decide(context, preferences, Exhibit, now, Playing, Paused,
                overviewOffered, detailPending, navigationOffered, DirectionsVisible);
            bool changed = decision.Action != nextDecision.Action || decision.Reason != nextDecision.Reason ||
                previous.Attention != context.Attention || previous.Departure != context.Departure ||
                previous.Navigation != context.Navigation || previous.Social != context.Social ||
                previous.Confidence != context.Confidence || entered;
            decision = nextDecision;
            if (changed || now >= nextSample)
            {
                Record(changed ? "decision_changed" : "context_sample");
                nextSample = now + 1f;
            }
            ApplyDecision();
        }

        void ApplyDecision()
        {
            switch (decision.Action)
            {
                case GuideAction.Stop:
                    SetCue(GuideAction.Silent, decision.Reason);
                    EndNarration(decision.Reason);
                    Record("exhibit_departed");
                    if (engaged) VisitCompleted?.Invoke(Exhibit, "confirmed_departure");
                    Exhibit = -1;
                    break;
                case GuideAction.OfferOverview:
                    overviewOffered = true;
                    SetCue(GuideAction.OfferOverview, decision.Reason);
                    break;
                case GuideAction.OfferDetail:
                    detailPending = false;
                    SetCue(GuideAction.OfferDetail, decision.Reason);
                    break;
                case GuideAction.OfferNavigation:
                    navigationOffered = true;
                    SetCue(GuideAction.OfferNavigation, decision.Reason);
                    break;
                default:
                    bool dismiss = Cue == GuideAction.OfferNavigation
                        ? context.Navigation != NavigationNeed.PossibleLost
                        : !context.InViewingArea || Cue == GuideAction.OfferOverview && context.Attention == ExhibitAttention.Focused;
                    if (dismiss || decision.Action == GuideAction.Defer || preferences.GlobalOff || OptedOut)
                        SetCue(GuideAction.Silent, decision.Reason);
                    break;
            }
        }

        public void Handle(GuideCommand command)
        {
            var explicitAction = command.ToString();
            Record("user_action", explicitAction);
            switch (command)
            {
                case GuideCommand.Overview:
                case GuideCommand.Detail:
                    if (!CanRequestExhibit) break;
                    SetCue(GuideAction.Silent, "accepted_exhibit_guidance");
                    overviewOffered = true;
                    detailPending = false;
                    engaged = true;
                    receptivity = Receptivity.OptIn;
                    EndNarration("replaced_by_request");
                    bool detail = command == GuideCommand.Detail && !Brief;
                    if (narration.Start(Exhibit, detail))
                    {
                        lastAudioAt = now;
                        Record("narration_start", explicitAction, detail ? "detail" : "overview");
                    }
                    else Record("narration_unavailable", explicitAction);
                    break;
                case GuideCommand.Pause:
                    if (narration.Pause()) Record("narration_pause", explicitAction);
                    SetCue(GuideAction.Silent, "user_pause");
                    break;
                case GuideCommand.Resume:
                    if (narration.Resume()) Record("narration_resume", explicitAction);
                    break;
                case GuideCommand.Stop:
                    EndNarration("user_stop");
                    detailPending = false;
                    SetCue(GuideAction.Silent, "user_stop");
                    break;
                case GuideCommand.LessDetail:
                    preferences.LessDetail();
                    detailPending = false;
                    if (Cue == GuideAction.OfferDetail) SetCue(GuideAction.Silent, "brief_preference");
                    Record("preference_changed", explicitAction, "tour");
                    break;
                case GuideCommand.Snooze:
                    preferences.Snooze(now, Timing.SnoozeDuration);
                    SetCue(GuideAction.Silent, "tour_snoozed");
                    Record("preference_changed", explicitAction, "tour");
                    break;
                case GuideCommand.ExhibitOptOut:
                    if (Exhibit < 0) break;
                    preferences.OptOut(Exhibit);
                    EndNarration("exhibit_opt_out");
                    detailPending = false;
                    SetCue(GuideAction.Silent, "exhibit_opt_out");
                    Record("preference_changed", explicitAction, "exhibit");
                    break;
                case GuideCommand.ToggleGuide:
                    preferences.ToggleGuide();
                    if (GuideOff)
                    {
                        EndNarration("guide_off");
                        ClearDirections();
                        SetCue(GuideAction.Silent, "guide_off");
                    }
                    Record("preference_changed", explicitAction, "tour");
                    break;
                case GuideCommand.DismissCue:
                    SetCue(GuideAction.Silent, "user_dismissed");
                    break;
                case GuideCommand.RequestNavigation:
                    if (GuideOff || routeTarget < 0) break;
                    navigationOffered = true;
                    SetCue(GuideAction.Silent, "accepted_navigation");
                    DirectionsVisible = DirectionsRequested?.Invoke() == true;
                    Record(DirectionsVisible ? "navigation_shown" : "navigation_unavailable", explicitAction);
                    break;
                case GuideCommand.HideNavigation:
                    ClearDirections();
                    break;
                case GuideCommand.SkipExhibit:
                    if (!CanSkipExhibit) break;
                    EndNarration("user_skip");
                    overviewOffered = true;
                    detailPending = false;
                    SetCue(GuideAction.Silent, "user_skip");
                    VisitCompleted?.Invoke(Exhibit, "user_skip");
                    break;
                case GuideCommand.EnableVad:
                    Record(vad.Start(now) ? "vad_enabled" : "vad_unavailable", explicitAction);
                    break;
                case GuideCommand.DisableVad:
                    DisableVad("user_disabled");
                    break;
            }
        }

        void SetCue(GuideAction cue, string reason)
        {
            if (Cue == cue) return;
            if (Cue != GuideAction.Silent) Record("cue_hidden", reason, Cue.ToString());
            Cue = cue;
            if (Cue != GuideAction.Silent) Record("cue_shown", reason, Cue.ToString());
        }

        void EndNarration(string reason)
        {
            if (!Playing && !Paused) return;
            Record("narration_end", reason, narration.Detail ? "detail" : "overview");
            if (reason == "finished") Record("narration_completed", reason);
            narration.Stop();
        }

        void ClearDirections()
        {
            if (!DirectionsVisible) return;
            DirectionsVisible = false;
            DirectionsCleared?.Invoke();
            Record("navigation_hidden");
        }

        public void DisableVad(string reason)
        {
            if (!vad.Enabled) return;
            vad.Dispose();
            Record("vad_disabled", reason);
        }

        public void Dispose()
        {
            EndNarration("tour_ended");
            SetCue(GuideAction.Silent, "tour_ended");
            ClearDirections();
            DisableVad("tour_ended");
            Record("tour_end");
        }

        [Serializable]
        sealed class EventRow
        {
            public string participant, kind, exhibit_id, navigation_target_id, attention, departure, navigation, social,
                receptivity, confidence, action, reason, user_action, value;
            public Vector3 position, head_direction;
            public float time_s, distance_m, dwell_s, speed_mps, departure_s, snooze_remaining_s;
            public bool facing_exhibit, speech_active, vad_enabled, paused, brief, guide_off, exhibit_opt_out;
        }

        void Record(string kind, string reason = "", string value = "")
        {
            if (eventLogFailed) return;
            bool userCommand = kind == "user_action";
            var row = new EventRow
            {
                participant = participantCode, kind = kind, time_s = now,
                exhibit_id = Exhibit < 0 ? "" : $"exhibit_{Exhibit + 1:D2}",
                navigation_target_id = routeTarget < 0 ? "" : $"exhibit_{routeTarget + 1:D2}",
                position = signals.Position, head_direction = signals.HeadDirection, distance_m = signals.Distance,
                dwell_s = context.Dwell, speed_mps = signals.Speed, departure_s = context.AwayTime,
                facing_exhibit = signals.FacingExhibit, speech_active = context.Social == SocialActivity.Speaking,
                vad_enabled = vad.Enabled, attention = context.Attention.ToString(), departure = context.Departure.ToString(),
                navigation = userCommand && reason == nameof(GuideCommand.RequestNavigation)
                    ? NavigationNeed.ExplicitRequest.ToString() : context.Navigation.ToString(),
                social = context.Social.ToString(), confidence = context.Confidence.ToString(),
                receptivity = userCommand && (reason == nameof(GuideCommand.Overview) || reason == nameof(GuideCommand.Detail))
                    ? Receptivity.ExplicitRequest.ToString() : OptedOut ? Receptivity.OptOut.ToString() : receptivity.ToString(),
                action = (kind == "cue_shown" ? Cue : decision.Action).ToString(),
                reason = userCommand || reason.Length == 0 ? decision.Reason : reason,
                user_action = userCommand ? reason : "", value = value, paused = Paused, brief = Brief,
                guide_off = GuideOff, exhibit_opt_out = OptedOut, snooze_remaining_s = SnoozeRemaining
            };
            try { File.AppendAllText(eventPath, JsonUtility.ToJson(row) + "\n"); }
            catch (IOException e) { ReportLogFailure(e); }
            catch (UnauthorizedAccessException e) { ReportLogFailure(e); }
        }

        void ReportLogFailure(Exception error)
        {
            eventLogFailed = true;
            Debug.LogError("TempoGuide could not write adaptive events: " + error.Message);
        }
    }

    internal sealed class GuideInteractionManager
    {
        readonly AudioSource voice;
        public bool Playing { get; private set; }
        public bool Paused { get; private set; }
        public bool Detail { get; private set; }
        public bool Finished => Playing && !voice.isPlaying;
        public string Caption { get; private set; } = "";

        public GuideInteractionManager(AudioSource voice) => this.voice = voice;

        public bool Start(int exhibit, bool detail)
        {
            string asset = $"StudyNarration/{exhibit}_{(detail ? "detail" : "intro")}";
            voice.clip = Resources.Load<AudioClip>(asset);
            if (voice.clip == null) return false;
            Caption = Resources.Load<TextAsset>(asset + "_script")?.text.Trim() ?? "";
            Detail = detail;
            voice.Play();
            Playing = true;
            return true;
        }

        public bool Pause()
        {
            if (!Playing || Finished) return false;
            voice.Pause();
            Playing = false;
            Paused = true;
            return true;
        }

        public bool Resume()
        {
            if (!Paused) return false;
            voice.UnPause();
            Paused = false;
            Playing = true;
            return true;
        }

        public void Stop()
        {
            voice.Stop();
            voice.clip = null;
            Playing = Paused = false;
            Caption = "";
        }
    }
}
