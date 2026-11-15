using UnityEngine;

namespace MicroRepair
{
    public class FanRotator : MonoBehaviour
    {
        [Header("Fan Rotation Settings")]
        [SerializeField] private Vector3 rotationAxis = Vector3.forward;
        [SerializeField] private float maxSpeed = 720f; // degrees per second
        [SerializeField] private float acceleration = 240f;
        [SerializeField] private bool startActive = false;

        public bool isSpinning;
        private float _currentSpeed = 0f;

        private void Start()
        {
            isSpinning = startActive;
            if (startActive) _currentSpeed = maxSpeed;
        }

        private void Update()
        {
            float targetSpeed = isSpinning ? maxSpeed : 0f;
            _currentSpeed = Mathf.MoveTowards(_currentSpeed, targetSpeed, acceleration * Time.deltaTime);

            if (_currentSpeed > 0.01f)
            {
                transform.Rotate(rotationAxis * (_currentSpeed * Time.deltaTime), Space.Self);
            }
        }

        public void StartSpinning()
        {
            isSpinning = true;
        }

        public void StopSpinning()
        {
            isSpinning = false;
        }
    }
}
