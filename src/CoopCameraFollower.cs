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

            Camera camera = GetComponent<Camera>();
            Vector3 position = target.position + new Vector3(0f, 1.1f, -10f);
            float aspect = Mathf.Max(0.5f, Screen.width * 0.5f / Screen.height);
            float halfWidth = camera.orthographicSize * aspect;

            PlayerTracker tracker = PlayerTracker.Instance;
            if (tracker.targetRoom != null)
            {
                IRoom room = tracker.targetRoom;
                if (room.transform != null)
                {
                    Vector2 bottomLeft = new(
                        room.BoundBottomLeft.x - room.TileSize / 2f + room.transform.position.x,
                        room.BoundBottomLeft.y - room.TileSize / 2f + room.transform.position.y);
                    Vector2 topRight = new(
                        room.TileSize * room.Width - room.TileSize
                            - room.BoundTopRight.x + room.TileSize / 2f
                            + room.transform.position.x,
                        room.TileSize * room.Height - room.TileSize
                            - room.BoundTopRight.y + room.TileSize / 2f
                            + room.transform.position.y);
                    ClampPosition(ref position, camera.orthographicSize, halfWidth, bottomLeft, topRight);
                }
            }
            else if (tracker.applyBound)
            {
                ClampPosition(
                    ref position,
                    camera.orthographicSize,
                    halfWidth,
                    tracker.customBottomLeftBound,
                    tracker.customTopRightBound);
            }

            transform.position = position;
        }

        private static void ClampPosition(
            ref Vector3 position,
            float halfHeight,
            float halfWidth,
            Vector2 bottomLeft,
            Vector2 topRight)
        {
            Vector2 roomSize = topRight - bottomLeft;
            if (halfWidth * 2f <= roomSize.x)
            {
                position.x = Mathf.Clamp(
                    position.x,
                    bottomLeft.x + halfWidth,
                    topRight.x - halfWidth);
            }
            else
            {
                position.x = bottomLeft.x + roomSize.x * 0.5f;
            }

            if (halfHeight * 2f <= roomSize.y)
            {
                position.y = Mathf.Clamp(
                    position.y,
                    bottomLeft.y + halfHeight,
                    topRight.y - halfHeight);
            }
            else
            {
                position.y = bottomLeft.y + roomSize.y * 0.5f;
            }
        }
    }
}

