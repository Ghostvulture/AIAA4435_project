using System.Collections.Generic;

namespace TempoGuide
{
    internal enum GuideAction { Silent, OfferOverview, OfferDetail, OfferNavigation, Defer, Stop }
    internal enum GuideCommand { Overview, Detail, Pause, Resume, Stop, LessDetail, Snooze, ExhibitOptOut, ToggleGuide,
        DismissCue, RequestNavigation, HideNavigation, SkipExhibit, EnableVad, DisableVad }

    internal readonly struct GuideDecision
    {
        public readonly GuideAction Action;
        public readonly string Reason;

        public GuideDecision(GuideAction action, string reason)
        {
            Action = action;
            Reason = reason;
        }
    }

    internal sealed class PreferenceManager
    {
        readonly HashSet<int> optedOut = new HashSet<int>();

        public bool GlobalOff { get; private set; }
        public bool Brief { get; private set; }
        public float SnoozeUntil { get; private set; }

        public bool ExhibitOptedOut(int exhibit) => optedOut.Contains(exhibit);
        public bool Snoozed(float now) => now < SnoozeUntil;
        public void OptOut(int exhibit) => optedOut.Add(exhibit);
        public void LessDetail() => Brief = true;
        public void Snooze(float now, float duration) => SnoozeUntil = now + duration;
        public void ToggleGuide() => GlobalOff = !GlobalOff;
    }

    internal sealed class AdaptivePolicyEngine
    {
        public GuideDecision Decide(VisitorContext context, PreferenceManager preferences, int exhibit, float now,
            bool playing, bool paused, bool overviewOffered, bool detailPending, bool navigationOffered, bool navigationVisible)
        {
            // Confirmed departure ends even a paused clip, including during social activity or snooze.
            if (context.Departure == DepartureStatus.Left)
                return new GuideDecision(GuideAction.Stop, "confirmed_departure");
            if (preferences.GlobalOff) return new GuideDecision(GuideAction.Silent, "guide_off");
            if (preferences.ExhibitOptedOut(exhibit)) return new GuideDecision(GuideAction.Silent, "exhibit_opt_out");
            if (preferences.Snoozed(now)) return new GuideDecision(GuideAction.Defer, "tour_snoozed");
            if (paused) return new GuideDecision(GuideAction.Defer, "narration_paused");
            if (context.Social == SocialActivity.Speaking) return new GuideDecision(GuideAction.Defer, "speech_activity");
            if (playing) return new GuideDecision(GuideAction.Silent, "requested_narration_in_progress");
            if (context.Departure == DepartureStatus.PossiblyLeaving)
                return new GuideDecision(GuideAction.Defer, "possible_departure");
            if (context.InViewingArea && detailPending && !preferences.Brief)
                return new GuideDecision(GuideAction.OfferDetail, "overview_completed");
            if (context.Attention == ExhibitAttention.Focused)
                return new GuideDecision(GuideAction.Silent, "focused_viewing_default_silent");
            if (context.Settled && !overviewOffered)
                return new GuideDecision(GuideAction.OfferOverview, "stable_exhibit_arrival");
            if (context.Navigation == NavigationNeed.PossibleLost && !navigationOffered && !navigationVisible)
                return new GuideDecision(GuideAction.OfferNavigation, "slow_progress_and_direction_changes");
            return new GuideDecision(GuideAction.Silent, "available_on_request");
        }
    }
}
