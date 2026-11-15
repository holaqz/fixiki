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
        [SerializeField] private FanRotator fanToActivate;
        [SerializeField] private Light statusLight;

        [Header("Settings")]
        [SerializeField] private float desolderTimeRequired = 2.5f;
        [SerializeField] private float solderTimeRequired = 2.5f;

        private float _desolderTimer = 0f;
        private float _solderTimer = 0f;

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
                if (state == CapacitorState.BrokenSoldered)
                    return Mathf.Clamp01(_desolderTimer / desolderTimeRequired);
                if (state == CapacitorState.NewPlaced)
                    return Mathf.Clamp01(_solderTimer / solderTimeRequired);
                return 0f;
            }
        }

        public System.Action<CapacitorState> OnStateChanged;

        private void Start()
        {
            UpdateVisuals();
            CheckDustStatus();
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

        public void ApplySolderHeat(float deltaTime)
        {
            if (solderSparks != null && !solderSparks.isPlaying)
            {
                solderSparks.Play();
            }

            ProceduralAudio.Instance.SetLoopingSound(true, false);

            if (state == CapacitorState.BrokenSoldered)
            {
                _desolderTimer += deltaTime;
                if (_desolderTimer >= desolderTimeRequired)
                {
                    ProceduralAudio.Instance.PlayClick();
                    SetState(CapacitorState.BrokenLoose);
                }
            }
            else if (state == CapacitorState.NewPlaced)
            {
                _solderTimer += deltaTime;
                if (_solderTimer >= solderTimeRequired)
                {
                    ProceduralAudio.Instance.PlaySuccess();
                    SetState(CapacitorState.Repaired);
                }
            }
        }

        public void StopSolderHeat()
        {
            if (solderSparks != null && solderSparks.isPlaying)
            {
                solderSparks.Stop();
            }
            ProceduralAudio.Instance.SetLoopingSound(false, false);
        }

        public bool TryRemoveBrokenCapacitor()
        {
            if (state != CapacitorState.BrokenLoose) return false;

            ProceduralAudio.Instance.PlayClick();
            if (brokenCapacitorObject != null)
            {
                brokenCapacitorObject.SetActive(false);
            }
            SetState(CapacitorState.EmptySocket);
            return true;
        }

        public bool TryInsertNewCapacitor()
        {
            if (state != CapacitorState.EmptySocket) return false;

            ProceduralAudio.Instance.PlayClick();
            if (newCapacitorObject != null)
            {
                newCapacitorObject.SetActive(true);
            }
            SetState(CapacitorState.NewPlaced);
            return true;
        }

        private void SetState(CapacitorState newState)
        {
            state = newState;
            UpdateVisuals();
            OnStateChanged?.Invoke(state);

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
                    if (brokenCapacitorObject != null) brokenCapacitorObject.SetActive(true);
                    if (newCapacitorObject != null) newCapacitorObject.SetActive(false);
                    SetSolderPadsColor(new Color(0.7f, 0.4f, 0.2f)); // oxidized/dirty solder
                    SetStatusLight(Color.red);
                    break;

                case CapacitorState.BrokenLoose:
                    if (brokenCapacitorObject != null)
                    {
                        brokenCapacitorObject.SetActive(true);
                        // slight wobble/tilt to show it's loose
                        brokenCapacitorObject.transform.localRotation = Quaternion.Euler(0, 0, 12f);
                    }
                    if (newCapacitorObject != null) newCapacitorObject.SetActive(false);
                    SetSolderPadsColor(new Color(0.9f, 0.6f, 0.2f)); // molten look
                    break;

                case CapacitorState.EmptySocket:
                    if (brokenCapacitorObject != null) brokenCapacitorObject.SetActive(false);
                    if (newCapacitorObject != null) newCapacitorObject.SetActive(false);
                    SetSolderPadsColor(new Color(0.5f, 0.5f, 0.5f)); // clean pads
                    break;

                case CapacitorState.NewPlaced:
                    if (brokenCapacitorObject != null) brokenCapacitorObject.SetActive(false);
                    if (newCapacitorObject != null)
                    {
                        newCapacitorObject.SetActive(true);
                        newCapacitorObject.transform.localRotation = Quaternion.identity;
                    }
                    SetSolderPadsColor(new Color(0.5f, 0.5f, 0.5f));
                    break;

                case CapacitorState.Repaired:
                    if (brokenCapacitorObject != null) brokenCapacitorObject.SetActive(false);
                    if (newCapacitorObject != null) newCapacitorObject.SetActive(true);
                    SetSolderPadsColor(new Color(0.95f, 0.95f, 0.95f)); // shiny silver solder
                    SetStatusLight(Color.green);
                    break;
            }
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
