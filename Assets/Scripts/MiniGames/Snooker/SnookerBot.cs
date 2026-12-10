using System.Collections.Generic;
using UnityEngine;

namespace TienLen.MiniGames
{
    // PRO bot for the 6-ball Snooker variant, built on the researched
    // BigBoard pipeline (see ~/workspace/snooker-research.md, items 1/4/7):
    // enumerate every pocket -> ray-cast obstruction check (cue ball ->
    // ghost-ball spot AND target ball -> pocket) -> SIMULATE the best
    // candidates on a copy of the table with SnookerPhysics.Step() -> score
    // the result (potted? cue-ball position for the next ball? foul?).
    // When no pot candidate scores above threshold, play a soft safety
    // instead of forcing a hopeless pot (all levels except Easy).
    //
    // DIFFICULTY LADDER (spec item 7): the selected difficulty is stored
    // in PlayerPrefs int "tienlen_bot_diff" - 0 = Easy, 1 = Medium,
    // 2 = Pro (default 2). BotTurn() reads the key and passes it in;
    // a separate lead builds the pre-game selection UI that writes it.
    // Difficulty works through aim error ONLY, plus decision quality:
    // Easy also skips the simulation, safety play and position planning.
    //   Easy   2.5 deg = 0.0436 rad
    //   Medium 1.2 deg = 0.0209 rad
    //   Pro    0.2 deg = 0.0035 rad  (pots ~60-70% of open shots, not 100%)
    // Pure static class: no MonoBehaviour, no scene state.
    public static class SnookerBot
    {
        public const int DiffEasy = 0;
        public const int DiffMedium = 1;
        public const int DiffPro = 2;

        private const float MinPower = 0.30f;
        private const float MaxPower = 0.95f;
        private const float Dt = 1f / 120f;
        private const int MaxSimSteps = 960;    // 8 s of table time
        private const float SpeedBase = 300f;   // same mapping as Shoot()
        private const float SpeedPerPower = 2200f; // raised with Shoot() (Neang 2026-12-10, 2nd raise): 100% = 2500 px/s, was 2100 — bot sims must use the same mapping or they mispredict

        // Aim error per difficulty (radians). Index by DiffEasy/Medium/Pro.
        private static readonly float[] AimErrors = { 0.0436f, 0.0209f, 0.0035f };

        private static float AimErrorFor(int difficulty)
        {
            if (difficulty < DiffEasy || difficulty > DiffPro) difficulty = DiffPro;
            return AimErrors[difficulty];
        }

        // Base power for a shot. The cue ball must cover cueDist, and the
        // object ball tgtDist on only cutCos of the cue ball's arrival
        // speed (equal-mass elastic contact transfers cos of the cut
        // angle), so a thin cut needs proportionally more power. The old
        // formula ignored the cut and undershot thin/long pots by up to
        // 0.3 power — the sims then found no pot and the bot played safe
        // instead of shooting (measured: 17/96 open setups had pBase
        // below the potting window).
        private static float PowerBase(float cueDist, float tgtDist, float cutCos)
        {
            float eff = cueDist + tgtDist / Mathf.Max(cutCos, 0.3f);
            return Mathf.Clamp(eff / 1700f + 0.12f, MinPower, 0.92f);
        }

        // Diagnostics: which pocket the last shot aimed at (-1 = safety
        // with no pocket target) and whether it played safe.
        public static int LastPocket { get; private set; }
        public static bool LastPlayedSafe { get; private set; }

        public static void ChooseShot(Vector2[] pos, bool[] active, int target,
            Vector2[] pockets, float ballRadius,
            float tx0, float ty0, float tx1, float ty1, int difficulty,
            out Vector2 dir, out float power)
        {
            LastPocket = -1;
            LastPlayedSafe = false;
            Vector2 cuePos = pos[0];
            Vector2 targetPos = pos[target];
            float aimError = AimErrorFor(difficulty);
            if (difficulty < DiffEasy || difficulty > DiffPro) difficulty = DiffPro;

            // --- 1. Analytic score for every pocket (lower is better). ---
            Vector2[] ghost = new Vector2[pockets.Length];
            float[] pocketScore = new float[pockets.Length];
            float[] cueDist = new float[pockets.Length];
            float[] tgtDist = new float[pockets.Length];
            float[] cutCosArr = new float[pockets.Length];
            for (int i = 0; i < pockets.Length; i++)
            {
                Vector2 toPocket = (pockets[i] - targetPos).normalized;
                ghost[i] = targetPos - toPocket * (2f * ballRadius);
                Vector2 cueToGhost = (ghost[i] - cuePos).normalized;
                float cutCos = Mathf.Clamp(Vector2.Dot(cueToGhost, toPocket), -1f, 1f);
                cutCosArr[i] = cutCos;
                cueDist[i] = Vector2.Distance(cuePos, ghost[i]);
                tgtDist[i] = Vector2.Distance(targetPos, pockets[i]);
                float s = tgtDist[i] + 0.6f * cueDist[i] + 700f * (1f - cutCos);
                if (!PathClear(cuePos, ghost[i], pos, active, 0, target, ballRadius)) s += 10000f;
                if (!PathClear(targetPos, pockets[i], pos, active, target, -1, ballRadius)) s += 10000f;
                pocketScore[i] = s;
            }

            // --- Easy: no simulation, no safety, no position planning.
            // Just take the analytically best pocket (nearest, straightest,
            // clearest) and shoot at it with a big aim error. ---
            if (difficulty <= DiffEasy)
            {
                int best = 0;
                for (int i = 1; i < pockets.Length; i++)
                    if (pocketScore[i] < pocketScore[best]) best = i;
                LastPocket = best;
                dir = (ghost[best] - cuePos).normalized;
                power = PowerBase(cueDist[best], tgtDist[best], cutCosArr[best]);
            }
            else
            {
            // --- 2. Medium / Pro: simulate every pocket at a few powers; keep the best. ---
            bool[] activeAfter = (bool[])active.Clone();
            activeAfter[target] = false; // target is gone once potted
            int next = NextBall(active, target);
            float bestScore = float.MinValue;
            int bestPocket = -1;
            float bestPower = 0.5f;
            for (int i = 0; i < pockets.Length; i++)
            {
                Vector2 aimDir = (ghost[i] - cuePos).normalized;
                float pBase = PowerBase(cueDist[i], tgtDist[i], cutCosArr[i]);
                float[] powers = { pBase, Mathf.Min(pBase + 0.15f, MaxPower), Mathf.Max(pBase * 0.7f, 0.22f) };
                foreach (float pw in powers)
                {
                    bool tp, cp, wp;
                    Vector2 cueRest;
                    int firstHit;
                    Simulate(pos, active, target, pockets, ballRadius,
                        tx0, ty0, tx1, ty1, aimDir, pw,
                        out tp, out cp, out wp, out cueRest, out firstHit);
                    float s = OutcomeScore(tp, cp, wp, firstHit, cueRest, pos, activeAfter,
                        target, next, tx0, ty0, tx1, ty1, ballRadius);
                    // Robustness tie-break: among pots, prefer the
                    // straighter / shorter shot (it survives the aim error
                    // better), not just the prettiest cue-ball position.
                    s -= pocketScore[i] * 0.05f;
                    if (s > bestScore) { bestScore = s; bestPocket = i; bestPower = pw; }
                }
            }

            bool foundPot = bestPocket >= 0 && bestScore > 0f;
            if (foundPot)
            {
                // Pot attempt: aim at the ghost spot of the winning pocket.
                LastPocket = bestPocket;
                dir = (ghost[bestPocket] - cuePos).normalized;
                power = bestPower;
            }
            else
            {
                // --- 3. No pocket goes: play safe. Nudge the target ball
                // softly onto the nearest cushion the cue ball can reach
                // cleanly, and leave the cue ball away from it.
                LastPlayedSafe = true;
                dir = SafeDir(cuePos, targetPos, pos, active, target, ballRadius,
                    tx0, ty0, tx1, ty1);
                power = 0.30f;
            }

            } // end Medium / Pro pipeline

            // The human touch: a small random error, so long shots and
            // thin cuts still miss and the bot stays beatable. The error
            // size is the difficulty (Easy 0.0436 / Medium 0.0209 /
            // Pro 0.0035 rad).
            float err = Random.Range(-aimError, aimError);
            float cs = Mathf.Cos(err), sn = Mathf.Sin(err);
            dir = new Vector2(dir.x * cs - dir.y * sn, dir.x * sn + dir.y * cs);
            power = Mathf.Clamp(power + Random.Range(-0.03f, 0.03f), 0.15f, MaxPower);
        }

        // Lowest-numbered ball still on the table after the target.
        private static int NextBall(bool[] active, int target)
        {
            for (int i = target + 1; i < active.Length; i++) if (active[i]) return i;
            return -1;
        }

        // True if the straight segment a->b is clear of every active ball
        // except the two skipped indices. A ball blocks if its centre
        // comes within one diameter (+1 px margin) of the segment.
        private static bool PathClear(Vector2 a, Vector2 b, Vector2[] pos, bool[] active,
            int skipA, int skipB, float ballRadius)
        {
            Vector2 ab = b - a;
            float lenSq = ab.sqrMagnitude;
            float clear = 2f * ballRadius + 1f;
            for (int i = 0; i < pos.Length; i++)
            {
                if (i == skipA || i == skipB || !active[i]) continue;
                float t = lenSq <= 0.0001f ? 0f
                    : Mathf.Clamp(Vector2.Dot(pos[i] - a, ab) / lenSq, 0f, 1f);
                Vector2 closest = a + ab * t;
                if (Vector2.Distance(pos[i], closest) < clear) return false;
            }
            return true;
        }

        // Runs one shot on COPIES of the table state with the real physics.
        // Reports what got potted, where the cue ball came to rest, and
        // which ball the cue ball struck first (-1 = none). The first hit
        // matters: hitting the wrong ball first is a foul even when the
        // target goes in (same ruling as FinishShot), so the caller can
        // reject shots that would foul.
        private static void Simulate(Vector2[] pos, bool[] active, int target,
            Vector2[] pockets, float ballRadius,
            float tx0, float ty0, float tx1, float ty1,
            Vector2 dir, float power,
            out bool targetPotted, out bool cuePotted, out bool wrongPotted,
            out Vector2 cueRest, out int firstHit)
        {
            SnookerPhysics.ResetSimState(); // clean FirstHitBall + sliding for this sim
            int n = pos.Length;
            Vector2[] p = new Vector2[n];
            Vector2[] v = new Vector2[n];
            bool[] a = new bool[n];
            for (int i = 0; i < n; i++) { p[i] = pos[i]; v[i] = Vector2.zero; a[i] = active[i]; }
            v[0] = dir.normalized * (SpeedBase + power * SpeedPerPower);
            var potted = new List<int>();
            targetPotted = false; cuePotted = false; wrongPotted = false;
            for (int step = 0; step < MaxSimSteps; step++)
            {
                potted.Clear();
                SnookerPhysics.Step(p, v, a, pockets, tx0, ty0, tx1, ty1, Dt, potted);
                foreach (int b in potted)
                {
                    if (b == target) targetPotted = true;
                    else if (b == 0) cuePotted = true;
                    else wrongPotted = true;
                }
                if (SnookerPhysics.AllStopped(v, a)) break;
            }
            cueRest = p[0];
            firstHit = SnookerPhysics.FirstHitBall;
        }

        // Ranks a simulated outcome. A clean pot wins; a pot with a cue
        // scratch still banks the point but loses the turn; potting ball 6
        // wins outright even on a scratch. Misses score below zero, so
        // ChooseShot only takes a pot attempt when one really goes in.
        // A wrong first hit is a foul (the pot is void, the ball is
        // re-spotted, the turn passes — same ruling as FinishShot), so
        // it scores as badly as a wrong pot.
        private static float OutcomeScore(bool targetPotted, bool cuePotted,
            bool wrongPotted, int firstHit, Vector2 cueRest, Vector2[] pos, bool[] activeAfter,
            int target, int next, float tx0, float ty0, float tx1, float ty1,
            float ballRadius)
        {
            if (firstHit > 0 && firstHit != target) return -400f;
            if (!targetPotted) return wrongPotted ? -400f : -200f;
            if (target == 6) return 2000f;
            float s = cuePotted ? 500f : 1000f;
            if (cuePotted || next < 0) return s;
            // Position play: reward a resting cue ball at a workable
            // distance from the next ball, with a clear path to it, and
            // penalise leaving it frozen on a cushion or on top of the
            // next ball.
            float d = Vector2.Distance(cueRest, pos[next]);
            s -= Mathf.Abs(d - 350f) * 0.3f;
            if (d < 80f) s -= 100f;
            if (!PathClear(cueRest, pos[next], pos, activeAfter, 0, next, ballRadius)) s -= 150f;
            if (cueRest.x < tx0 + ballRadius + 28f || cueRest.x > tx1 - ballRadius - 28f ||
                cueRest.y < ty0 + ballRadius + 28f || cueRest.y > ty1 - ballRadius - 28f) s -= 120f;
            return s;
        }

        // Safety direction: push the target ball toward the nearest
        // cushion the cue ball can reach cleanly. Falls back to a
        // straight full-ball nudge if every cushion route is blocked.
        private static Vector2 SafeDir(Vector2 cuePos, Vector2 targetPos,
            Vector2[] pos, bool[] active, int target, float ballRadius,
            float tx0, float ty0, float tx1, float ty1)
        {
            Vector2[] cushionPts =
            {
                new Vector2(tx0 + ballRadius, targetPos.y),
                new Vector2(tx1 - ballRadius, targetPos.y),
                new Vector2(targetPos.x, ty0 + ballRadius),
                new Vector2(targetPos.x, ty1 - ballRadius),
            };
            Vector2 bestDir = (targetPos - cuePos).normalized; // fallback
            float bestScore = float.MinValue;
            foreach (Vector2 cp in cushionPts)
            {
                Vector2 toCushion = cp - targetPos;
                if (toCushion.magnitude < 1f) continue;
                Vector2 ghost = targetPos - toCushion.normalized * (2f * ballRadius);
                Vector2 d = (ghost - cuePos).normalized;
                float s = -toCushion.magnitude; // nearer cushion first
                if (PathClear(cuePos, ghost, pos, active, 0, target, ballRadius)) s += 10000f;
                if (s > bestScore) { bestScore = s; bestDir = d; }
            }
            return bestDir;
        }
    }
}
