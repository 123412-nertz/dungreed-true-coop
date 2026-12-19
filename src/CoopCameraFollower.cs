using UnityEngine;

namespace DungreedTrueCoop
{
    internal sealed class CoopCameraFollower : MonoBehaviour
    {
        internal Transform target;

        private void LateUpdate()
        {
            if (target == null || PlayerTracker.Instance == null)
            {
                return;
            }

            Vector3 position = target.position + new Vector3(0f, 1.1f, -10f);
            transform.position = position;
        }
    }
}

