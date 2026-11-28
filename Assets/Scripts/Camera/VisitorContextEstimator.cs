using UnityEngine;

namespace TempoGuide
{
    // The desktop gallery's original 12-unit viewing radius represents about two metres.
    [System.Serializable]
    internal sealed class AdaptiveTiming
    {
        [Min(0.01f)] public float UnitsPerMetre = 6f;
        public float Proximity = 2f;
        public float ExitProximity = 2.4f;
        public float FacingAngle = 35f;
        public float SettledSpeed = 0.25f;
        [Min(0.01f)] public float SpeedWindow = 0.35f;
        public float DirectionDwell = 3f;
        public float FocusedDwell = 8f;
        public float DepartureCandidate = 3f;
        public float ConfirmedDeparture = 8f;
        public float DepartureWrapUpMax = 2f;
        public float NavigationWindow = 15f;
        public float NavigationProgress = 1.5f;
        public float RouteTurnAngle = 120f;
        public float ViewSweepAngle = 75f;
        public int NavigationChanges = 2;
        public float SpeechOn = 0.5f;
        public float SpeechOff = 2f;
        public float SnoozeDuration = 60f;
    }

    internal enum ExhibitAttention { Exploring, Approaching, Focused, Leaving }
    internal enum DepartureStatus { Away, AtExhibit, PossiblyLeaving, Left }
    internal enum NavigationNeed { Normal, PossibleLost, ExplicitRequest }
    internal enum SocialActivity { Quiet, Speaking }
    internal enum Receptivity { Unknown, OptIn, OptOut, ExplicitRequest }
    internal enum Confidence { Low, Medium, High }

    internal struct VisitorSignals
    {
        public Vector3 Position;
        public Vector3 HeadDirection;
        public Vector3 TravelDirection;
        public float Distance;
        public float Speed;
        public float RouteDistance;
        public bool FacingExhibit;
        public bool VoiceActivity;
    }

    internal sealed class VisitorSensorManager
    {
        readonly AdaptiveTiming timing;
        Vector3 previousPosition;
        float speed;

        public VisitorSensorManager(AdaptiveTiming timing, Vector3 startPosition)
        {
            this.timing = timing;
            previousPosition = startPosition;
        }

        public float Distance(Vector3 from, Vector3 to) =>
            Vector3.ProjectOnPlane(to - from, Vector3.up).magnitude / timing.UnitsPerMetre;

        public VisitorSignals Sample(Transform view, Vector3 position, Vector3? anchor, Vector3 artwork,
            Vector3? destination, bool voiceActivity, float dt)
        {
            var movement = Vector3.ProjectOnPlane(position - previousPosition, Vector3.up);
            previousPosition = position;
            float currentSpeed = movement.magnitude / (timing.UnitsPerMetre * dt);
            speed = Mathf.Lerp(speed, currentSpeed, 1f - Mathf.Exp(-dt / timing.SpeedWindow));
            return new VisitorSignals
            {
                Position = position,
                HeadDirection = view.forward,
                TravelDirection = currentSpeed > timing.SettledSpeed ? movement.normalized : Vector3.zero,
                Distance = anchor.HasValue ? Distance(position, anchor.Value) : -1f,
                Speed = speed,
                RouteDistance = destination.HasValue ? Distance(position, destination.Value) : -1f,
                FacingExhibit = anchor.HasValue &&
                    Vector3.Angle(view.forward, artwork - view.position) <= timing.FacingAngle,
                VoiceActivity = voiceActivity
            };
        }
    }

    internal struct VisitorContext
    {
        public ExhibitAttention Attention;
        public DepartureStatus Departure;
        public NavigationNeed Navigation;
        public SocialActivity Social;
        public Confidence Confidence;
        public bool InViewingArea;
        public bool Settled;
        public float Dwell;
        public float AwayTime;
    }

    internal sealed class VisitorContextEstimator
    {
        readonly AdaptiveTiming timing;
        int exhibit = -1;
        int destination = -1;
        float dwell, away, voiceRun, quietRun;
        bool speaking;
        float routeTime, routeStartDistance;
        int reversals, sweeps;
        Vector3 travelHeading, viewHeading;
        bool moved;

        public VisitorContextEstimator(AdaptiveTiming timing) => this.timing = timing;

        public VisitorContext Estimate(VisitorSignals signals, int currentExhibit, int routeTarget, bool vadEnabled, float dt)
        {
            if (currentExhibit != exhibit)
            {
                exhibit = currentExhibit;
                dwell = away = 0f;
            }

            bool inArea = exhibit >= 0 && signals.Distance <= timing.Proximity;
            bool settled = inArea && signals.FacingExhibit && signals.Speed <= timing.SettledSpeed;
            dwell = settled ? dwell + dt : 0f;
            away = exhibit >= 0 && signals.Distance > timing.ExitProximity ? away + dt : 0f;
            var departure = exhibit < 0 ? DepartureStatus.Away : DepartureStatus.AtExhibit;
            if (away >= timing.ConfirmedDeparture) departure = DepartureStatus.Left;
            else if (away >= timing.DepartureCandidate) departure = DepartureStatus.PossiblyLeaving;

            var attention = ExhibitAttention.Exploring;
            if (departure == DepartureStatus.Left || departure == DepartureStatus.PossiblyLeaving)
                attention = ExhibitAttention.Leaving;
            else if (dwell >= timing.FocusedDwell) attention = ExhibitAttention.Focused;
            else if (inArea) attention = ExhibitAttention.Approaching;

            UpdateSocial(signals.VoiceActivity, vadEnabled, dt);
            var navigation = EstimateNavigation(signals, routeTarget, exhibit < 0, dt);
            return new VisitorContext
            {
                Attention = attention,
                Departure = departure,
                Navigation = navigation,
                Social = speaking ? SocialActivity.Speaking : SocialActivity.Quiet,
                Confidence = departure == DepartureStatus.Left || settled && dwell >= timing.DirectionDwell ? Confidence.High :
                    inArea || departure == DepartureStatus.PossiblyLeaving || navigation == NavigationNeed.PossibleLost || speaking
                        ? Confidence.Medium : Confidence.Low,
                InViewingArea = inArea,
                Settled = settled && dwell >= timing.DirectionDwell,
                Dwell = dwell,
                AwayTime = away
            };
        }

        void UpdateSocial(bool voiceActivity, bool enabled, float dt)
        {
            if (!enabled)
            {
                speaking = false;
                voiceRun = quietRun = 0f;
                return;
            }
            voiceRun = voiceActivity ? voiceRun + dt : 0f;
            quietRun = voiceActivity ? 0f : quietRun + dt;
            if (voiceRun >= timing.SpeechOn) speaking = true;
            if (quietRun >= timing.SpeechOff) speaking = false;
        }

        NavigationNeed EstimateNavigation(VisitorSignals signals, int routeTarget, bool betweenExhibits, float dt)
        {
            var heading = Vector3.ProjectOnPlane(signals.HeadDirection, Vector3.up);
            if (routeTarget < 0 || routeTarget != destination || !betweenExhibits ||
                routeStartDistance - signals.RouteDistance >= timing.NavigationProgress)
            {
                destination = routeTarget;
                routeStartDistance = signals.RouteDistance;
                routeTime = 0f;
                travelHeading = Vector3.zero;
                viewHeading = heading;
                reversals = sweeps = 0;
                moved = false;
                return NavigationNeed.Normal;
            }

            routeTime += dt;
            if (signals.TravelDirection != Vector3.zero)
            {
                moved = true;
                if (travelHeading != Vector3.zero &&
                    Vector3.Angle(signals.TravelDirection, travelHeading) >= timing.RouteTurnAngle) reversals++;
                travelHeading = signals.TravelDirection;
            }
            if (Vector3.Angle(heading, viewHeading) >= timing.ViewSweepAngle)
            {
                sweeps++;
                viewHeading = heading;
            }

            // Slow progress requires corroboration from backtracking or repeated reorientation while navigating.
            if (routeTime >= timing.NavigationWindow && moved &&
                (reversals >= timing.NavigationChanges || sweeps >= timing.NavigationChanges))
                return NavigationNeed.PossibleLost;
            // Age old evidence out so an early glance cannot corroborate a much later pause.
            if (routeTime >= timing.NavigationWindow)
            {
                routeTime = 0f;
                routeStartDistance = signals.RouteDistance;
                reversals = sweeps = 0;
                moved = false;
            }
            return NavigationNeed.Normal;
        }
    }
}
