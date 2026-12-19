using BNG;
using UnityEngine;

namespace MicroRepair.VR
{
    /// <summary>
    /// Optional golden 3-legged transistor collectible hidden around the giant PC.
    /// Emits golden particles and plays a chime on touch/collection.
    /// </summary>
    public class VRCollectibleTransistor : MonoBehaviour
    {
        [Header("Collectible Visuals")]
        [SerializeField] private Transform visualRoot;
        [SerializeField] private ParticleSystem sparkleParticles;
        [SerializeField] private Collider collectTrigger;
        [SerializeField] private float spinSpeed = 75f;
        [SerializeField] private float bobAmplitude = 0.06f;

        private VRTransistorCoinManager _manager;
        private Vector3 _baseLocalPos;
        private bool _collected;

        public bool IsCollected => _collected;
        public int SpawnSlotIndex { get; private set; } = -1;

        private void Update()
        {
            if (_collected || visualRoot == null) return;

            visualRoot.Rotate(Vector3.up, spinSpeed * Time.deltaTime, Space.Self);
            float yOff = Mathf.Sin(Time.time * 2.4f) * bobAmplitude;
            visualRoot.localPosition = _baseLocalPos + new Vector3(0f, yOff, 0f);
        }

        private void OnTriggerEnter(Collider other)
        {
            if (_collected || other == null) return;

            if (other.GetComponentInParent<Grabber>() != null ||
                other.GetComponentInParent<BNGPlayerController>() != null ||
                other.GetComponentInParent<CharacterController>() != null)
            {
                Collect();
            }
        }

        public void Configure(Transform visual, ParticleSystem particles, Collider triggerCol)
        {
            visualRoot = visual;
            sparkleParticles = particles;
            collectTrigger = triggerCol;
            if (visualRoot != null) _baseLocalPos = visualRoot.localPosition;
        }

        public void PlaceAtSpawn(VRTransistorCoinManager manager, int slotIndex, Transform spawnPoint)
        {
            _manager = manager;
            SpawnSlotIndex = slotIndex;
            _collected = false;

            if (spawnPoint != null)
            {
                transform.position = spawnPoint.position;
                transform.rotation = spawnPoint.rotation;
            }

            gameObject.SetActive(true);
            if (visualRoot != null)
            {
                _baseLocalPos = Vector3.zero;
                visualRoot.localPosition = _baseLocalPos;
                visualRoot.gameObject.SetActive(true);
            }
            if (collectTrigger != null) collectTrigger.enabled = true;
            if (sparkleParticles != null) sparkleParticles.Play();
        }

        public void ForceCollectForTest()
        {
            Collect();
        }

        private void Collect()
        {
            if (_collected) return;
            _collected = true;

            if (collectTrigger != null) collectTrigger.enabled = false;
            if (visualRoot != null) visualRoot.gameObject.SetActive(false);

            if (sparkleParticles != null)
            {
                sparkleParticles.Emit(24);
                sparkleParticles.Stop(false, ParticleSystemStopBehavior.StopEmitting);
            }

            ProceduralAudio.Instance.PlayCoinChime();
            VRHaptics.PulseBoth(0.5f, 0.45f, 0.1f);
            _manager?.NotifyCollected(this);
        }
    }
}
