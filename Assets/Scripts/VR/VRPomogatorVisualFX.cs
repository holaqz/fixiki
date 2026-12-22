using UnityEngine;

namespace MicroRepair.VR
{
    /// <summary>
    /// Subtle living Pixar-style idle animation for the Blender Pomogator drone's side hover-thruster wings.
    /// Zero allocations, purely visual, never touches gameplay colliders or transforms.
    /// </summary>
    public class VRPomogatorVisualFX : MonoBehaviour
    {
        [SerializeField] private Transform leftWing;
        [SerializeField] private Transform rightWing;
        [SerializeField] private float tiltAmplitudeDeg = 7.5f;
        [SerializeField] private float tiltFrequency = 2.4f;
        [SerializeField] private float bobAmplitude = 0.0045f;

        private Vector3 _leftBasePos;
        private Vector3 _rightBasePos;
        private Quaternion _leftBaseRot;
        private Quaternion _rightBaseRot;
        private bool _initialized;

        public void Configure(Transform left, Transform right)
        {
            leftWing = left;
            rightWing = right;
            CacheBasePose();
        }

        private void Awake()
        {
            CacheBasePose();
        }

        private void CacheBasePose()
        {
            if (leftWing != null)
            {
                _leftBasePos = leftWing.localPosition;
                _leftBaseRot = leftWing.localRotation;
            }
            if (rightWing != null)
            {
                _rightBasePos = rightWing.localPosition;
                _rightBaseRot = rightWing.localRotation;
            }
            _initialized = (leftWing != null || rightWing != null);
        }

        private void Update()
        {
            if (!_initialized) return;

            float t = Time.time * tiltFrequency;
            float pitch = Mathf.Sin(t) * tiltAmplitudeDeg;
            float roll = Mathf.Cos(t * 0.75f) * (tiltAmplitudeDeg * 0.45f);
            float yOff = Mathf.Sin(t * 1.5f) * bobAmplitude;

            if (leftWing != null)
            {
                leftWing.localPosition = _leftBasePos + new Vector3(0f, yOff, 0f);
                leftWing.localRotation = _leftBaseRot * Quaternion.Euler(pitch, 0f, roll);
            }

            if (rightWing != null)
            {
                rightWing.localPosition = _rightBasePos + new Vector3(0f, yOff, 0f);
                rightWing.localRotation = _rightBaseRot * Quaternion.Euler(pitch, 0f, -roll);
            }
        }
    }
}
