using UnityEngine;
using Match3Engine.Core;

namespace Match3Engine.View
{
    // The game's sounds. Every clip is synthesised when the game starts, so there are no audio files
    // to manage; a clip assigned in the Inspector is used instead of the made-up one, which is the way
    // to swap in real recordings later.
    public class GameAudio : MonoBehaviour
    {
        [Range(0f, 1f)] [SerializeField] private float volume = 0.6f;
        [SerializeField] private bool muted;

        [Header("Recordings (optional; empty slots are synthesised)")]
        [SerializeField] private AudioClip swapClip;
        [SerializeField] private AudioClip matchClip;
        [SerializeField] private AudioClip crateClip;
        [SerializeField] private AudioClip rocketClip;
        [SerializeField] private AudioClip blastClip;
        [SerializeField] private AudioClip colorBombClip;
        [SerializeField] private AudioClip propellerClip;
        [SerializeField] private AudioClip winClip;
        [SerializeField] private AudioClip loseClip;

        // Each cascade step plays the match sound a semitone higher, up to this many steps
        private const int maxCascadePitchSteps = 8;

        // The same sound is not started again within this many seconds; a fast bot would otherwise
        // stack dozens of copies into a roar
        private const float minRepeatGap = 0.05f;

        private const int sampleRate = 44100;

        // A few sources taking turns, so each sound keeps its own pitch while others play
        private const int voices = 8;
        private AudioSource[] sources;
        private int nextVoice;
        private readonly System.Collections.Generic.Dictionary<AudioClip, float> lastPlayed = new System.Collections.Generic.Dictionary<AudioClip, float>();

        public bool Muted
        {
            get { return muted; }
            set { muted = value; PlayerPrefs.SetInt("PuzzleUp.Muted", value ? 1 : 0); }
        }

        private void Awake()
        {
            sources = new AudioSource[voices];
            for (int i = 0; i < voices; i++)
            {
                sources[i] = gameObject.AddComponent<AudioSource>();
                sources[i].playOnAwake = false;
                sources[i].spatialBlend = 0f;
            }

            muted = PlayerPrefs.GetInt("PuzzleUp.Muted", muted ? 1 : 0) == 1;

            if (swapClip == null) swapClip = Make("Swap", 0.09f, SwapWave);
            if (matchClip == null) matchClip = Make("Match", 0.16f, PopWave);
            if (crateClip == null) crateClip = Make("Crate", 0.14f, KnockWave);
            if (rocketClip == null) rocketClip = Make("Rocket", 0.35f, WhooshWave);
            if (blastClip == null) blastClip = Make("Blast", 0.6f, BoomWave);
            if (colorBombClip == null) colorBombClip = Make("ColorBomb", 0.55f, SparkleWave);
            if (propellerClip == null) propellerClip = Make("Propeller", 0.5f, WhirrWave);
            if (winClip == null) winClip = Make("Win", 0.9f, FanfareWave);
            if (loseClip == null) loseClip = Make("Lose", 0.7f, SighWave);
        }

        // ---------- What the game calls ----------

        public void Swap() { Play(swapClip, 1f, 0.5f); }

        // cascade is 0 for the move's own match, 1 for the first chain reaction, and so on
        public void Match(int cascade)
        {
            float pitch = Mathf.Pow(2f, Mathf.Min(cascade, maxCascadePitchSteps) / 12f);
            Play(matchClip, pitch, 0.8f);
        }

        public void CrateHit() { Play(crateClip, Random.Range(0.95f, 1.05f), 0.7f); }

        public void PowerUp(TileType type)
        {
            switch (type)
            {
                case TileType.RocketHorizontal:
                case TileType.RocketVertical: Play(rocketClip, Random.Range(0.95f, 1.08f), 0.8f); break;
                case TileType.TNT: Play(blastClip, 1f, 1f); break;
                case TileType.Propeller: Play(propellerClip, Random.Range(0.95f, 1.08f), 0.8f); break;
                case TileType.ColorBomb: Play(colorBombClip, 1f, 0.9f); break;
            }
        }

        public void Win() { Play(winClip, 1f, 1f); }
        public void Lose() { Play(loseClip, 1f, 0.8f); }

        private void Play(AudioClip clip, float pitch, float loudness)
        {
            if (muted || clip == null || sources == null) return;

            float now = Time.unscaledTime;
            float last;
            if (lastPlayed.TryGetValue(clip, out last) && now - last < minRepeatGap) return;
            lastPlayed[clip] = now;

            AudioSource source = sources[nextVoice];
            nextVoice = (nextVoice + 1) % voices;

            source.Stop();
            source.clip = clip;
            source.pitch = pitch;
            source.volume = volume * loudness;
            source.Play();
        }

        // ---------- Synthesis ----------

        private delegate float Wave(float t, float length);

        private static AudioClip Make(string name, float seconds, Wave wave)
        {
            int count = Mathf.CeilToInt(seconds * sampleRate);
            float[] samples = new float[count];

            for (int i = 0; i < count; i++)
            {
                float t = (float)i / sampleRate;
                samples[i] = Mathf.Clamp(wave(t, seconds), -1f, 1f);
            }

            // A few milliseconds of fade at each end, so no clip starts or stops with a click
            int fade = Mathf.Min(count / 2, sampleRate / 400);
            for (int i = 0; i < fade; i++)
            {
                float k = (float)i / fade;
                samples[i] *= k;
                samples[count - 1 - i] *= k;
            }

            AudioClip clip = AudioClip.Create(name, count, 1, sampleRate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        private static float Sine(float frequency, float t) { return Mathf.Sin(2f * Mathf.PI * frequency * t); }

        // Fixed-seed noise, so every run sounds the same
        private static readonly System.Random noiseRandom = new System.Random(7);
        private static float Noise() { return (float)(noiseRandom.NextDouble() * 2.0 - 1.0); }

        // A soft click as the tiles slide
        private static float SwapWave(float t, float length)
        {
            return 0.35f * Sine(500f + 900f * t / length, t) * Mathf.Exp(-t * 40f);
        }

        // A bubbly pop: a tone that glides up quickly, with a bright overtone
        private static float PopWave(float t, float length)
        {
            float frequency = 620f + 700f * Mathf.Min(1f, t / 0.05f);
            float envelope = Mathf.Exp(-t * 26f);
            return envelope * (0.6f * Sine(frequency, t) + 0.2f * Sine(frequency * 2f, t));
        }

        // A dull wooden knock
        private static float KnockWave(float t, float length)
        {
            float envelope = Mathf.Exp(-t * 38f);
            return envelope * (0.6f * Sine(180f, t) + 0.25f * Sine(310f, t) + 0.25f * Noise() * Mathf.Exp(-t * 90f));
        }

        // Rushing air whose pitch climbs as the rocket flies
        private static float lowPassState;
        private static float WhooshWave(float t, float length)
        {
            float progress = t / length;
            float cutoff = Mathf.Lerp(0.05f, 0.5f, progress);
            lowPassState += cutoff * (Noise() - lowPassState);
            float envelope = Mathf.Sin(Mathf.PI * progress);
            return envelope * (0.7f * lowPassState + 0.15f * Sine(300f + 900f * progress, t));
        }

        // A low thump with a burst of rumble
        private static float boomState;
        private static float BoomWave(float t, float length)
        {
            boomState += 0.08f * (Noise() - boomState);
            float thump = Sine(70f * Mathf.Exp(-t * 3f) + 30f, t) * Mathf.Exp(-t * 6f);
            float rumble = boomState * 3f * Mathf.Exp(-t * 5f);
            return 0.75f * thump + 0.5f * rumble;
        }

        // Blades beating the air, faster and higher as it gets away
        private static float WhirrWave(float t, float length)
        {
            float progress = t / length;
            float beat = 0.6f + 0.4f * Sine(24f + 10f * progress, t);
            float tone = Sine(230f + 160f * progress, t) + 0.4f * Sine(460f + 320f * progress, t);
            return 0.35f * beat * tone * Mathf.Sin(Mathf.PI * Mathf.Sqrt(progress));
        }

        // A quick run of bright, rising notes
        private static float SparkleWave(float t, float length)
        {
            float[] notes = { 1046.5f, 1318.5f, 1568f, 2093f, 2637f };
            int note = Mathf.Min(notes.Length - 1, (int)(t / 0.06f));
            float local = t - note * 0.06f;
            return 0.35f * Sine(notes[note], t) * Mathf.Exp(-local * 18f) * (1f - t / length);
        }

        // C - E - G - high C, the last held
        private static float FanfareWave(float t, float length)
        {
            float[] notes = { 523.25f, 659.25f, 783.99f, 1046.5f };
            float step = 0.12f;
            int note = Mathf.Min(notes.Length - 1, (int)(t / step));
            float local = t - note * step;
            float decay = note == notes.Length - 1 ? 3f : 10f;
            float tone = Sine(notes[note], t) + 0.3f * Sine(notes[note] * 2f, t) + 0.15f * Sine(notes[note] * 3f, t);
            return 0.35f * tone * Mathf.Exp(-local * decay);
        }

        // Two falling notes
        private static float SighWave(float t, float length)
        {
            float frequency = t < 0.3f ? 392f : 311.13f;
            float local = t < 0.3f ? t : t - 0.3f;
            float bend = 1f - 0.06f * Mathf.Min(1f, local / 0.3f);
            return 0.35f * (Sine(frequency * bend, t) + 0.25f * Sine(frequency * 2f * bend, t)) * Mathf.Exp(-local * 4f);
        }
    }
}
