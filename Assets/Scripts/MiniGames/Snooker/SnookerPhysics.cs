using System.Collections.Generic;
using UnityEngine;

namespace TienLen.MiniGames
{
    // Pure circle physics for the 6-ball Snooker variant. No MonoBehaviour,
    // no scene state: the controller owns the ball arrays and calls Step()
    // at a fixed timestep while a shot is rolling.
    // Coordinate space is the table's pixel space (1920x1080 reference,
    // origin top-left, y down), the same space the UI is built in.
    //
    // Friction is TWO-PHASE (research item 8): a ball slides with a
    // strong exponential decay (SlideRate) right after the cue strike
    // and after every ball-ball impact, then rolls with a gentle decay
    // (RollRate) once it is rolling (slide time expired, or speed below
    // SlideEndSpeed). Hard shots still settle in ~4 s and travel as far
    // as with the old single-rate damping, but the slowdown now has the
    // real shape: fast at first, then a long gentle roll. Soft shots
    // roll straight away (speed already below SlideEndSpeed), so a
    // gentle tap still travels a useful distance.
    //
    // Spin (research item 3): the cue ball carries a strike-point offset
    // (spin, -1..1 per axis). Follow/draw (spin.y) adds a kick along the
    // cue ball's travel direction on its FIRST object-ball contact, then
    // is spent. Side spin (spin.x) kicks the rebound tangentially on
    // cushion bounces (consistent rotation: the kick sign flips per
    // cushion side, like a ball spinning about the screen normal) and is
    // half spent per bounce. Spin decays over time. Every spin effect is
    // capped so spin can never add energy: post-contact / post-bounce
    // speed never exceeds the incoming speed.
    //
    // Catch radius 38 — around the pocket MOUTH, not the visual ring
    // centre (Neang 2026-12-10: the Pro bot hardly hit anything —
    // measured 32.5% open pots vs 54.1% on the old table, and straight
    // corner shots missed the catch by 2-4 units). Root cause: the old
    // model caught a ball within 82 of a pocket centre sitting 42
    // units OUTSIDE the table, but the cushion clamp keeps ball centres
    // >= 20 inside the edge, so a ball rolling diagonally at a corner
    // crossed the cushion line (and bounced away) just before reaching
    // the catch circle — only approaches within ~22 deg of the diagonal
    // ever dropped. Real pockets catch at the MOUTH, on the table edge:
    // the physics pockets are the mouth points (table corners, and the
    // side-pocket midpoints on the edge), and a ball drops when its
    // centre comes within 38 of one. The closest a ball centre can ever
    // get to a corner mouth point is (20,20) = 28.3 (clamped to the
    // corner), and to a side mouth point 20 (straight on), so 38
    // catches every ball whose centre enters the mouth (visual hole 60
    // wide: a ball centre rolling along the cushion drops while within
    // ~32 of the mouth centre) and nothing else — the nearest home spot
    // is 300+ from any mouth point, and mid-table balls are hundreds
    // away. The gold rings stay outside the table with their gap
    // (visual only, pocketVis in SnookerGame); the bot, the guide and
    // the physics all read the mouth points, so they follow
    // automatically.
    public static class SnookerPhysics
    {
        public const float BallRadius = 20f;
        public const float PocketCatchRadius = 38f;
        public const float CushionRestitution = 0.75f;
        public const float StopSpeed = 10f;      // px/s below which a ball stops
        // Two-phase friction (exponential decay /s). Sliding is the
        // strong rate right after the cue strike and after every
        // ball-ball impact; rolling is the gentle rate once the ball is
        // rolling (slide time expired, or speed below SlideEndSpeed).
        // Values were grid-searched in the harness against the OLD
        // single-rate model (Damping 1.15): a stronger/longer slide
        // phase eats too much range and makes long pots unpottable even
        // at full power, so the slide is deliberately short (0.10 s)
        // and mild (2.0 vs 1.10) — just enough for the fast-then-gentle
        // slowdown shape while keeping settle times (~4 s hard shot)
        // and travel distances within ~5% of the old model.
        public const float SlideRate = 2.0f;    // exponential decay /s while sliding
        public const float RollRate = 1.1f;     // exponential decay /s while rolling
        public const float SlideDuration = 0.1f; // s a ball keeps sliding at most
        public const float SlideEndSpeed = 900f; // below this a ball is rolling
        // Spin.
        public const float FollowKick = 0.45f;   // share of impact speed: follow (+) / draw (-)
        public const float SideKick = 0.35f;     // tangential kick on cushion per unit side spin
        public const float SpinDecay = 0.8f;     // /s exponential decay of stored spin

        // Bookkeeping for the legacy (bot) Step overload, which has no
        // per-shot state of its own: scratch arrays (allocated once) plus
        // a flag that marks whether a shot is in progress, so the first
        // step of each bot simulation can start the cue ball sliding
        // (as a real cue strike does) with zero spin (the bot never
        // uses spin). The game passes its own state arrays instead.
        private static bool[] s_sliding;
        private static float[] s_slideTime;
        private static Vector2[] s_spin;
        private static bool s_shotActive;

        // First ball the cue ball strikes in the current shot (-1 = none
        // yet). Set once per shot, reset by ResetSimState(). The game
        // reads it in FinishShot to name a wrong-ball foul: hitting the
        // wrong ball first is a foul even when nothing is potted, and the
        // old code only knew about potted balls, so that foul fell
        // through to the generic "missed" text. The bot's simulations
        // also run through Step, but the game only reads this after its
        // own shot (Shoot resets it first), so sims can never leak in.
        public static int FirstHitBall { get; private set; } = -1;

        // Called by the controller at the start of a real shot so a
        // previous shot's bookkeeping can never leak into the next one
        // (e.g. after the 8 s forced stop, which ends a shot without a
        // final all-stopped step).
        public static void ResetSimState() { s_shotActive = false; FirstHitBall = -1; }

        // Cushion bounce with side spin: reflect the normal component,
        // then add a tangential kick from the spin. Speed is capped at
        // the pre-bounce speed so spin can never add energy.
        private static Vector2 BounceX(Vector2 v, float spinX)
        {
            float sp = v.magnitude;
            float vn = v.x;
            v.x = -vn * CushionRestitution;
            if (spinX != 0f && vn != 0f)
            {
                v.y += (vn > 0f ? spinX : -spinX) * SideKick * Mathf.Abs(vn);
                if (v.magnitude > sp) v = v.normalized * sp;
            }
            return v;
        }
        private static Vector2 BounceY(Vector2 v, float spinX)
        {
            float sp = v.magnitude;
            float vn = v.y;
            v.y = -vn * CushionRestitution;
            if (spinX != 0f && vn != 0f)
            {
                v.x += (vn > 0f ? -spinX : spinX) * SideKick * Mathf.Abs(vn);
                if (v.magnitude > sp) v = v.normalized * sp;
            }
            return v;
        }

        // Legacy overload (used by SnookerBot's shot simulation): no
        // spin, sliding state in scratch arrays. The first step of each
        // simulation starts the cue ball sliding, exactly as a real cue
        // strike does; leftover scratch state from an earlier simulation
        // is harmless (sliding only changes the friction rate of balls
        // that are moving, and spin stays zero because the bot never
        // sets it).
        public static void Step(Vector2[] pos, Vector2[] vel, bool[] active,
            Vector2[] pockets, float tx0, float ty0, float tx1, float ty1,
            float dt, List<int> pottedThisStep)
        {
            int n = pos.Length;
            if (s_sliding == null || s_sliding.Length < n)
            {
                s_sliding = new bool[n];
                s_slideTime = new float[n];
                s_spin = new Vector2[n];
            }
            if (!s_shotActive)
            {
                s_sliding[0] = true;
                s_slideTime[0] = SlideDuration;
                for (int i = 0; i < n; i++) s_spin[i] = Vector2.zero;
            }
            Step(pos, vel, active, pockets, tx0, ty0, tx1, ty1, dt, pottedThisStep,
                s_sliding, s_slideTime, s_spin);
        }

        // Advances the simulation by dt. Potted ball indices are appended
        // to pottedThisStep (each ball at most once per shot, since potted
        // balls are deactivated immediately).
        // sliding / slideTime / spin are per-ball state owned by the
        // caller (index 0 = cue ball, never null). sliding is set by the
        // caller on the cue strike and re-set here on every ball-ball
        // impact; spin holds the cue-ball strike-point offset (x = side,
        // y = follow + / draw -) and is consumed by the physics.
        // No heap allocations inside the step: only struct math.
        public static void Step(Vector2[] pos, Vector2[] vel, bool[] active,
            Vector2[] pockets, float tx0, float ty0, float tx1, float ty1,
            float dt, List<int> pottedThisStep,
            bool[] sliding, float[] slideTime, Vector2[] spin)
        {
            s_shotActive = true;
            float spinDamp = Mathf.Exp(-SpinDecay * dt);
            int n = pos.Length;
            for (int i = 0; i < n; i++)
            {
                if (!active[i]) continue;
                pos[i] += vel[i] * dt;
                float speed = vel[i].magnitude;
                if (speed > 0f)
                {
                    float rate = sliding[i] ? SlideRate : RollRate;
                    vel[i] *= Mathf.Exp(-rate * dt);
                    if (vel[i].magnitude < StopSpeed) vel[i] = Vector2.zero;
                }
                if (sliding[i])
                {
                    slideTime[i] -= dt;
                    if (slideTime[i] <= 0f || speed < SlideEndSpeed) sliding[i] = false;
                }
                if (spin[i].x != 0f || spin[i].y != 0f)
                {
                    spin[i].x *= spinDamp;
                    spin[i].y *= spinDamp;
                    if (Mathf.Abs(spin[i].x) < 0.01f) spin[i].x = 0f;
                    if (Mathf.Abs(spin[i].y) < 0.01f) spin[i].y = 0f;
                }
                // Pockets FIRST, before the cushions: a pocket is a hole
                // in the cushion, so a ball heading into the mouth must
                // drop instead of bouncing off the cushion line. This
                // runs on the just-moved, unclamped position — a ball
                // crossing the edge line into the mouth is caught here,
                // even if its centre ends the step a few units past the
                // line. The post-collision pocket check below stays for
                // balls knocked in by an impact.
                for (int k = 0; k < pockets.Length; k++)
                {
                    if (Vector2.Distance(pos[i], pockets[k]) < PocketCatchRadius)
                    {
                        active[i] = false;
                        vel[i] = Vector2.zero;
                        pottedThisStep.Add(i);
                        break;
                    }
                }
                if (!active[i]) continue;
                // Cushions. The spin-free path is identical to the old code.
                if (pos[i].x < tx0 + BallRadius)
                {
                    pos[i].x = tx0 + BallRadius;
                    if (spin[i].x != 0f && vel[i].x < 0f) { vel[i] = BounceX(vel[i], spin[i].x); spin[i].x *= 0.5f; }
                    else vel[i].x = -vel[i].x * CushionRestitution;
                }
                if (pos[i].x > tx1 - BallRadius)
                {
                    pos[i].x = tx1 - BallRadius;
                    if (spin[i].x != 0f && vel[i].x > 0f) { vel[i] = BounceX(vel[i], spin[i].x); spin[i].x *= 0.5f; }
                    else vel[i].x = -vel[i].x * CushionRestitution;
                }
                if (pos[i].y < ty0 + BallRadius)
                {
                    pos[i].y = ty0 + BallRadius;
                    if (spin[i].x != 0f && vel[i].y < 0f) { vel[i] = BounceY(vel[i], spin[i].x); spin[i].x *= 0.5f; }
                    else vel[i].y = -vel[i].y * CushionRestitution;
                }
                if (pos[i].y > ty1 - BallRadius)
                {
                    pos[i].y = ty1 - BallRadius;
                    if (spin[i].x != 0f && vel[i].y > 0f) { vel[i] = BounceY(vel[i], spin[i].x); spin[i].x *= 0.5f; }
                    else vel[i].y = -vel[i].y * CushionRestitution;
                }
            }

            // Ball-ball collisions: equal mass, elastic along the contact normal.
            for (int i = 0; i < n; i++)
            {
                if (!active[i]) continue;
                for (int j = i + 1; j < n; j++)
                {
                    if (!active[j]) continue;
                    Vector2 d = pos[j] - pos[i];
                    float dist = d.magnitude;
                    if (dist >= 2f * BallRadius || dist <= 0.001f) continue;
                    // Contact normal at the moment of FIRST contact, not
                    // at the overlapped position: backtrack along the
                    // relative velocity to where the centres were exactly
                    // 2R apart. Using the overlapped line of centres
                    // makes the object ball's direction swing by degrees
                    // with sub-step shifts (measured: up to ~20 deg at
                    // high power on a 55 deg cut), so a 0.2 deg aim error
                    // — which only changes the overshoot — cost the bot
                    // several degrees per shot and its sims disagreed
                    // with the real shot. With this correction the
                    // direction is exact (0.00 deg off ideal) at any
                    // power and any sub-step alignment.
                    Vector2 rv = vel[j] - vel[i];
                    Vector2 nrm = d / dist;
                    float a2 = Vector2.Dot(rv, rv);
                    if (a2 > 0.0001f)
                    {
                        float b2 = 2f * Vector2.Dot(d, rv);
                        float c2 = Vector2.Dot(d, d) - 4f * BallRadius * BallRadius;
                        float disc = b2 * b2 - 4f * a2 * c2;
                        if (disc >= 0f)
                        {
                            float t = (-b2 - Mathf.Sqrt(disc)) / (2f * a2);
                            if (t <= 0f)
                            {
                                Vector2 dc = d + rv * t;
                                if (dc.sqrMagnitude > 0.0001f) nrm = dc.normalized;
                            }
                        }
                    }
                    float overlap = 2f * BallRadius - dist;
                    pos[i] -= nrm * overlap * 0.5f;
                    pos[j] += nrm * overlap * 0.5f;
                    float vi = Vector2.Dot(vel[i], nrm);
                    float vj = Vector2.Dot(vel[j], nrm);
                    if (vi - vj > 0f)
                    {
                        // Cue-ball pre-contact motion, for the spin kick below.
                        int cue = i == 0 ? i : (j == 0 ? j : -1);
                        float cueSpeed = 0f;
                        Vector2 cueDir = Vector2.zero;
                        if (cue >= 0)
                        {
                            cueSpeed = vel[cue].magnitude;
                            if (cueSpeed > 1f) cueDir = vel[cue] / cueSpeed;
                        }
                        // First contact of the shot: the first numbered
                        // ball the cue ball strikes. Recorded once; the
                        // game uses it for the wrong-ball foul.
                        if (cue >= 0 && FirstHitBall < 0)
                        {
                            int other = cue == i ? j : i;
                            if (other > 0) FirstHitBall = other;
                        }
                        vel[i] += nrm * (vj - vi);
                        vel[j] += nrm * (vi - vj);
                        // Follow / draw: after contact the cue ball keeps a
                        // share of its incoming speed along its travel
                        // direction (follow) or is pulled back (draw).
                        // Capped at the incoming speed: spin never adds energy.
                        if (cue >= 0 && cueSpeed > 1f && spin[cue].y != 0f)
                        {
                            vel[cue] += cueDir * (spin[cue].y * FollowKick * cueSpeed);
                            if (vel[cue].magnitude > cueSpeed) vel[cue] = vel[cue].normalized * cueSpeed;
                            spin[cue].y = 0f; // follow/draw is spent on first contact
                        }
                        // Both balls slide briefly after an impact.
                        sliding[i] = true; slideTime[i] = SlideDuration;
                        sliding[j] = true; slideTime[j] = SlideDuration;
                    }
                }
            }

            // Pockets (second pass): balls knocked in by a collision
            // this step. Balls already caught by the pre-cushion check
            // above are inactive and skipped here.
            for (int i = 0; i < n; i++)
            {
                if (!active[i]) continue;
                for (int k = 0; k < pockets.Length; k++)
                {
                    if (Vector2.Distance(pos[i], pockets[k]) < PocketCatchRadius)
                    {
                        active[i] = false;
                        vel[i] = Vector2.zero;
                        pottedThisStep.Add(i);
                        break;
                    }
                }
            }
            // Round 8: a collision can shove a ball slightly PAST a
            // cushion for one frame (the clamp above runs before the
            // collisions). Clamp again so a ball can never come to rest
            // outside the table, even after a hard cushion shove.
            for (int i = 0; i < pos.Length; i++)
            {
                if (!active[i]) continue;
                if (pos[i].x < tx0 + BallRadius) pos[i].x = tx0 + BallRadius;
                if (pos[i].x > tx1 - BallRadius) pos[i].x = tx1 - BallRadius;
                if (pos[i].y < ty0 + BallRadius) pos[i].y = ty0 + BallRadius;
                if (pos[i].y > ty1 - BallRadius) pos[i].y = ty1 - BallRadius;
            }
            // A shot is over when nothing is moving any more; the next
            // Step call after that starts a new shot (used by the legacy
            // overload to reset its scratch state).
            if (s_shotActive)
            {
                bool moving = false;
                for (int i = 0; i < n; i++)
                    if (active[i] && vel[i] != Vector2.zero) { moving = true; break; }
                if (!moving) s_shotActive = false;
            }
        }

        public static bool AllStopped(Vector2[] vel, bool[] active)
        {
            for (int i = 0; i < vel.Length; i++)
                if (active[i] && vel[i] != Vector2.zero) return false;
            return true;
        }
    }
}
