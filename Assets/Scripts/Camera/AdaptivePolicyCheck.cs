using System;
using UnityEngine;

namespace TempoGuide
{
    internal static class AdaptivePolicyCheck
    {
        public static bool Run()
        {
            try
            {
                CheckContextAndPreferences();
                CheckNavigation();
                CheckWrapUp();
                Debug.Log("ADAPTIVE_POLICY_CHECK_OK: arrival, focus, social hysteresis, departure, navigation, preferences and narration wrap-up");
                return true;
            }
            catch (InvalidOperationException error)
            {
                Debug.LogError(error.Message);
                return false;
            }
        }

        // These checks use simulated time and voice activity so no input device or recording is needed.
        static void CheckContextAndPreferences()
        {
            var estimator = new VisitorContextEstimator(new AdaptiveTiming());
            var policy = new AdaptivePolicyEngine();
            var preferences = new PreferenceManager();
            var signals = new VisitorSignals { Distance = 1.8f, HeadDirection = Vector3.forward, FacingExhibit = true };
            GuideDecision Decide(VisitorContext context, bool offered = false, bool detail = false, bool paused = false,
                int exhibit = 0, float now = 0f) =>
                policy.Decide(context, preferences, exhibit, now, false, paused, offered, detail, false, false);

            signals.Speed = 1.0f;
            var context = estimator.Estimate(signals, 0, 0, false, 4f);
            Require(Decide(context).Action == GuideAction.Silent, "passing an exhibit remains silent");
            signals.Speed = 0f;
            context = estimator.Estimate(signals, 0, 0, false, 3f);
            Require(Decide(context).Action == GuideAction.OfferOverview, "stable arrival offers an overview");
            Require(Decide(context, offered: true).Action == GuideAction.Silent, "only one overview cue per visit");
            context = estimator.Estimate(signals, 0, 0, false, 5f);
            Require(context.Attention == ExhibitAttention.Focused && Decide(context).Action == GuideAction.Silent,
                "focused viewing stays silent even with no previous offer");
            Require(Decide(context, detail: true).Action == GuideAction.OfferDetail, "a completed overview allows a silent detail cue");
            Require(Decide(context, paused: true, detail: true).Action == GuideAction.Defer, "paused narration defers prompts");

            signals.VoiceActivity = true;
            context = estimator.Estimate(signals, 0, 0, true, 0.25f);
            Require(context.Social == SocialActivity.Quiet, "short audio does not trigger speech activity");
            context = estimator.Estimate(signals, 0, 0, true, 0.25f);
            Require(Decide(context, detail: true).Reason == "speech_activity", "speech activity defers the detail cue");
            signals.VoiceActivity = false;
            context = estimator.Estimate(signals, 0, 0, true, 1.5f);
            Require(context.Social == SocialActivity.Speaking, "brief quiet does not clear speech activity");
            context = estimator.Estimate(signals, 0, 0, true, 0.5f);
            Require(context.Social == SocialActivity.Quiet, "sustained quiet clears speech activity");

            preferences.Snooze(0f, 60f);
            Require(Decide(context, detail: true, now: 59f).Reason == "tour_snoozed", "snooze persists until expiry");
            Require(Decide(context, detail: true, now: 60f).Action == GuideAction.OfferDetail, "snooze expires");
            preferences.OptOut(0);
            Require(Decide(context, detail: true, now: 60f).Reason == "exhibit_opt_out", "exhibit opt-out persists");
            Require(Decide(context, detail: true, now: 60f, exhibit: 1).Action == GuideAction.OfferDetail, "opt-out is exhibit scoped");
            preferences.LessDetail();
            Require(Decide(context, detail: true, now: 60f, exhibit: 1).Action == GuideAction.Silent, "brief preference applies across exhibits");

            signals.FacingExhibit = false;
            signals.Distance = 2.3f;
            context = estimator.Estimate(signals, 0, 0, false, 10f);
            Require(context.Departure == DepartureStatus.AtExhibit, "a head turn and boundary jitter preserve the visit");
            signals.Distance = 3f;
            context = estimator.Estimate(signals, 0, 0, false, 3f);
            Require(context.Departure == DepartureStatus.PossiblyLeaving, "departure needs sustained distance");
            signals.Distance = 2f;
            context = estimator.Estimate(signals, 0, 0, false, 1f);
            Require(context.Departure == DepartureStatus.AtExhibit, "returning cancels departure");
            signals.Distance = 3f;
            context = estimator.Estimate(signals, 0, 0, true, 7f);
            Require(context.Departure == DepartureStatus.PossiblyLeaving, "earlier excursions do not accumulate");
            signals.VoiceActivity = true;
            context = estimator.Estimate(signals, 0, 0, true, 1f);
            Require(Decide(context).Action == GuideAction.Stop, "confirmed departure stops even with social and preference suppression");
        }

        static void CheckNavigation()
        {
            var estimator = new VisitorContextEstimator(new AdaptiveTiming());
            var signals = new VisitorSignals { RouteDistance = 10f, HeadDirection = Vector3.forward };
            estimator.Estimate(signals, -1, 0, false, 1f);
            var context = estimator.Estimate(signals, -1, 0, false, 16f);
            Require(context.Navigation == NavigationNeed.Normal, "standing still alone is not possible lost");

            signals.TravelDirection = Vector3.forward;
            estimator.Estimate(signals, -1, 0, false, 5f);
            signals.TravelDirection = Vector3.back;
            estimator.Estimate(signals, -1, 0, false, 5f);
            signals.TravelDirection = Vector3.forward;
            context = estimator.Estimate(signals, -1, 0, false, 5f);
            Require(context.Navigation == NavigationNeed.PossibleLost, "slow progress and backtracking corroborate possible lost");
            var policy = new AdaptivePolicyEngine();
            var preferences = new PreferenceManager();
            Require(policy.Decide(context, preferences, -1, 0f, false, false, false, false, false, false).Action ==
                GuideAction.OfferNavigation, "possible lost offers silent directions");
            var duringConversation = context;
            duringConversation.Social = SocialActivity.Speaking;
            Require(policy.Decide(duringConversation, preferences, -1, 0f, false, false, false, false, false, false).Reason ==
                "speech_activity", "speech activity wins over inferred navigation need");
            Require(policy.Decide(context, preferences, -1, 0f, false, false, false, false, true, false).Action ==
                GuideAction.Silent, "navigation is offered once per route leg");
            signals.RouteDistance = 7f;
            context = estimator.Estimate(signals, -1, 0, false, 1f);
            Require(context.Navigation == NavigationNeed.Normal, "progress clears navigation uncertainty");
        }

        static void CheckWrapUp()
        {
            var stops = new NarrationWrapUp.Stops { Sentence = new[] { 5f }, Pause = new[] { 4f } };
            var sentence = NarrationWrapUp.Plan(stops, 3.25f, 12f, 2f);
            Require(sentence.Boundary == "sentence_end" && Mathf.Approximately(sentence.Remaining, 1.75f),
                "wrap-up prefers the sentence end within the time limit");
            Require(NarrationWrapUp.Plan(stops, 3.25f, 12f, 1f).Boundary == "speech_pause",
                "a nearby pause can finish a long sentence early");
            Require(NarrationWrapUp.Plan(stops, 3.97f, 12f, 2f).Boundary == "speech_pause",
                "an imminent pause can stop the transition to the next sentence");
            var fade = NarrationWrapUp.Plan(stops, 7f, 12f, 2f);
            Require(fade.Fade && Mathf.Approximately(fade.Remaining, 1f), "wrap-up fades over one second without a nearby boundary");
            Require(Mathf.Approximately(NarrationWrapUp.Plan(stops, 6f, 12f, 0.4f).Remaining, 0.4f),
                "a shorter wrap-up limit also bounds the fade");
            Require(NarrationWrapUp.Plan(stops, 11.5f, 12f, 2f).Boundary == "clip_end", "the final phrase can reach the clip end");
            Require(NarrationWrapUp.Plan(stops, 3.25f, 12f, 0f).Remaining == 0f, "zero wrap-up limit stops immediately");
        }

        static void Require(bool condition, string behavior)
        {
            if (!condition) throw new InvalidOperationException("Adaptive check failed: " + behavior);
        }
    }
}
