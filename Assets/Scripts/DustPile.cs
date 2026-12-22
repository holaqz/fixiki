using UnityEngine;

namespace MicroRepair
{
    public class DustPile : MonoBehaviour
    {
        [Header("Dust Settings")]
        [SerializeField] private float maxAmount = 1.0f;
        [SerializeField] private float finishThreshold = 0.18f; // pops into vacuum when <= 18%
        private float _currentAmount = 1.0f;
        private Vector3 _initialScale = Vector3.one;
        private bool _isInitialized = false;

        public bool IsCleaned => !gameObject.activeInHierarchy || (_isInitialized && _currentAmount <= finishThreshold);

        public System.Action OnCleaned;

        private void Awake()
        {
            Init();
        }

        public void Init()
        {
            _currentAmount = maxAmount;
            _initialScale = transform.localScale;
            _isInitialized = true;
        }

        public void RestoreDust()
        {
            if (!_isInitialized)
            {
                _initialScale = transform.localScale;
                _isInitialized = true;
            }
            _currentAmount = maxAmount;
            transform.localScale = _initialScale;
            gameObject.SetActive(true);
        }

        public void Clean(float amount)
        {
            if (IsCleaned) return;

            _currentAmount -= amount;

            if (_currentAmount <= finishThreshold)
            {
                _currentAmount = 0f;
                OnCleaned?.Invoke();
                ProceduralAudio.Instance.PlayClick();
                gameObject.SetActive(false);
                return;
            }

            // Shrink visuals, but never smaller than 35% scale so it remains clearly visible
            float ratio = Mathf.Clamp(_currentAmount / maxAmount, 0.35f, 1f);
            transform.localScale = _initialScale * ratio;
        }
    }
}
