using UnityEngine;

namespace MicroRepair
{
    public enum CapacitorState
    {
        Dusty,
        BrokenSoldered,
        BrokenLoose,
        EmptySocket,
        NewPlaced,
        Repaired
    }

    public class FixableCapacitor : MonoBehaviour
    {
        [Header("State")]
        [SerializeField] private CapacitorState state = CapacitorState.Dusty;
        public CapacitorState State => state;

        [Header("Components & Visuals")]
        [SerializeField] private GameObject brokenCapacitorObject;
        [SerializeField] private GameObject newCapacitorObject;
        [SerializeField] private DustPile[] dustPiles;
        [SerializeField] private Renderer[] solderPadRenderers;
        [SerializeField] private ParticleSystem solderSparks;
        [SerializeField] private ParticleSystem blowoutSmoke;
        [SerializeField] private Light blowoutFlashLight;
        [SerializeField] private Transform bulgeDome;
        [SerializeField] private Transform[] ventPetals;
        [SerializeField] private ParticleSystem ventGasParticles;
        [SerializeField] private FanRotator fanToActivate;
        [SerializeField] private Light statusLight;

        [Header("Settings")]
        [SerializeField] private float desolderTimeRequired = 2.5f;
        [SerializeField] private float solderTimeRequired = 2.5f;
        [SerializeField] private float perContactDesolderTime = 1.6f;
        [SerializeField] private float perContactSolderTime = 1.6f;

        private readonly float[] _desolderTimers = new float[2];
        private readonly float[] _solderTimers = new float[2];
        private readonly bool[] _contactCompletedNotified = new bool[2];
        private Vector3 _newCapBaseLocalPos;
        private bool _newCapPosCached;
        private Vector3 _origDomeScale;
        private bool _domeScaleCached;
        private Quaternion[] _origPetalRots;
        private bool _petalRotsCached;
        private Coroutine _flashRoutine;
        private bool _brokenExtracted;
        private bool _externalNewCapActive;

        public bool IsPolarityReversed { get; private set; }
        public bool WasBlownByPolarity { get; private set; }
        public bool IsBrokenExtracted => _brokenExtracted;
        public bool IsExternalNewCapActive => _externalNewCapActive;
        public int ContactCount => (solderPadRenderers != null && solderPadRenderers.Length > 0) ? Mathf.Min(2, solderPadRenderers.Length) : 2;
        public System.Action OnContactProgressChanged;

        public int RemainingDustCount
        {
            get
            {
                if (dustPiles == null) return 0;
                int count = 0;
                foreach (var pile in dustPiles)
                {
                    if (pile != null && !pile.IsCleaned && pile.gameObject.activeInHierarchy)
                        count++;
                }
                return count;
            }
        }

        public int TotalDustCount => (dustPiles != null) ? dustPiles.Length : 0;

        public float SolderProgress
        {
            get
            {
                if (state == CapacitorState.BrokenSoldered || state == CapacitorState.NewPlaced)
                {
                    return (GetContactProgress(0) + GetContactProgress(1)) * 0.5f;
                }
                return 0f;
            }
        }

        public float GetContactProgress(int contactIndex)
        {
            int idx = Mathf.Clamp(contactIndex, 0, 1);
            if (state == CapacitorState.BrokenSoldered)
            {
                float req = Mathf.Max(0.1f, perContactDesolderTime > 0f ? perContactDesolderTime : desolderTimeRequired * 0.65f);
                return Mathf.Clamp01(_desolderTimers[idx] / req);
            }
            if (state == CapacitorState.NewPlaced)
            {
                float req = Mathf.Max(0.1f, perContactSolderTime > 0f ? perContactSolderTime : solderTimeRequired * 0.65f);
                return Mathf.Clamp01(_solderTimers[idx] / req);
            }
            if (state == CapacitorState.BrokenLoose || state == CapacitorState.EmptySocket || state == CapacitorState.Repaired)
            {
                return 1f;
            }
            return 0f;
        }

        public bool IsContactDone(int contactIndex)
        {
            int idx = Mathf.Clamp(contactIndex, 0, 1);
            if (state == CapacitorState.BrokenSoldered)
            {
                float req = Mathf.Max(0.1f, perContactDesolderTime > 0f ? perContactDesolderTime : desolderTimeRequired * 0.65f);
                return _desolderTimers[idx] >= req;
            }
            if (state == CapacitorState.NewPlaced)
            {
                float req = Mathf.Max(0.1f, perContactSolderTime > 0f ? perContactSolderTime : solderTimeRequired * 0.65f);
                return _solderTimers[idx] >= req;
            }
            return state == CapacitorState.BrokenLoose || state == CapacitorState.EmptySocket || state == CapacitorState.Repaired;
        }

        public Vector3 GetContactWorldPosition(int contactIndex)
        {
            if (solderPadRenderers != null && contactIndex >= 0 && contactIndex < solderPadRenderers.Length && solderPadRenderers[contactIndex] != null)
            {
                return solderPadRenderers[contactIndex].transform.position;
            }
            return transform.position;
        }

        public int FindClosestContactIndex(Vector3 worldPoint, float maxDistance)
        {
            if (solderPadRenderers == null || solderPadRenderers.Length == 0) return -1;
            int count = Mathf.Min(2, solderPadRenderers.Length);
            int bestIdx = -1;
            float bestDist = maxDistance;
            for (int i = 0; i < count; i++)
            {
                if (solderPadRenderers[i] == null) continue;
                float d = Vector3.Distance(worldPoint, solderPadRenderers[i].transform.position);
                if (d <= bestDist)
                {
                    bestDist = d;
                    bestIdx = i;
                }
            }
            return bestIdx;
        }

        public System.Action<CapacitorState> OnStateChanged;

        private void Awake()
        {
            CacheNewCapPos();
            CacheDeformationDefaults();
        }

        private void Start()
        {
            CacheNewCapPos();
            CacheDeformationDefaults();
            UpdateVisuals();
            CheckDustStatus();
        }

        private void CacheDeformationDefaults()
        {
            if (!_domeScaleCached && bulgeDome != null)
            {
                _origDomeScale = bulgeDome.localScale;
                _domeScaleCached = true;
            }
            if (!_petalRotsCached && ventPetals != null && ventPetals.Length > 0)
            {
                _origPetalRots = new Quaternion[ventPetals.Length];
                for (int i = 0; i < ventPetals.Length; i++)
                {
                    _origPetalRots[i] = ventPetals[i] != null ? ventPetals[i].localRotation : Quaternion.identity;
                }
                _petalRotsCached = true;
            }
        }

        public void ConfigureTopDeformation(Transform dome, Transform[] petals, ParticleSystem gasPs)
        {
            bulgeDome = dome;
            ventPetals = petals;
            ventGasParticles = gasPs;
            _domeScaleCached = false;
            _petalRotsCached = false;
            CacheDeformationDefaults();
        }

        private void ApplyVentDeformation(bool ruptured)
        {
            CacheDeformationDefaults();

            if (bulgeDome != null && _domeScaleCached)
            {
                bulgeDome.localScale = ruptured
                    ? new Vector3(_origDomeScale.x * 1.04f, _origDomeScale.y * 1.65f, _origDomeScale.z * 1.04f)
                    : _origDomeScale;
            }

            if (ventPetals != null && _petalRotsCached)
            {
                for (int i = 0; i < ventPetals.Length; i++)
                {
                    if (ventPetals[i] == null || i >= _origPetalRots.Length) continue;
                    ventPetals[i].localRotation = ruptured
                        ? _origPetalRots[i] * Quaternion.Euler(30f, 0f, 0f)
                        : _origPetalRots[i];
                }
            }

            if (ventGasParticles != null)
            {
                bool shouldVent = !_brokenExtracted && brokenCapacitorObject != null && brokenCapacitorObject.activeSelf &&
                    (state == CapacitorState.Dusty || state == CapacitorState.BrokenSoldered || state == CapacitorState.BrokenLoose);
                var em = ventGasParticles.emission;
                em.rateOverTime = ruptured ? 18f : 7f;
                if (shouldVent)
                {
                    if (!ventGasParticles.isPlaying) ventGasParticles.Play();
                }
                else
                {
                    if (ventGasParticles.isPlaying) ventGasParticles.Stop(false, ParticleSystemStopBehavior.StopEmitting);
                }
            }
        }

        private void CacheNewCapPos()
        {
            if (_newCapPosCached || newCapacitorObject == null) return;
            _newCapBaseLocalPos = newCapacitorObject.transform.localPosition;
            _newCapPosCached = true;
        }

        private void Update()
        {
            if (state == CapacitorState.Dusty)
            {
                CheckDustStatus();
            }
        }

        public bool CheckDustStatus()
        {
            if (RemainingDustCount == 0)
            {
                if (state == CapacitorState.Dusty)
                {
                    SetState(CapacitorState.BrokenSoldered);
                    ProceduralAudio.Instance.PlaySuccess();
                }
                return true;
            }

            return false;
        }

        public void ApplySolderHeat(float deltaTime, int contactIndex = -1)
        {
            if (state != CapacitorState.BrokenSoldered && state != CapacitorState.NewPlaced)
            {
                StopSolderHeat();
                return;
            }

            int idx = contactIndex;
            if (idx < 0)
            {
                idx = !IsContactDone(0) ? 0 : 1;
            }
            idx = Mathf.Clamp(idx, 0, 1);

            if (IsContactDone(idx))
            {
                StopSolderHeat();
                return;
            }

            if (solderSparks != null)
            {
                solderSparks.transform.position = GetContactWorldPosition(idx) + Vector3.up * 0.04f;
                if (!solderSparks.isPlaying)
                {
                    solderSparks.Play();
                }
            }

            ProceduralAudio.Instance.SetLoopingSound(true, false);

            if (state == CapacitorState.BrokenSoldered)
            {
                float req = Mathf.Max(0.1f, perContactDesolderTime > 0f ? perContactDesolderTime : desolderTimeRequired * 0.65f);
                _desolderTimers[idx] = Mathf.Min(_desolderTimers[idx] + deltaTime, req);
                UpdateSinglePadVisual(idx);

                if (_desolderTimers[idx] >= req && !_contactCompletedNotified[idx])
                {
                    _contactCompletedNotified[idx] = true;
                    ProceduralAudio.Instance.PlayClick();
                    OnContactProgressChanged?.Invoke();
                }

                if (IsContactDone(0) && IsContactDone(1))
                {
                    StopSolderHeat();
                    SetState(CapacitorState.BrokenLoose);
                }
            }
            else if (state == CapacitorState.NewPlaced)
            {
                float req = Mathf.Max(0.1f, perContactSolderTime > 0f ? perContactSolderTime : solderTimeRequired * 0.65f);
                _solderTimers[idx] = Mathf.Min(_solderTimers[idx] + deltaTime, req);
                UpdateSinglePadVisual(idx);

                if (_solderTimers[idx] >= req && !_contactCompletedNotified[idx])
                {
                    _contactCompletedNotified[idx] = true;
                    ProceduralAudio.Instance.PlayClick();
                    OnContactProgressChanged?.Invoke();
                }

                if (IsContactDone(0) && IsContactDone(1))
                {
                    StopSolderHeat();
                    ProceduralAudio.Instance.PlaySuccess();
                    SetState(CapacitorState.Repaired);
                }
            }
        }

        private void ResetContactTimers()
        {
            for (int i = 0; i < 2; i++)
            {
                _desolderTimers[i] = 0f;
                _solderTimers[i] = 0f;
                _contactCompletedNotified[i] = false;
            }
        }

        private void UpdateSinglePadVisual(int idx)
        {
            if (solderPadRenderers == null || idx < 0 || idx >= solderPadRenderers.Length || solderPadRenderers[idx] == null) return;
            var mat = solderPadRenderers[idx].material;
            if (mat == null) return;

            float p = GetContactProgress(idx);
            if (state == CapacitorState.BrokenSoldered)
            {
                mat.color = Color.Lerp(new Color(0.7f, 0.4f, 0.2f), new Color(0.95f, 0.65f, 0.2f), p);
            }
            else if (state == CapacitorState.NewPlaced)
            {
                mat.color = Color.Lerp(new Color(0.5f, 0.5f, 0.5f), new Color(0.95f, 0.95f, 0.95f), p);
            }
        }

        public void StopSolderHeat()
        {
            if (solderSparks != null && solderSparks.isPlaying)
            {
                solderSparks.Stop();
            }
            if (ProceduralAudio.HasInstance)
            {
                ProceduralAudio.Instance.SetLoopingSound(false, false);
            }
        }

        public bool TryRemoveBrokenCapacitor()
        {
            if (state != CapacitorState.BrokenLoose) return false;

            _brokenExtracted = true;
            ProceduralAudio.Instance.PlayClick();
            // Keep brokenCapacitorObject visible in the world as a persistent physical part!
            if (ventGasParticles != null && ventGasParticles.isPlaying)
            {
                ventGasParticles.Stop(false, ParticleSystemStopBehavior.StopEmitting);
            }
            SetState(CapacitorState.EmptySocket);
            return true;
        }

        public bool TryInsertNewCapacitor(bool reversedPolarity = false, bool useExternalVisual = false)
        {
            if (state != CapacitorState.EmptySocket) return false;

            CacheNewCapPos();
            IsPolarityReversed = reversedPolarity;
            _externalNewCapActive = useExternalVisual;
            ResetContactTimers();

            ProceduralAudio.Instance.PlayClick();
            if (newCapacitorObject != null)
            {
                if (useExternalVisual)
                {
                    newCapacitorObject.SetActive(false);
                }
                else
                {
                    newCapacitorObject.SetActive(true);
                    if (reversedPolarity)
                    {
                        newCapacitorObject.transform.localPosition = new Vector3(-_newCapBaseLocalPos.x, _newCapBaseLocalPos.y, _newCapBaseLocalPos.z);
                        newCapacitorObject.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
                    }
                    else
                    {
                        newCapacitorObject.transform.localPosition = _newCapBaseLocalPos;
                        newCapacitorObject.transform.localRotation = Quaternion.identity;
                    }
                }
            }
            SetState(CapacitorState.NewPlaced);
            return true;
        }

        public bool TryRemoveUnsolderedNewCapacitor()
        {
            if (state != CapacitorState.NewPlaced) return false;

            StopSolderHeat();
            _externalNewCapActive = false;
            IsPolarityReversed = false;
            ResetContactTimers();
            ProceduralAudio.Instance.PlayClick();
            SetState(CapacitorState.EmptySocket);
            return true;
        }

        public void UpdateSeatedPolarity(bool reversedPolarity)
        {
            if (state != CapacitorState.NewPlaced) return;
            if (IsPolarityReversed != reversedPolarity)
            {
                IsPolarityReversed = reversedPolarity;
                ResetContactTimers();
                OnContactProgressChanged?.Invoke();
            }
        }

        public void BindReplacementBrokenCapacitor(GameObject newBrokenObj, Transform dome, Transform[] petals, ParticleSystem gasPs)
        {
            brokenCapacitorObject = newBrokenObj;
            _brokenExtracted = false;
            ConfigureTopDeformation(dome, petals, gasPs);
        }

        public void ConfigureBlowoutFX(ParticleSystem smoke, Light flashLight)
        {
            blowoutSmoke = smoke;
            blowoutFlashLight = flashLight;
            if (blowoutFlashLight != null) blowoutFlashLight.enabled = false;
        }

        public void ExplodeReversedPolarity()
        {
            IsPolarityReversed = false;
            WasBlownByPolarity = true;
            _externalNewCapActive = false;
            ResetContactTimers();

            ProceduralAudio.Instance.PlayCapacitorPop();

            if (solderSparks != null)
            {
                solderSparks.Emit(40);
            }
            if (blowoutSmoke != null)
            {
                blowoutSmoke.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                blowoutSmoke.Play();
            }
            if (blowoutFlashLight != null)
            {
                if (_flashRoutine != null) StopCoroutine(_flashRoutine);
                _flashRoutine = StartCoroutine(BlowoutFlashRoutine());
            }

            if (newCapacitorObject != null)
            {
                newCapacitorObject.SetActive(false);
            }
            if (!_brokenExtracted && brokenCapacitorObject != null)
            {
                brokenCapacitorObject.SetActive(true);
                brokenCapacitorObject.transform.localRotation = Quaternion.Euler(8f, 0f, 14f);
                var r = brokenCapacitorObject.GetComponent<Renderer>();
                if (r != null && r.enabled && r.material != null)
                {
                    r.material.color = new Color(0.14f, 0.12f, 0.11f);
                }

                // Also visibly char and bulge the stylized Blender_Hero_Visual on polarity blowout
                Transform heroVis = brokenCapacitorObject.transform.Find("Blender_Hero_Visual");
                if (heroVis != null)
                {
                    heroVis.localScale = new Vector3(1.10f, 1.16f, 1.10f);
                    var mpb = new MaterialPropertyBlock();
                    Color charred = new Color(0.16f, 0.13f, 0.12f, 1f);
                    mpb.SetColor("_BaseColor", charred);
                    mpb.SetColor("_Color", charred);
                    foreach (var hr in heroVis.GetComponentsInChildren<Renderer>(true))
                    {
                        if (hr != null && hr.enabled) hr.SetPropertyBlock(mpb);
                    }
                }
            }

            SetState(CapacitorState.BrokenSoldered);
            ApplyVentDeformation(true);
        }

        private System.Collections.IEnumerator BlowoutFlashRoutine()
        {
            blowoutFlashLight.enabled = true;
            const float dur = 0.35f;
            float elapsed = 0f;
            while (elapsed < dur)
            {
                if (blowoutFlashLight == null) yield break;
                elapsed += Time.deltaTime;
                float t = 1f - Mathf.Clamp01(elapsed / dur);
                blowoutFlashLight.intensity = 14f * t * t;
                yield return null;
            }
            if (blowoutFlashLight != null)
            {
                blowoutFlashLight.intensity = 0f;
                blowoutFlashLight.enabled = false;
            }
            _flashRoutine = null;
        }

        private void SetState(CapacitorState newState)
        {
            state = newState;
            if (newState == CapacitorState.BrokenSoldered || newState == CapacitorState.NewPlaced)
            {
                ResetContactTimers();
            }
            UpdateVisuals();
            OnStateChanged?.Invoke(state);
            OnContactProgressChanged?.Invoke();

            if (state == CapacitorState.Repaired)
            {
                OnSystemRestored();
            }
        }

        private void UpdateVisuals()
        {
            switch (state)
            {
                case CapacitorState.Dusty:
                case CapacitorState.BrokenSoldered:
                    if (!_brokenExtracted && brokenCapacitorObject != null) brokenCapacitorObject.SetActive(true);
                    if (newCapacitorObject != null) newCapacitorObject.SetActive(false);
                    SetSolderPadsColor(new Color(0.7f, 0.4f, 0.2f)); // oxidized/dirty solder
                    SetStatusLight(Color.red);
                    break;

                case CapacitorState.BrokenLoose:
                    if (!_brokenExtracted && brokenCapacitorObject != null)
                    {
                        brokenCapacitorObject.SetActive(true);
                        // slight wobble/tilt to show it's loose
                        brokenCapacitorObject.transform.localRotation = Quaternion.Euler(0, 0, 12f);
                    }
                    if (newCapacitorObject != null) newCapacitorObject.SetActive(false);
                    SetSolderPadsColor(new Color(0.9f, 0.6f, 0.2f)); // molten look
                    break;

                case CapacitorState.EmptySocket:
                    // Do NOT hide brokenCapacitorObject after extraction — it stays in the world!
                    if (newCapacitorObject != null) newCapacitorObject.SetActive(false);
                    SetSolderPadsColor(new Color(0.5f, 0.5f, 0.5f)); // clean pads
                    break;

                case CapacitorState.NewPlaced:
                    if (!_brokenExtracted && brokenCapacitorObject != null) brokenCapacitorObject.SetActive(false);
                    if (newCapacitorObject != null)
                    {
                        if (_externalNewCapActive)
                        {
                            newCapacitorObject.SetActive(false);
                        }
                        else
                        {
                            CacheNewCapPos();
                            newCapacitorObject.SetActive(true);
                            if (IsPolarityReversed)
                            {
                                newCapacitorObject.transform.localPosition = new Vector3(-_newCapBaseLocalPos.x, _newCapBaseLocalPos.y, _newCapBaseLocalPos.z);
                                newCapacitorObject.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
                            }
                            else
                            {
                                newCapacitorObject.transform.localPosition = _newCapBaseLocalPos;
                                newCapacitorObject.transform.localRotation = Quaternion.identity;
                            }
                        }
                    }
                    SetSolderPadsColor(new Color(0.5f, 0.5f, 0.5f));
                    break;

                case CapacitorState.Repaired:
                    if (!_brokenExtracted && brokenCapacitorObject != null) brokenCapacitorObject.SetActive(false);
                    if (newCapacitorObject != null) newCapacitorObject.SetActive(!_externalNewCapActive);
                    SetSolderPadsColor(new Color(0.95f, 0.95f, 0.95f)); // shiny silver solder
                    SetStatusLight(Color.green);
                    break;
            }

            ApplyVentDeformation(WasBlownByPolarity);
        }

        private void SetSolderPadsColor(Color col)
        {
            if (solderPadRenderers == null) return;
            foreach (var r in solderPadRenderers)
            {
                if (r != null && r.material != null)
                {
                    r.material.color = col;
                }
            }
        }

        private void SetStatusLight(Color col)
        {
            if (statusLight != null)
            {
                statusLight.color = col;
                statusLight.intensity = 2f;
            }
        }

        private void OnSystemRestored()
        {
            if (fanToActivate != null)
            {
                fanToActivate.StartSpinning();
            }
        }

        // Configuration helper for setup script
        public void Configure(
            GameObject brokenCap,
            GameObject newCap,
            DustPile[] dusts,
            Renderer[] pads,
            ParticleSystem sparks,
            FanRotator fan,
            Light light)
        {
            brokenCapacitorObject = brokenCap;
            newCapacitorObject = newCap;
            dustPiles = dusts;
            solderPadRenderers = pads;
            solderSparks = sparks;
            fanToActivate = fan;
            statusLight = light;
        }
    }
}
