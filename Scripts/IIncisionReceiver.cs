using UnityEngine;

namespace SurgicalBlood
{
    public interface IIncisionReceiver
    {
        void ReceiveIncision(Vector3 hitPoint, Vector3 hitNormal, Vector3 cutMotionDir, Transform hitBoneTransform);
    }
}