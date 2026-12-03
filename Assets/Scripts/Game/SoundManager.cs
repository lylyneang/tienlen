using UnityEngine;
namespace TienLen.Game
{
    // Sound + music for the game, generated in code (no audio files needed).
    // Settings are saved on the phone with PlayerPrefs, so the player's
    // Music/Sound choices are remembered between sessions.
    //   Music : a gentle pentatonic loop, plays in the menu and in the game.
    //   Sound : short effects - button click, card select, card played,
    //           win jingle, lose jingle.
    // The Settings panel (built by UIManager) toggles both on/off.
    // Later, a real recorded music file can replace the generated loop.
    public class SoundManager : MonoBehaviour
    {
        public static SoundManager Instance;
        private AudioSource musicSource, sfxSource;
        private AudioClip clickClip, cardClip, playClip, winClip, loseClip, musicClip;

        public static bool MusicOn { get { return PlayerPrefs.GetInt("tienlen_music", 1) == 1; } }
        public static bool SoundOn { get { return PlayerPrefs.GetInt("tienlen_sound", 1) == 1; } }

        void Awake()
        {
            if (Instance == null) { Instance = this; DontDestroyOnLoad(gameObject); }
            else { Destroy(gameObject); return; }
            musicSource = gameObject.AddComponent<AudioSource>();
            musicSource.loop = true; musicSource.volume = 0.35f;
            sfxSource = gameObject.AddComponent<AudioSource>();
            sfxSource.volume = 0.8f;
            clickClip = Tone(880f, 0.06f);
            cardClip = Tone(520f, 0.07f);
            playClip = Tone(660f, 0.09f);
            winClip = Melody(new[] { 523f, 659f, 784f, 1047f }, 0.12f);
            loseClip = Melody(new[] { 392f, 330f, 262f }, 0.16f);
            musicClip = MusicLoop();
            ApplyMusic();
        }

        // ---------- generated clips ----------
        private static AudioClip Tone(float freq, float dur)
        {
            int rate = 22050; int n = Mathf.RoundToInt(rate * dur);
            var clip = AudioClip.Create("tone", n, 1, rate, false);
            var data = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / rate; float env = 1f - (float)i / n;
                data[i] = Mathf.Sin(2f * Mathf.PI * freq * t) * 0.5f * env;
            }
            clip.SetData(data, 0); return clip;
        }
        private static AudioClip Melody(float[] notes, float each)
        {
            int rate = 22050; int per = Mathf.RoundToInt(rate * each); int n = per * notes.Length;
            var clip = AudioClip.Create("melody", n, 1, rate, false);
            var data = new float[n];
            for (int k = 0; k < notes.Length; k++)
                for (int i = 0; i < per; i++)
                {
                    float t = (float)i / rate; float env = 1f - (float)i / per;
                    data[k * per + i] = Mathf.Sin(2f * Mathf.PI * notes[k] * t) * 0.5f * env;
                }
            clip.SetData(data, 0); return clip;
        }
        private static AudioClip MusicLoop()
        {
            // Gentle pentatonic loop, smooth note envelopes so it loops cleanly.
            float[] notes = { 523f, 587f, 659f, 784f, 659f, 587f, 523f, 392f, 440f, 523f, 587f, 659f, 587f, 523f, 440f, 392f };
            int rate = 22050; float each = 0.24f; int per = Mathf.RoundToInt(rate * each); int n = per * notes.Length;
            var clip = AudioClip.Create("music", n, 1, rate, false);
            var data = new float[n];
            for (int k = 0; k < notes.Length; k++)
                for (int i = 0; i < per; i++)
                {
                    float t = (float)i / rate;
                    float env = Mathf.Sin(Mathf.PI * (float)i / per);
                    data[k * per + i] = (Mathf.Sin(2f * Mathf.PI * notes[k] * t) + 0.4f * Mathf.Sin(2f * Mathf.PI * notes[k] * 0.5f * t)) * 0.3f * env;
                }
            clip.SetData(data, 0); return clip;
        }

        // ---------- music on/off ----------
        public void ApplyMusic()
        {
            if (musicSource == null) return;
            if (MusicOn)
            {
                musicSource.clip = musicClip;
                if (!musicSource.isPlaying) musicSource.Play();
            }
            else musicSource.Stop();
        }
        public static void SetMusic(bool on)
        {
            PlayerPrefs.SetInt("tienlen_music", on ? 1 : 0); PlayerPrefs.Save();
            if (Instance != null) Instance.ApplyMusic();
        }
        public static void SetSound(bool on)
        {
            PlayerPrefs.SetInt("tienlen_sound", on ? 1 : 0); PlayerPrefs.Save();
        }

        // ---------- sound effects (safe to call any time) ----------
        private void PlaySfx(AudioClip clip)
        {
            if (!SoundOn || sfxSource == null || clip == null) return;
            sfxSource.PlayOneShot(clip);
        }
        public static void Click() { if (Instance != null) Instance.PlaySfx(Instance.clickClip); }
        public static void Card() { if (Instance != null) Instance.PlaySfx(Instance.cardClip); }
        public static void Played() { if (Instance != null) Instance.PlaySfx(Instance.playClip); }
        public static void Win() { if (Instance != null) Instance.PlaySfx(Instance.winClip); }
        public static void Lose() { if (Instance != null) Instance.PlaySfx(Instance.loseClip); }
    }
}
