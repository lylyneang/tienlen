using UnityEngine;

namespace TienLen.MiniGames
{
    // Simple bot for the 6-ball Snooker variant: aim at the ghost-ball spot
    // so the lowest remaining ball heads for its nearest pocket, with a
    // small random angular error so the bot sometimes misses. Power scales
    // with the distance of the shot.
    public static class SnookerBot
    {
        private const float AimError = 0.07f;   // radians of random error
        private const float MinPower = 0.35f;
        private const float MaxPower = 0.95f;

        public static void ChooseShot(Vector2 cuePos, Vector2 targetPos, Vector2[] pockets,
            float ballRadius, out Vector2 dir, out float power)
        {
            int bestPocket = 0;
            float bestDist = float.MaxValue;
            for (int i = 0; i < pockets.Length; i++)
            {
                float d = Vector2.Distance(pockets[i], targetPos);
                if (d < bestDist) { bestDist = d; bestPocket = i; }
            }
            Vector2 toPocket = (pockets[bestPocket] - targetPos).normalized;
            Vector2 ghost = targetPos - toPocket * (2f * ballRadius);
            dir = (ghost - cuePos).normalized;
            float err = Random.Range(-AimError, AimError);
            float cs = Mathf.Cos(err), sn = Mathf.Sin(err);
            dir = new Vector2(dir.x * cs - dir.y * sn, dir.x * sn + dir.y * cs);
            float dist = Vector2.Distance(cuePos, ghost);
            power = Mathf.Clamp(dist / 1200f + Random.Range(0f, 0.3f), MinPower, MaxPower);
        }
    }
}
