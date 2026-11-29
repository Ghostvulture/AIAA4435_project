using System;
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
        readonly StudyEventLog eventLog;
        readonly bool experimentalFeatures;
        VisitorSignals signals;
        VisitorContext context;
        GuideDecision decision;
        float now, nextSample, lastAudioAt = float.NegativeInfinity;
        int routeTarget = -1;
        int narrationExhibit = -1;
        float narrationAway;
        bool overviewOffered, detailPending, navigationOffered;
        Receptivity receptivity;

        public AdaptiveTiming Timing { get; }
        public GuideAction Cue { get; private set; }
        public int Exhibit { get; private set; } = -1;
        public bool CanRequestExhibit => context.InViewingArea && !GuideOff;
        public bool Playing => narration.Playing;
        public bool Paused => narration.Paused;
        public bool WrappingUp { get; private set; }
        public bool Brief => preferences.Brief;
        public bool GuideOff => preferences.GlobalOff;
        public bool OptedOut => preferences.ExhibitOptedOut(Exhibit);
        public bool VadEnabled => vad.Enabled;
        public string MicrophoneStatus => vad.Status;
        public string Caption => narration.Caption;
        public bool DirectionsVisible { get; private set; }
        public float SnoozeRemaining => Mathf.Max(0f, preferences.SnoozeUntil - now);

        public event Func<bool> DirectionsRequested;
        public event Action DirectionsCleared;

        public AdaptiveTourGuide(AudioSource voice, Vector3 startPosition, AdaptiveTiming timing, StudyEventLog eventLog,
            bool experimentalFeatures)
        {
            Timing = timing;
            sensors = new VisitorSensorManager(Timing, startPosition);
            estimator = new VisitorContextEstimator(Timing);
            narration = new GuideInteractionManager(voice);
            this.eventLog = eventLog;
            this.experimentalFeatures = experimentalFeatures;
            now = Time.realtimeSinceStartup;
        }

        public void Tick(Transform view, Vector3 position, int nearby, Vector3[] anchors, Vector3[] artworks,
            int nextExhibit, float time, float dt, GuideCommand? command = null)
        {
            if (dt <= 0f) return;
            now = time;
            if (routeTarget != nextExhibit)
            {
                ClearDirections("route_advanced");
                routeTarget = nextExhibit;
                navigationOffered = false;
                if (Cue == GuideAction.OfferNavigation) SetCue(GuideAction.Silent, "new_route_leg");
            }
            if (nearby >= 0 && nearby == routeTarget) ClearDirections("target_reached");
            bool entered = nearby >= 0 && Exhibit != nearby;
            if (entered)
            {
                SetCue(GuideAction.Silent, "entered_other_exhibit");
                if (Exhibit >= 0) Record("exhibit_departed", "entered_other_exhibit");
                Exhibit = nearby;
                overviewOffered = detailPending = false;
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
            if (!experimentalFeatures) context.Navigation = NavigationNeed.Normal;
            if (vadWasEnabled && !vad.Enabled) Record("vad_unavailable");
            if (entered) Record("exhibit_entered", "entered_viewing_area");

            // A command sampled this frame precedes an inferred intervention.
            if (command.HasValue) Handle(command.Value);
            UpdateNarration(position, anchors, dt);

            var nextDecision = policy.Decide(context, preferences, Exhibit, now, Playing, Paused,
                overviewOffered, detailPending, navigationOffered, DirectionsVisible);
            bool changed = decision.Action != nextDecision.Action || decision.Reason != nextDecision.Reason ||
                previous.Attention != context.Attention || previous.Departure != context.Departure ||
                previous.Navigation != context.Navigation || previous.Social != context.Social ||
                previous.Confidence != context.Confidence || entered;
            decision = nextDecision;
            if (changed || now >= nextSample)
            {
                Record(changed ? "decision_changed" : "context_sample", decision.Reason);
                nextSample = now + 1f;
            }
            ApplyDecision();
        }

        // Track departure from the artwork that owns the audio even if the visitor
        // briefly enters another viewing zone. Explicit playback requests still take priority.
        void UpdateNarration(Vector3 position, Vector3[] anchors, float dt)
        {
            if (narrationExhibit < 0) return;
            if (WrappingUp)
            {
                if (narration.UpdateWrapUp()) EndNarration("confirmed_departure");
                return;
            }
            if (narration.Finished)
            {
                detailPending = !narration.Detail && Exhibit == narrationExhibit && context.InViewingArea;
                EndNarration("finished");
                return;
            }
            narrationAway = sensors.Distance(position, anchors[narrationExhibit]) > Timing.ExitProximity
                ? narrationAway + dt : 0f;
            if (narrationAway < Timing.ConfirmedDeparture) return;
            var wrapUp = narration.BeginWrapUp(Timing.DepartureWrapUpMax);
            if (wrapUp.Remaining <= 0f) { EndNarration("confirmed_departure"); return; }
            WrappingUp = true;
            Record("narration_wrap_up", wrapUp.Boundary, narration.Detail ? "detail" : "overview",
                exhibitOverride: narrationExhibit, audioSeconds: wrapUp.Remaining);
        }

        void ApplyDecision()
        {
            switch (decision.Action)
            {
                case GuideAction.Stop:
                    SetCue(GuideAction.Silent, decision.Reason);
                    Record("exhibit_departed", decision.Reason);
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
                    receptivity = Receptivity.OptIn;
                    EndNarration("replaced_by_request");
                    bool detail = command == GuideCommand.Detail && !Brief;
                    if (narration.Start(Exhibit, detail))
                    {
                        narrationExhibit = Exhibit;
                        narrationAway = 0f;
                        lastAudioAt = now;
                        Record("narration_start", explicitAction, detail ? "detail" : "overview", "request", "speech");
                    }
                    else Record("narration_unavailable", explicitAction);
                    break;
                case GuideCommand.Pause:
                    if (WrappingUp) EndNarration("user_pause_during_wrap_up");
                    else if (narration.Pause()) Record("narration_pause", explicitAction);
                    SetCue(GuideAction.Silent, "user_pause");
                    break;
                case GuideCommand.Resume:
                    if (narration.Resume()) Record("narration_resume", explicitAction);
                    break;
                case GuideCommand.Stop:
                    EndNarration("user_stop");
                    if (context.InViewingArea) overviewOffered = true;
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
                    if (experimentalFeatures) EndNarration("exhibit_opt_out");
                    detailPending = false;
                    SetCue(GuideAction.Silent, "exhibit_opt_out");
                    Record("preference_changed", explicitAction, "exhibit");
                    break;
                case GuideCommand.ToggleGuide:
                    preferences.ToggleGuide();
                    if (GuideOff)
                    {
                        EndNarration("guide_off");
                        ClearDirections("guide_off");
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
                    Record(DirectionsVisible ? "navigation_shown" : "navigation_unavailable", explicitAction,
                        "navigation", "request", DirectionsVisible ? "visual" : "");
                    break;
                case GuideCommand.HideNavigation:
                    ClearDirections("user_request");
                    break;
                case GuideCommand.SkipExhibit:
                    if (!context.InViewingArea) break;
                    EndNarration("user_skip");
                    overviewOffered = true;
                    detailPending = false;
                    SetCue(GuideAction.Silent, "user_skip");
                    break;
                case GuideCommand.EnableVad:
                    if (!experimentalFeatures) break;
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
            if (Cue != GuideAction.Silent) Record("cue_shown", reason, Cue.ToString(), "automatic", "visual");
        }

        void EndNarration(string reason)
        {
            if (!Playing && !Paused) return;
            Record("narration_end", reason, narration.Detail ? "detail" : "overview",
                exhibitOverride: narrationExhibit, playedSeconds: narration.PlayedSeconds);
            if (reason == "finished") Record("narration_completed", reason, exhibitOverride: narrationExhibit);
            narration.Stop();
            narrationExhibit = -1;
            WrappingUp = false;
        }

        void ClearDirections(string reason)
        {
            if (!DirectionsVisible) return;
            DirectionsVisible = false;
            DirectionsCleared?.Invoke();
            Record("navigation_hidden", reason);
        }

        public void HideDirections(string reason) => ClearDirections(reason);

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
            ClearDirections("tour_ended");
            DisableVad("tour_ended");
        }

        void Record(string kind, string reason = "", string value = "", string origin = "", string channel = "",
            int? exhibitOverride = null, float audioSeconds = 0f, float playedSeconds = 0f)
        {
            if (eventLog == null) return; // Familiarization uses the same policy without collecting participant data.
            bool userCommand = kind == "user_action";
            eventLog.Write(new StudyEvent
            {
                kind = kind, origin = origin, channel = channel, context_valid = true,
                exhibit_id = StudyEventLog.ExhibitId(exhibitOverride ?? Exhibit), navigation_target_id = StudyEventLog.ExhibitId(routeTarget),
                audio_asset = kind == "narration_start" || kind == "narration_wrap_up" || kind == "narration_end" ? narration.Asset : "",
                audio_seconds = kind == "narration_start" ? narration.Duration : audioSeconds,
                played_seconds = playedSeconds,
                position = signals.Position, head_direction = signals.HeadDirection, distance_m = signals.Distance,
                dwell_s = context.Dwell, speed_mps = signals.Speed, departure_s = context.AwayTime,
                route_distance_m = signals.RouteDistance, voice_activity = signals.VoiceActivity,
                facing_exhibit = signals.FacingExhibit, speech_active = context.Social == SocialActivity.Speaking,
                vad_enabled = vad.Enabled, attention = context.Attention.ToString(), departure = context.Departure.ToString(),
                navigation = userCommand && reason == nameof(GuideCommand.RequestNavigation)
                    ? NavigationNeed.ExplicitRequest.ToString() : context.Navigation.ToString(),
                social = context.Social.ToString(), confidence = context.Confidence.ToString(),
                receptivity = userCommand && (reason == nameof(GuideCommand.Overview) || reason == nameof(GuideCommand.Detail))
                    ? Receptivity.ExplicitRequest.ToString() : OptedOut ? Receptivity.OptOut.ToString() : receptivity.ToString(),
                action = (kind == "cue_shown" ? Cue : decision.Action).ToString(),
                reason = reason,
                user_action = userCommand ? reason : "", value = value, paused = Paused, brief = Brief,
                guide_off = GuideOff, exhibit_opt_out = OptedOut, snooze_remaining_s = SnoozeRemaining
            });
        }
    }

    internal sealed class GuideInteractionManager
    {
        readonly AudioSource voice;
        double fadeStart, scheduledStop;
        double played, resumedAt;
        float originalVolume;
        bool fading;
        public bool Playing { get; private set; }
        public bool Paused { get; private set; }
        public bool Detail { get; private set; }
        public bool Finished => Playing && !voice.isPlaying;
        public string Caption { get; private set; } = "";
        public string Asset { get; private set; } = "";
        public float Duration => voice.clip != null ? voice.clip.length : 0f;
        public float PlayedSeconds
        {
            get
            {
                double end = scheduledStop > 0 ? Math.Min(scheduledStop, AudioSettings.dspTime) : AudioSettings.dspTime;
                return Mathf.Clamp((float)(played + (Playing ? Math.Max(0, end - resumedAt) : 0)), 0f, Duration);
            }
        }

        public GuideInteractionManager(AudioSource voice) => this.voice = voice;

        public static string ResourceKey(int exhibit, bool detail) => exhibit == 9
            ? $"StudyPractice/{(detail ? "detail" : "intro")}"
            : $"StudyNarration/{exhibit}_{(detail ? "detail" : "intro")}";

        public bool Start(int exhibit, bool detail)
        {
            Asset = ResourceKey(exhibit, detail);
            voice.clip = Resources.Load<AudioClip>(Asset);
            if (voice.clip == null) return false;
            Caption = Resources.Load<TextAsset>(Asset + "_script")?.text.Trim() ?? "";
            Detail = detail;
            played = 0;
            resumedAt = AudioSettings.dspTime;
            voice.Play();
            Playing = true;
            return true;
        }

        public bool Pause()
        {
            if (!Playing || Finished) return false;
            played = PlayedSeconds;
            voice.Pause();
            Playing = false;
            Paused = true;
            return true;
        }

        public bool Resume()
        {
            if (!Paused) return false;
            resumedAt = AudioSettings.dspTime;
            voice.UnPause();
            Paused = false;
            Playing = true;
            return true;
        }

        public NarrationWrapUp BeginWrapUp(float maximum)
        {
            if (!Playing || Finished || maximum <= 0f) return default;
            float position = (float)voice.timeSamples / voice.clip.frequency;
            var wrapUp = NarrationWrapUp.Plan(Asset, position, Duration, maximum);
            if (wrapUp.Remaining <= 0f) return default;

            fadeStart = AudioSettings.dspTime;
            scheduledStop = fadeStart + wrapUp.Remaining;
            if (wrapUp.Boundary != "clip_end") voice.SetScheduledEndTime(scheduledStop);
            fading = wrapUp.Fade;
            originalVolume = voice.volume;
            return wrapUp;
        }

        public bool UpdateWrapUp()
        {
            if (Finished) return true;
            double clock = AudioSettings.dspTime;
            if (clock >= scheduledStop) return true;
            if (fading) voice.volume = originalVolume * (1f - (float)((clock - fadeStart) / (scheduledStop - fadeStart)));
            return false;
        }

        public void Stop()
        {
            if (voice != null)
            {
                voice.Stop();
                voice.clip = null;
                if (fading) voice.volume = originalVolume;
            }
            fading = false;
            scheduledStop = 0;
            Playing = Paused = false;
            Caption = "";
        }
    }
}
