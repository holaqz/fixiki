using UnityEngine;

namespace MicroRepair
{
    public class ProceduralAudio : MonoBehaviour
    {
        private static ProceduralAudio _instance;
        public static bool HasInstance => _instance != null;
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
        private AudioSource _fanHumSource;
        private bool _vacuumLoopActive;
        private bool _solderLoopActive;

        private AudioClip _vacuumClip;
        private AudioClip _solderClip;
        private AudioClip _clickClip;
        private AudioClip _successClip;
        private AudioClip _shockClip;
        private AudioClip _ratchetClip;
        private AudioClip _errorClip;
        private AudioClip _coinClip;
        private AudioClip _grappleClip;
        private AudioClip _bootBeepClip;
        private AudioClip _fanHumClip;
        private AudioClip _capPopClip;
        private AudioClip _tapeWrapClip;
        private AudioClip _probeBeepClip;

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

            _fanHumSource = gameObject.AddComponent<AudioSource>();
            _fanHumSource.playOnAwake = false;
            _fanHumSource.loop = true;

            _vacuumClip = CreateNoiseClip("VacuumNoise", 0.5f, 0.15f, true);
            _solderClip = CreateCrackleClip("SolderCrackle", 0.6f);
            _clickClip = CreateToneClip("Click", 800f, 0.06f);
            _successClip = CreateSuccessChime("SuccessChime");
            _shockClip = CreateElectricZapClip("ElectricShockZap", 0.28f);
            _ratchetClip = CreateRatchetClip("ScrewRatchet", 0.035f);
            _errorClip = CreateErrorBuzzClip("ErrorBuzz", 0.20f);
            _coinClip = CreateCoinChimeClip("CoinChime", 0.32f);
            _grappleClip = CreateGrappleShootClip("GrappleShoot", 0.18f);
            _bootBeepClip = CreateToneClip("BootPostBeep", 1000f, 0.14f);
            _fanHumClip = CreateFanHumClip("FanHum", 1.0f);
            _capPopClip = CreateCapacitorPopClip("CapacitorPop", 0.90f);
            _tapeWrapClip = CreateTapeWrapClip("TapeWrap", 0.075f);
            _probeBeepClip = CreateToneClip("ProbeBeep", 1350f, 0.075f);
        }

        private void OnDestroy()
        {
            if (_instance == this)
            {
                _instance = null;
            }
            DestroyClip(ref _vacuumClip);
            DestroyClip(ref _solderClip);
            DestroyClip(ref _clickClip);
            DestroyClip(ref _successClip);
            DestroyClip(ref _shockClip);
            DestroyClip(ref _ratchetClip);
            DestroyClip(ref _errorClip);
            DestroyClip(ref _coinClip);
            DestroyClip(ref _grappleClip);
            DestroyClip(ref _bootBeepClip);
            DestroyClip(ref _fanHumClip);
            DestroyClip(ref _capPopClip);
            DestroyClip(ref _tapeWrapClip);
            DestroyClip(ref _probeBeepClip);
        }

        private static void DestroyClip(ref AudioClip clip)
        {
            if (clip != null)
            {
                Destroy(clip);
                clip = null;
            }
        }

        public void PlayClick()
        {
            if (_oneShotSource != null && _clickClip != null)
                _oneShotSource.PlayOneShot(_clickClip, 0.3f);
        }

        public void PlaySuccess()
        {
            if (_oneShotSource != null && _successClip != null)
                _oneShotSource.PlayOneShot(_successClip, 0.4f);
        }

        public void PlayElectricShock()
        {
            if (_oneShotSource != null && _shockClip != null)
                _oneShotSource.PlayOneShot(_shockClip, 0.35f);
        }

        public void PlayRatchet()
        {
            if (_oneShotSource != null && _ratchetClip != null)
                _oneShotSource.PlayOneShot(_ratchetClip, 0.26f);
        }

        public void PlayErrorBuzz()
        {
            if (_oneShotSource != null && _errorClip != null)
                _oneShotSource.PlayOneShot(_errorClip, 0.25f);
        }

        public void PlayCoinChime()
        {
            if (_oneShotSource != null && _coinClip != null)
                _oneShotSource.PlayOneShot(_coinClip, 0.30f);
        }

        public void PlayGrappleShoot()
        {
            if (_oneShotSource != null && _grappleClip != null)
                _oneShotSource.PlayOneShot(_grappleClip, 0.24f);
        }

        public void PlayBootPostBeep()
        {
            if (_oneShotSource != null && _bootBeepClip != null)
                _oneShotSource.PlayOneShot(_bootBeepClip, 0.26f);
        }

        public void PlayCapacitorPop()
        {
            if (_oneShotSource != null && _capPopClip != null)
                _oneShotSource.PlayOneShot(_capPopClip, 0.42f);
        }

        public void PlayTapeWrap()
        {
            if (_oneShotSource != null && _tapeWrapClip != null)
                _oneShotSource.PlayOneShot(_tapeWrapClip, 0.24f);
        }

        public void PlayProbeBeep()
        {
            if (_oneShotSource != null && _probeBeepClip != null)
                _oneShotSource.PlayOneShot(_probeBeepClip, 0.20f);
        }

        public void SetFanHum(bool active)
        {
            if (_fanHumSource == null) return;

            if (!active)
            {
                if (_fanHumSource.isPlaying)
                    _fanHumSource.Stop();
                return;
            }

            if (_fanHumClip == null) return;
            _fanHumSource.volume = 0.10f;
            if (_fanHumSource.clip != _fanHumClip || !_fanHumSource.isPlaying)
            {
                _fanHumSource.clip = _fanHumClip;
                _fanHumSource.Play();
            }
        }

        public void SetLoopingSound(bool active, bool isVacuum)
        {
            if (_loopSource == null) return;

            if (isVacuum) _vacuumLoopActive = active;
            else _solderLoopActive = active;

            if (!_vacuumLoopActive && !_solderLoopActive)
            {
                if (_loopSource.isPlaying)
                    _loopSource.Stop();
                return;
            }

            bool useVacuum = active ? isVacuum : _vacuumLoopActive;
            AudioClip targetClip = useVacuum ? _vacuumClip : _solderClip;
            float targetVolume = useVacuum ? 0.175f : 0.225f;

            _loopSource.volume = targetVolume;
            if (_loopSource.clip != targetClip || !_loopSource.isPlaying)
            {
                _loopSource.clip = targetClip;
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

        private AudioClip CreateElectricZapClip(string name, float duration)
        {
            int sampleRate = 44100;
            int samplesCount = (int)(sampleRate * duration);
            float[] samples = new float[samplesCount];

            for (int i = 0; i < samplesCount; i++)
            {
                float t = (float)i / sampleRate;
                float env = Mathf.Pow(1f - ((float)i / samplesCount), 1.3f);
                // Crisp 60Hz/180Hz AC arc buzz layered with short high-voltage crackle bursts
                float buzz = Mathf.Sign(Mathf.Sin(2f * Mathf.PI * 110f * t)) * 0.35f
                    + Mathf.Sin(2f * Mathf.PI * 240f * t) * 0.2f;
                float crackle = (Random.value * 2f - 1f) * (Random.value < 0.22f ? 0.65f : 0.15f);
                samples[i] = Mathf.Clamp(buzz + crackle, -1f, 1f) * env * 0.45f;
            }

            AudioClip clip = AudioClip.Create(name, samplesCount, 1, sampleRate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        private AudioClip CreateRatchetClip(string name, float duration)
        {
            int sampleRate = 44100;
            int samplesCount = (int)(sampleRate * duration);
            float[] samples = new float[samplesCount];

            for (int i = 0; i < samplesCount; i++)
            {
                float t = (float)i / sampleRate;
                float norm = (float)i / samplesCount;
                float env = Mathf.Pow(1f - norm, 3.0f);
                float tick = Mathf.Sin(2f * Mathf.PI * 1950f * t) * 0.55f
                    + Mathf.Sin(2f * Mathf.PI * 3400f * t) * 0.25f
                    + (Random.value * 2f - 1f) * (norm < 0.2f ? 0.35f : 0.05f);
                samples[i] = Mathf.Clamp(tick, -1f, 1f) * env * 0.4f;
            }

            AudioClip clip = AudioClip.Create(name, samplesCount, 1, sampleRate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        private AudioClip CreateErrorBuzzClip(string name, float duration)
        {
            int sampleRate = 44100;
            int samplesCount = (int)(sampleRate * duration);
            float[] samples = new float[samplesCount];
            int half = samplesCount / 2;

            for (int i = 0; i < samplesCount; i++)
            {
                float t = (float)i / sampleRate;
                bool first = i < half;
                float freq = first ? 260f : 190f;
                float localNorm = first ? (float)i / half : (float)(i - half) / Mathf.Max(1, samplesCount - half);
                float env = Mathf.Clamp01(localNorm * 16f) * Mathf.Clamp01(1f - localNorm * 0.9f);
                float wave = Mathf.Sin(2f * Mathf.PI * freq * t) * 0.6f
                    + Mathf.Sin(2f * Mathf.PI * freq * 2f * t) * 0.22f;
                samples[i] = wave * env * 0.38f;
            }

            AudioClip clip = AudioClip.Create(name, samplesCount, 1, sampleRate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        private AudioClip CreateCoinChimeClip(string name, float duration)
        {
            int sampleRate = 44100;
            int samplesCount = (int)(sampleRate * duration);
            float[] samples = new float[samplesCount];
            float split = duration * 0.38f;

            for (int i = 0; i < samplesCount; i++)
            {
                float t = (float)i / sampleRate;
                float freq = t < split ? 1174.66f : 1567.98f; // D6 -> G6
                float noteT = t < split ? t : (t - split);
                float noteDur = t < split ? split : (duration - split);
                float env = Mathf.Clamp01(noteT * 90f) * Mathf.Pow(Mathf.Clamp01(1f - noteT / noteDur), 1.6f);
                float tone = Mathf.Sin(2f * Mathf.PI * freq * t) * 0.7f
                    + Mathf.Sin(2f * Mathf.PI * freq * 2f * t) * 0.18f;
                samples[i] = tone * env * 0.35f;
            }

            AudioClip clip = AudioClip.Create(name, samplesCount, 1, sampleRate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        private AudioClip CreateGrappleShootClip(string name, float duration)
        {
            int sampleRate = 44100;
            int samplesCount = (int)(sampleRate * duration);
            float[] samples = new float[samplesCount];

            float last = 0f;
            for (int i = 0; i < samplesCount; i++)
            {
                float t = (float)i / sampleRate;
                float norm = (float)i / samplesCount;
                float env = Mathf.Clamp01(norm * 10f) * Mathf.Pow(1f - norm, 1.4f);
                float white = (Random.value * 2f - 1f);
                float cutoff = Mathf.Lerp(0.08f, 0.38f, norm);
                last = Mathf.Lerp(last, white, cutoff);
                float zip = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(260f, 780f, norm) * t) * 0.22f;
                samples[i] = Mathf.Clamp(last * 0.65f + zip, -1f, 1f) * env * 0.4f;
            }

            AudioClip clip = AudioClip.Create(name, samplesCount, 1, sampleRate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        private AudioClip CreateFanHumClip(string name, float duration)
        {
            int sampleRate = 44100;
            int samplesCount = (int)(sampleRate * duration);
            float[] samples = new float[samplesCount];

            float last = 0f;
            for (int i = 0; i < samplesCount; i++)
            {
                float t = (float)i / sampleRate;
                float white = (Random.value * 2f - 1f) * 0.22f;
                last = Mathf.Lerp(last, white, 0.045f);
                float hum = Mathf.Sin(2f * Mathf.PI * 95f * t) * 0.16f
                    + Mathf.Sin(2f * Mathf.PI * 190f * t) * 0.05f;
                // Gentle loop-safe fade at very start/end edges
                float edge = Mathf.Clamp01(Mathf.Min(i, samplesCount - 1 - i) / 400f);
                samples[i] = (last + hum) * edge * 0.55f;
            }

            AudioClip clip = AudioClip.Create(name, samplesCount, 1, sampleRate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        private AudioClip CreateCapacitorPopClip(string name, float duration)
        {
            int sampleRate = 44100;
            int samplesCount = (int)(sampleRate * duration);
            float[] samples = new float[samplesCount];

            float hissLast = 0f;
            for (int i = 0; i < samplesCount; i++)
            {
                float t = (float)i / sampleRate;
                float bangEnv = Mathf.Exp(-t * 28f);
                float popFreq = Mathf.Lerp(210f, 52f, Mathf.Clamp01(t * 9f));
                float bang = Mathf.Sin(2f * Mathf.PI * popFreq * t) * bangEnv * 0.95f;

                float snapEnv = Mathf.Exp(-t * 110f);
                float snap = (Random.value * 2f - 1f) * snapEnv * 0.85f;

                float hissEnv = Mathf.Clamp01((t - 0.02f) * 35f) * Mathf.Pow(Mathf.Clamp01(1f - t / duration), 1.7f);
                float white = (Random.value * 2f - 1f);
                hissLast = Mathf.Lerp(hissLast, white, 0.24f);
                float hiss = hissLast * hissEnv * 0.45f;

                samples[i] = Mathf.Clamp(bang + snap + hiss, -1f, 1f) * 0.8f;
            }

            AudioClip clip = AudioClip.Create(name, samplesCount, 1, sampleRate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        private AudioClip CreateTapeWrapClip(string name, float duration)
        {
            int sampleRate = 44100;
            int samplesCount = (int)(sampleRate * duration);
            float[] samples = new float[samplesCount];

            float last = 0f;
            for (int i = 0; i < samplesCount; i++)
            {
                float t = (float)i / sampleRate;
                float norm = (float)i / samplesCount;
                float env = Mathf.Clamp01(norm * 14f) * Mathf.Pow(1f - norm, 1.8f);
                float white = (Random.value * 2f - 1f);
                last = Mathf.Lerp(last, white, 0.35f);
                float peel = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(950f, 1650f, norm) * t) * 0.18f;
                samples[i] = Mathf.Clamp(last * 0.72f + peel, -1f, 1f) * env * 0.55f;
            }

            AudioClip clip = AudioClip.Create(name, samplesCount, 1, sampleRate, false);
            clip.SetData(samples, 0);
            return clip;
        }
    }
}
