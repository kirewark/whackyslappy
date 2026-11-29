namespace WhackySlappy.NPC
{
    /// <summary>Reaction tier a hit falls into, derived from slap strength 0-1.</summary>
    public enum HitTier
    {
        Reel,
        Stagger,
        Launch
    }

    /// <summary>Body zone the hit point lands in (same height-zone idea as
    /// NpcController.ApplyHitHeightReaction).</summary>
    public enum HitZone
    {
        Head,
        Torso,
        Legs
    }

    /// <summary>Scale factors one hit applies to an NPC's existing reaction:
    /// the root impulse, its up component, spin, whiplash, foot kick and topple.</summary>
    public struct HitResponse
    {
        public HitTier Tier;
        public float ImpulseScale;
        public float UpBias;
        public float SpinScale;
        public float WhiplashScale;
        public float FootKickScale;
        public float ToppleScale;
    }

    /// <summary>
    /// Pure tuning helper (no Unity types, so EditMode tests can drive it) that
    /// maps a hit's strength (clamped 0-1) and zone to a WeightyHit response.
    /// ImpulseScale multiplies the root impulse the hit receiver applies itself
    /// (NpcController.ApplySlapImpulse — the slap deliverers never apply force);
    /// the other scales multiply spin, whiplash, foot-kick and topple reactions.
    /// Start values only — tune in playtests.
    /// </summary>
    public static class WeightyHit
    {
        // Tier borders on strength01 (half-open: < ReelMax is Reel, < StaggerMax is Stagger).
        public const float ReelMax = 0.45f;
        public const float StaggerMax = 0.80f;

        // Base ImpulseScale lerps up within each tier. History: the 10-15 m
        // launch playtest lowered Launch's top 0.85 -> 0.45, and a later pass
        // fixed overlapping bands to contiguous Reel 0.15-0.25 / Stagger
        // 0.25-0.35 / Launch 0.35-0.45. This Phase 1 pass tones light and
        // medium slaps down so NPCs reel or stagger instead of flying:
        // Reel 0.06-0.12, Stagger 0.12-0.22 (still contiguous), Launch
        // 0.25-0.40 with cap 0.40. The 0.22 -> 0.25 step-up at the raised
        // 0.80 border reserves flight for very hard, fast slaps; impulse
        // still never drops as strength rises.
        public const float ReelImpulseMin = 0.06f;    // Reel band 0.06-0.12
        public const float ReelImpulseMax = 0.12f;    // == StaggerImpulseMin (contiguous)
        public const float StaggerImpulseMin = 0.12f; // Stagger band 0.12-0.22
        public const float StaggerImpulseMax = 0.22f; // below LaunchImpulseMin (step-up to flight)
        public const float LaunchImpulseMin = 0.25f;  // Launch band 0.25-0.40
        public const float LaunchImpulseMax = 0.40f;  // top of the whole ladder
        public const float MaxImpulseScale = 0.40f;   // absolute cap, == LaunchImpulseMax

        // Base UpBias and SpinScale per tier. Launch UpBias lowered
        // 0.3 -> 0.15 after the 10-15 m launch playtest, then to 0.12 this
        // pass; Stagger 0.1 -> 0.03 keeps medium slaps grounded, Reel keeps
        // no up component at all.
        public const float ReelUpBias = 0.0f;
        public const float StaggerUpBias = 0.03f;
        public const float LaunchUpBias = 0.12f;
        public const float ReelSpinScale = 0.3f;
        public const float StaggerSpinScale = 0.7f;
        public const float LaunchSpinScale = 1.0f;

        // Zone modifiers (start values).
        public const float HeadWhiplashScale = 1.5f;
        public const float TorsoWhiplashScale = 0.5f;
        public const float LegsWhiplashScale = 0.0f;
        public const float HeadSpinMultiplier = 1.2f;
        public const float LegsSpinMultiplier = 0.6f;
        public const float HeadImpulseMultiplier = 0.85f;
        public const float LegsImpulseMultiplier = 0.7f;
        public const float LegsUpBiasMultiplier = 0.5f;
        public const float HeadFootKickScale = 0.0f;
        public const float TorsoFootKickScale = 0.0f;
        public const float LegsFootKickScale = 1.0f;
        public const float HeadToppleScale = 0.0f;
        public const float TorsoToppleScale = 0.0f;
        public const float LegsToppleScale = 1.0f;

        /// <summary>Maps a (clamped) strength 0-1 to its reaction tier.</summary>
        public static HitTier TierFor(float strength01)
        {
            float s = Clamp01(strength01);
            if (s < ReelMax)
            {
                return HitTier.Reel;
            }
            if (s < StaggerMax)
            {
                return HitTier.Stagger;
            }
            return HitTier.Launch;
        }

        /// <summary>Builds the full hit response for a strength and zone.</summary>
        public static HitResponse Evaluate(float strength01, HitZone zone)
        {
            float s = Clamp01(strength01);
            HitResponse r = new HitResponse();
            r.Tier = TierFor(s);

            switch (r.Tier)
            {
                case HitTier.Reel:
                    r.ImpulseScale = Lerp(ReelImpulseMin, ReelImpulseMax, s / ReelMax);
                    r.UpBias = ReelUpBias;
                    r.SpinScale = ReelSpinScale;
                    break;
                case HitTier.Stagger:
                    r.ImpulseScale = Lerp(StaggerImpulseMin, StaggerImpulseMax,
                        (s - ReelMax) / (StaggerMax - ReelMax));
                    r.UpBias = StaggerUpBias;
                    r.SpinScale = StaggerSpinScale;
                    break;
                default:
                    r.ImpulseScale = Lerp(LaunchImpulseMin, LaunchImpulseMax,
                        (s - StaggerMax) / (1.0f - StaggerMax));
                    r.UpBias = LaunchUpBias;
                    r.SpinScale = LaunchSpinScale;
                    break;
            }

            switch (zone)
            {
                case HitZone.Head:
                    r.WhiplashScale = HeadWhiplashScale;
                    r.SpinScale *= HeadSpinMultiplier;
                    r.ImpulseScale *= HeadImpulseMultiplier;
                    r.FootKickScale = HeadFootKickScale;
                    r.ToppleScale = HeadToppleScale;
                    break;
                case HitZone.Legs:
                    r.WhiplashScale = LegsWhiplashScale;
                    r.SpinScale *= LegsSpinMultiplier;
                    r.ImpulseScale *= LegsImpulseMultiplier;
                    r.UpBias *= LegsUpBiasMultiplier;
                    r.FootKickScale = LegsFootKickScale;
                    r.ToppleScale = LegsToppleScale;
                    break;
                default: // Torso: baseline impulse, half whiplash, no kick or topple.
                    r.WhiplashScale = TorsoWhiplashScale;
                    r.FootKickScale = TorsoFootKickScale;
                    r.ToppleScale = TorsoToppleScale;
                    break;
            }

            // Zone multipliers can only lower the impulse, but clamp again so
            // the MaxImpulseScale cap holds even if tuning constants change.
            if (r.ImpulseScale > MaxImpulseScale)
            {
                r.ImpulseScale = MaxImpulseScale;
            }
            return r;
        }

        private static float Clamp01(float v)
        {
            if (v < 0.0f)
            {
                return 0.0f;
            }
            if (v > 1.0f)
            {
                return 1.0f;
            }
            return v;
        }

        private static float Lerp(float a, float b, float t)
        {
            float ct = Clamp01(t);
            return a + (b - a) * ct;
        }
    }
}
