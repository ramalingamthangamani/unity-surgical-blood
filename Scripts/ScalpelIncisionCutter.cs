using UnityEngine;

namespace SurgicalBlood
{
    public class ScalpelIncisionCutter : MonoBehaviour
    {
        [Header("Blade Alignment")]
        [Tooltip("Transform located at the cutting edge of the blade.")]
        [SerializeField] private Transform bladeCuttingEdge;

        [Tooltip("Blade penetration depth to register a skin cut (in meters).")]
        [SerializeField] private float contactDepth = 0.015f; // 1.5 cm

        [Header("Detection Filter")]
        [SerializeField] private LayerMask patientLayer = ~0;

        private Vector3 previousTipPos;

        private void Start()
        {
            if (bladeCuttingEdge == null) bladeCuttingEdge = transform;
            previousTipPos = bladeCuttingEdge.position;
        }

        private void Update()
        {
            CheckBladeIncision();
            previousTipPos = bladeCuttingEdge.position;
        }

        private void CheckBladeIncision()
        {
            Vector3 cutDirection = (bladeCuttingEdge.position - previousTipPos).normalized;

            // Cast a short ray downward from the sharp edge
            Ray ray = new Ray(bladeCuttingEdge.position, -bladeCuttingEdge.up);

            if (Physics.Raycast(ray, out RaycastHit hit, contactDepth, patientLayer))
            {
                // Trigger receiver through interface (zero direct coupling)
                if (hit.collider.TryGetComponent<IIncisionReceiver>(out var receiver))
                {
                    receiver.ReceiveIncision(hit.point, hit.normal, cutDirection, hit.collider.transform);
                }
            }
        }

        private void OnDrawGizmosSelected()
        {
            if (bladeCuttingEdge == null) return;
            Gizmos.color = Color.red;
            Gizmos.DrawRay(bladeCuttingEdge.position, -bladeCuttingEdge.up * contactDepth);
        }
    }
}