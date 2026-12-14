using System;
using UnityEngine;

namespace DollFight
{
    /// <summary>Stable, unscaled-time combat framing layered below the existing impact shake.</summary>
    public sealed class DuelCameraDirector : IDisposable
    {
        const float ImpactSeconds = .15f;
        internal const float RoundKnockoutSeconds = .45f, MatchKnockoutSeconds = .78f, KnockoutRate = .28f;
        readonly DollFightDemo demo;
        readonly Camera camera;
        readonly DuelFeedback feedback;
        Vector3 basePosition, baseFocus, position, focus, initialMiddle;
        Quaternion baseRotation;
        float baseFov, baseSeparation, fov, impactAge = ImpactSeconds, impactFov, knockoutAge = -1;
        float airborne;
        static readonly int[] FrameAnchors = { 4, 7, 10, 13, 14, 17, 18 };
        int loser = -1, presentedRound = -1;
        bool captured, slowActive, matchKnockout;
        float previousTimeScale = 1, lastAppliedTimeScale = 1;

        internal bool ShowingRoundKnockout => !matchKnockout && knockoutAge >= 0 && knockoutAge < RoundKnockoutSeconds;

        public DuelCameraDirector(DollFightDemo owner, DuelFeedback events)
        {
            demo = owner ?? throw new ArgumentNullException(nameof(owner));
            camera = owner.MainCamera != null ? owner.MainCamera : throw new ArgumentNullException(nameof(owner.MainCamera));
            feedback = events;
            if (feedback == null) return;
            feedback.Impacted += OnImpact;
            feedback.Cleared += OnCleared;
        }

        void Capture()
        {
            var one = demo.Actors[0].Bones[0].position;
            var two = demo.Actors[1].Bones[0].position;
            Vector3 middle = (one + two) * .5f;
            basePosition = position = camera.transform.position;
            baseRotation = camera.transform.rotation;
            baseFov = fov = camera.fieldOfView;
            Vector3 forward = baseRotation * Vector3.forward;
            float depth = Mathf.Max(.1f, Vector3.Dot(middle - basePosition, forward));
            baseFocus = focus = basePosition + forward * depth;
            baseSeparation = Horizontal(one - two).magnitude;
            initialMiddle = middle;
            captured = true;
        }

        public void Tick()
        {
            if (demo.Actors == null || demo.Actors.Length != 2 || demo.Actors[0] == null || demo.Actors[1] == null ||
                !demo.EnvironmentReady) return;
            if (!captured) Capture();
            float dt = Mathf.Min(Time.unscaledDeltaTime, .05f);
            UpdateKnockout(Time.unscaledDeltaTime);
            impactAge = Mathf.Min(ImpactSeconds, impactAge + dt);

            Vector3 one = demo.Actors[0].Bones[0].position;
            Vector3 two = demo.Actors[1].Bones[0].position;
            Vector3 middle = (one + two) * .5f;
            float lift = Mathf.Max(AirborneHeight(demo.Actors[0]), AirborneHeight(demo.Actors[1]));
            float airTarget = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.045f, .27f, lift));
            // Open quickly on takeoff, but avoid pumping on small steps and landing jitter.
            airborne = Mathf.Lerp(airborne, airTarget, 1 - Mathf.Exp(-dt * (airTarget > airborne ? 20 : 5)));
            // The captured focus already contains each scan's hand-authored vertical framing.
            // Follow floor displacement and only a small amount of aerial hip motion.
            Vector3 follow = Horizontal(middle - initialMiddle);
            follow.y = Mathf.Clamp((middle.y - initialMiddle.y) * .18f, -.08f, .18f);
            float separation = Horizontal(one - two).magnitude;
            float spread = Mathf.Clamp(separation - baseSeparation, -1.4f, 3.5f);
            Vector3 back = -(baseRotation * Vector3.forward);
            float dolly = Mathf.Clamp(spread * .38f, -.14f, 1.25f) + .22f * airborne;
            Vector3 desiredPosition = basePosition + follow * .68f + back * dolly;
            Vector3 desiredFocus = baseFocus + follow * .55f + Vector3.up * (.13f * airborne);
            float desiredFov = CombatLens(baseFov, separation, airborne);

            float push = 0;
            if (knockoutAge >= 0)
            {
                push = Mathf.SmoothStep(0, 1, knockoutAge / .18f);
                if (!matchKnockout) push *= Mathf.SmoothStep(0, 1, (RoundKnockoutSeconds - knockoutAge) / .12f);
                Vector3 target = loser >= 0 ? demo.Actors[loser].Bones[2].position :
                    (demo.Actors[0].Bones[2].position + demo.Actors[1].Bones[2].position) * .5f;
                desiredFocus = Vector3.Lerp(desiredFocus, target, .30f * push);
                desiredPosition += baseRotation * Vector3.forward * (.48f * push);
                desiredFov -= 1.1f * push;
            }

            float followBlend = 1 - Mathf.Exp(-dt * 7.5f);
            position = Vector3.Lerp(position, desiredPosition, followBlend);
            focus = Vector3.Lerp(focus, desiredFocus, followBlend);
            float impact = impactAge < ImpactSeconds ? impactFov * Mathf.Pow(1 - impactAge / ImpactSeconds, 1.6f) : 0;
            fov = Mathf.Lerp(fov, desiredFov + impact, 1 - Mathf.Exp(-dt * (impactAge < ImpactSeconds ? 24f : 10f)));

            float clock = Time.unscaledTime;
            Vector3 breath = baseRotation * Vector3.right * (Mathf.Sin(clock * 1.31f) * .0055f) +
                baseRotation * Vector3.up * (Mathf.Sin(clock * 1.73f + .8f) * .004f);
            camera.transform.position = position + breath;
            Vector3 viewDir = focus - camera.transform.position;
            Quaternion look = viewDir.sqrMagnitude > 1e-6f ? Quaternion.LookRotation(viewDir, Vector3.up) : baseRotation;
            float tilt = loser >= 0 ? push * (loser == 0 ? -2.2f : 2.2f) : 0;
            camera.transform.rotation = look * Quaternion.Euler(Mathf.Sin(clock * 1.11f) * .025f, 0, tilt);
            // During a normal exchange a fast wrist or raised foot can pass the hips by
            // a metre. Keep it in shot immediately, then let the normal lens ease back.
            if (knockoutAge < 0) fov = Mathf.Max(fov, Mathf.Min(75f, MinimumActionLens()));
            camera.fieldOfView = Mathf.Clamp(fov, 28, 75);
        }

        static float CombatLens(float stageLens, float separation, float airborne)
        {
            float wide = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(1.8f, 3.45f, separation));
            return stageLens * Mathf.Lerp(.90f, 1f, wide) + airborne * 5.5f +
                Mathf.Clamp((separation - 3.45f) * 1.25f, 0, 4.5f);
        }

        static float AirborneHeight(HumanoidReplay actor)
        {
            if (actor.SoleContact != null) return actor.SoleContact.LowestSole();
            var bones = actor.Bones;
            float left = bones[14] ? bones[14].position.y - .05f : bones[13].position.y - .13f;
            float right = bones[18] ? bones[18].position.y - .05f : bones[17].position.y - .13f;
            return Mathf.Min(left, right);
        }

        float MinimumActionLens()
        {
            Matrix4x4 view = camera.transform.worldToLocalMatrix;
            float tangent = 0f, halfWidth = Mathf.Max(.1f, camera.aspect) * .90f;
            foreach (var actor in demo.Actors)
                foreach (int index in FrameAnchors)
                {
                    var bone = actor.Bones[index];
                    if (bone == null) continue;
                    Vector3 point = view.MultiplyPoint3x4(bone.position);
                    if (point.z <= .1f) continue;
                    // Protect the HUD at the top and leave room for hair, shoes and gloves.
                    float vertical = point.y > 0
                        ? (point.y + (index == 4 ? .40f : .15f)) / .75f
                        : (.16f - point.y) / .91f;
                    float horizontal = (Mathf.Abs(point.x) + .18f) / halfWidth;
                    tangent = Mathf.Max(tangent, Mathf.Max(horizontal, vertical) / point.z);
                }
            return 2 * Mathf.Rad2Deg * Mathf.Atan(tangent);
        }

        void UpdateKnockout(float dt)
        {
            var frame = demo.CurrentFrame;
            bool finished = demo.MatchFinished;
            bool roundKo = frame != null && frame.IsRoundKnockout && (frame.roundState == "finished" || finished);
            bool legacyMatchKo = finished && !demo.LiveMode && demo.KnockoutMode && string.IsNullOrEmpty(frame.roundReason);
            if (!roundKo && !legacyMatchKo)
            {
                presentedRound = -1;
                if (knockoutAge >= 0) ResetKnockout();
                return;
            }
            if (presentedRound != frame.round)
            {
                if (demo.LivePaused || (!demo.LiveMode && !demo.playing && !finished)) return;
                ResetKnockout();
                presentedRound = frame.round;
                matchKnockout = finished;
                demo.ScreenEffects?.ShowKnockout(finished);
                knockoutAge = 0;
                int winner = legacyMatchKo ? frame.matchWinner : frame.roundWinner;
                loser = frame.roundReason != "double_ko" && (winner == 0 || winner == 1) ? 1 - winner : -1;
                lastAppliedTimeScale = previousTimeScale = Time.timeScale;
                // Live fighters sample their render poses locally. The sensor pipeline keeps real time.
                slowActive = !demo.LiveMode && previousTimeScale > 0;
            }
            else if (knockoutAge < 0) return; // Transient feedback was cleared during this verdict.
            else knockoutAge = Mathf.Min(knockoutAge + dt, matchKnockout ? MatchKnockoutSeconds : RoundKnockoutSeconds);
            if (!slowActive) return;
            if (Mathf.Abs(Time.timeScale - lastAppliedTimeScale) >= .0001f) { slowActive = false; return; }
            float slowScale = Mathf.Min(previousTimeScale, KnockoutRate);
            float duration = matchKnockout ? MatchKnockoutSeconds : RoundKnockoutSeconds;
            float release = matchKnockout ? .16f : .12f;
            if (knockoutAge < duration)
                ApplyTimeScale(Mathf.Lerp(slowScale, previousTimeScale, (knockoutAge - (duration - release)) / release));
            else RestoreTimeScale();
        }

        void ApplyTimeScale(float value)
        {
            lastAppliedTimeScale = value;
            Time.timeScale = value;
        }

        public void RestoreTimeScale()
        {
            if (!slowActive) return;
            // Never overwrite a pause or another system's newer time-scale request.
            if (Mathf.Abs(Time.timeScale - lastAppliedTimeScale) < .0001f) Time.timeScale = previousTimeScale;
            slowActive = false;
        }

        void OnImpact(DuelImpact impact)
        {
            bool broken = impact.kind == DuelImpactKind.GuardBreak;
            if ((!broken && !impact.HeavyHit) || !feedback.shakeEnabled || feedback.intensity <= 0) return;
            impactAge = 0;
            impactFov = (broken ? -2.9f : -1.95f) * Mathf.Clamp01(feedback.intensity);
        }

        void OnCleared()
        {
            impactAge = ImpactSeconds;
            ResetKnockout();
        }

        void ResetKnockout()
        {
            knockoutAge = -1;
            loser = -1;
            RestoreTimeScale();
        }

        public void ResetTracking()
        {
            presentedRound = -1;
            OnCleared();
            if (!captured) return;
            position = basePosition;
            focus = baseFocus;
            fov = baseFov;
            airborne = 0;
        }

        public void RestoreBaseline()
        {
            ResetTracking();
            if (!captured || camera == null) return;
            camera.transform.SetPositionAndRotation(basePosition, baseRotation);
            camera.fieldOfView = baseFov;
        }

        public void Dispose()
        {
            ResetKnockout();
            if (feedback != null) { feedback.Impacted -= OnImpact; feedback.Cleared -= OnCleared; }
        }

        static Vector3 Horizontal(Vector3 value) { value.y = 0; return value; }
    }
}
