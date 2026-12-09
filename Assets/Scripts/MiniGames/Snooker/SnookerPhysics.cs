using System.Collections.Generic;
using UnityEngine;

namespace TienLen.MiniGames
{
    // Pure circle physics for the 6-ball Snooker variant. No MonoBehaviour,
    // no scene state: the controller owns the ball arrays and calls Step()
    // at a fixed timestep while a shot is rolling.
    // Coordinate space is the table's pixel space (1920x1080 reference,
    // origin top-left, y down), the same space the UI is built in.
    public static class SnookerPhysics
    {
        public const float BallRadius = 17f;
        public const float PocketCatchRadius = 30f;
        public const float CushionRestitution = 0.75f;
        public const float StopSpeed = 10f;      // px/s below which a ball stops
        public const float Damping = 1.15f; // raised from 0.8 so hard shots settle faster (~6 s -> ~4 s)       // exponential velocity decay / s

        // Advances the simulation by dt. Potted ball indices are appended
        // to pottedThisStep (each ball at most once per shot, since potted
        // balls are deactivated immediately).
        public static void Step(Vector2[] pos, Vector2[] vel, bool[] active,
            Vector2[] pockets, float tx0, float ty0, float tx1, float ty1,
            float dt, List<int> pottedThisStep)
        {
            float damp = Mathf.Exp(-Damping * dt);
            int n = pos.Length;
            for (int i = 0; i < n; i++)
            {
                if (!active[i]) continue;
                pos[i] += vel[i] * dt;
                vel[i] *= damp;
                if (vel[i].magnitude < StopSpeed) vel[i] = Vector2.zero;
                if (pos[i].x < tx0 + BallRadius) { pos[i].x = tx0 + BallRadius; vel[i].x = -vel[i].x * CushionRestitution; }
                if (pos[i].x > tx1 - BallRadius) { pos[i].x = tx1 - BallRadius; vel[i].x = -vel[i].x * CushionRestitution; }
                if (pos[i].y < ty0 + BallRadius) { pos[i].y = ty0 + BallRadius; vel[i].y = -vel[i].y * CushionRestitution; }
                if (pos[i].y > ty1 - BallRadius) { pos[i].y = ty1 - BallRadius; vel[i].y = -vel[i].y * CushionRestitution; }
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
                    Vector2 nrm = d / dist;
                    float overlap = 2f * BallRadius - dist;
                    pos[i] -= nrm * overlap * 0.5f;
                    pos[j] += nrm * overlap * 0.5f;
                    float vi = Vector2.Dot(vel[i], nrm);
                    float vj = Vector2.Dot(vel[j], nrm);
                    if (vi - vj > 0f)
                    {
                        vel[i] += nrm * (vj - vi);
                        vel[j] += nrm * (vi - vj);
                    }
                }
            }

            // Pockets.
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
        }

        public static bool AllStopped(Vector2[] vel, bool[] active)
        {
            for (int i = 0; i < vel.Length; i++)
                if (active[i] && vel[i] != Vector2.zero) return false;
            return true;
        }
    }
}
