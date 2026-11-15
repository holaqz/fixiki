using UnityEngine;

namespace MicroRepair
{
    public class ProceduralAudio : MonoBehaviour
    {
        private static ProceduralAudio _instance;
        public static ProceduralAudio Instance
        {
            get
            {
                if (_instance == null)
                {
                    GameObject go = new GameObject("ProceduralAudio");
                    _instance = go.AddComponent<ProceduralAudio>();
                    if (Application.isPlaying)
                    {
                        DontDestroyOnLoad(go);
                    }
                }
                return _instance;
            }
        }

        private AudioSource _oneShotSource;
        private AudioSource _loopSource;

        private AudioClip _vacuumClip;
        private AudioClip _solderClip;
        private AudioClip _clickClip;
        private AudioClip _successClip;

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(gameObject);
                return;
            }
            _instance = this;

            _oneShotSource = gameObject.AddComponent<AudioSource>();
            _oneShotSource.playOnAwake = false;

            _loopSource = gameObject.AddComponent<AudioSource>();
            _loopSource.playOnAwake = false;
            _loopSource.loop = true;

            _vacuumClip = CreateNoiseClip("VacuumNoise", 0.5f, 0.15f, true);
            _solderClip = CreateCrackleClip("SolderCrackle", 0.6f);
            _clickClip = CreateToneClip("Click", 800f, 0.06f);
            _successClip = CreateSuccessChime("SuccessChime");
        }

        public void PlayClick()
        {
            if (_oneShotSource != null && _clickClip != null)
                _oneShotSource.PlayOneShot(_clickClip, 0.6f);
        }

        public void PlaySuccess()
        {
            if (_oneShotSource != null && _successClip != null)
                _oneShotSource.PlayOneShot(_successClip, 0.8f);
        }

        public void SetLoopingSound(bool active, bool isVacuum)
        {
            if (_loopSource == null) return;

            if (!active)
            {
                if (_loopSource.isPlaying)
                    _loopSource.Stop();
                return;
            }

            AudioClip targetClip = isVacuum ? _vacuumClip : _solderClip;
            float targetVolume = isVacuum ? 0.35f : 0.45f;

            if (_loopSource.clip != targetClip || !_loopSource.isPlaying)
            {
                _loopSource.clip = targetClip;
                _loopSource.volume = targetVolume;
                _loopSource.Play();
            }
        }

        private AudioClip CreateNoiseClip(string name, float duration, float volume, bool lowPass)
        {
            int sampleRate = 44100;
            int samplesCount = (int)(sampleRate * duration);
            float[] samples = new float[samplesCount];

            float lastSample = 0f;
            for (int i = 0; i < samplesCount; i++)
            {
                float white = (Random.value * 2f - 1f) * volume;
                if (lowPass)
                {
                    lastSample = Mathf.Lerp(lastSample, white, 0.15f);
                    samples[i] = lastSample;
                }
                else
                {
                    samples[i] = white;
                }
            }

            AudioClip clip = AudioClip.Create(name, samplesCount, 1, sampleRate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        private AudioClip CreateCrackleClip(string name, float duration)
        {
            int sampleRate = 44100;
            int samplesCount = (int)(sampleRate * duration);
            float[] samples = new float[samplesCount];

            for (int i = 0; i < samplesCount; i++)
            {
                if (Random.value < 0.05f)
                    samples[i] = (Random.value * 2f - 1f) * 0.4f;
                else
                    samples[i] = (Random.value * 2f - 1f) * 0.05f;
            }

            AudioClip clip = AudioClip.Create(name, samplesCount, 1, sampleRate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        private AudioClip CreateToneClip(string name, float frequency, float duration)
        {
            int sampleRate = 44100;
            int samplesCount = (int)(sampleRate * duration);
            float[] samples = new float[samplesCount];

            for (int i = 0; i < samplesCount; i++)
            {
                float t = (float)i / sampleRate;
                float envelope = 1f - ((float)i / samplesCount);
                samples[i] = Mathf.Sin(2 * Mathf.PI * frequency * t) * envelope * 0.3f;
            }

            AudioClip clip = AudioClip.Create(name, samplesCount, 1, sampleRate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        private AudioClip CreateSuccessChime(string name)
        {
            int sampleRate = 44100;
            float duration = 1.2f;
            int samplesCount = (int)(sampleRate * duration);
            float[] samples = new float[samplesCount];

            float[] freqs = { 523.25f, 659.25f, 783.99f, 1046.50f }; // C5, E5, G5, C6
            float noteDuration = duration / freqs.Length;

            for (int i = 0; i < samplesCount; i++)
            {
                float t = (float)i / sampleRate;
                int noteIndex = Mathf.Clamp((int)(t / noteDuration), 0, freqs.Length - 1);
                float freq = freqs[noteIndex];
                float noteT = t - (noteIndex * noteDuration);
                float env = Mathf.Max(0f, 1f - (noteT / noteDuration));

                samples[i] = Mathf.Sin(2 * Mathf.PI * freq * t) * env * 0.25f;
            }

            AudioClip clip = AudioClip.Create(name, samplesCount, 1, sampleRate, false);
            clip.SetData(samples, 0);
            return clip;
        }
    }
}
