using UnityEngine;

namespace FossilAR.UI.StartMenu
{
    /// <summary>
    /// Fa oscillare i fossili del menu attorno alla posa impostata nella scena.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class StartMenuFloatingMotion : MonoBehaviour
    {
        [SerializeField] private float bobAmplitude = 0.016f;
        [SerializeField] private float bobFrequency = 0.85f;
        [SerializeField] private Vector3 swayAngles = new Vector3(2.2f, 5.5f, 1.8f);
        [SerializeField] private float swayFrequency = 0.55f;
        [SerializeField] private float phaseOffset;

        private Vector3 baseLocalPosition;
        private Quaternion baseLocalRotation;

        private void Awake()
        {
            baseLocalPosition = transform.localPosition;
            baseLocalRotation = transform.localRotation;
        }

        private void Update()
        {
            // Ogni frame riparte dalla posa iniziale, così lo spostamento non si accumula.
            float t = Time.unscaledTime + phaseOffset;
            float bob = Mathf.Sin(t * bobFrequency * Mathf.PI * 2f) * bobAmplitude;
            transform.localPosition = baseLocalPosition + new Vector3(0f, bob, 0f);

            float sx = Mathf.Sin(t * swayFrequency * Mathf.PI * 2f) * swayAngles.x;
            float sy = Mathf.Cos(t * swayFrequency * 0.83f * Mathf.PI * 2f) * swayAngles.y;
            float sz = Mathf.Sin(t * swayFrequency * 0.67f * Mathf.PI * 2f + 0.9f) * swayAngles.z;
            transform.localRotation = baseLocalRotation * Quaternion.Euler(sx, sy, sz);
        }
    }
}
