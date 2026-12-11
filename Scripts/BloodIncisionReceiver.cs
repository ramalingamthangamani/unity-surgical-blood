using UnityEngine;

namespace SurgicalBlood
{
    public class BloodIncisionReceiver : MonoBehaviour, IIncisionReceiver
    {
        [Header("Decal Asset")]
        [SerializeField] private GameObject bloodDecalPrefab;
        [SerializeField] private BloodSequenceData sequenceData;

        [Header("Incision Density")]
        [Tooltip("Minimum spacing between blood drops in meters (e.g. 0.025 = 2.5 cm).")]
        [SerializeField] private float minCutSpacing = 0.025f;

        private Vector3 lastCutPosition = Vector3.positiveInfinity;

        public void ReceiveIncision(Vector3 hitPoint, Vector3 hitNormal, Vector3 cutMotionDir, Transform hitBoneTransform)
        {
            if (bloodDecalPrefab == null) return;

            // Prevent stacking multiple decals on the exact same spot
            if (Vector3.Distance(hitPoint, lastCutPosition) < minCutSpacing)
                return;

            // Align projector: Blue axis (-normal) pushes INTO the skin, Up aligns with cut trajectory
            Vector3 flowDir = (cutMotionDir != Vector3.zero) ? cutMotionDir : Vector3.down;
            Vector3 projectedUp = Vector3.ProjectOnPlane(flowDir, hitNormal).normalized;
            if (projectedUp == Vector3.zero) projectedUp = Vector3.up;

            Quaternion decalRotation = Quaternion.LookRotation(-hitNormal, projectedUp);

            // Spawn slightly offset from surface to avoid Z-fighting
            Vector3 spawnPos = hitPoint + (hitNormal * 0.001f);
            GameObject decalInstance = Instantiate(bloodDecalPrefab, spawnPos, decalRotation);

            // Parent to the hit knee bone so the decals bend and flex with the leg
            decalInstance.transform.SetParent(hitBoneTransform != null ? hitBoneTransform : transform, true);

            // Trigger animation
            if (decalInstance.TryGetComponent<ModularBloodDecal>(out var decalAnimator))
            {
                decalAnimator.Play(sequenceData);
            }

            lastCutPosition = hitPoint;
        }

        public void ClearIncisionHistory()
        {
            lastCutPosition = Vector3.positiveInfinity;
        }
    }
}