using UnityEngine;

namespace TrainCrewCCTV.Server.Plugin.Runtime
{
    /// <summary>Calibrated camera pose derived from a live door anchor, never a station coordinate.</summary>
    public readonly struct CameraPose
    {
        public readonly Vector3 Position;
        public readonly Quaternion Rotation;
        public CameraPose(Vector3 position, Quaternion rotation) { Position = position; Rotation = rotation; }

        public static CameraPose FromDoorAnchor(Transform doorAnchor, bool platformOnLeft, float sideDistance, float height, float lookAhead, float targetHeight)
        {
            Vector3 side = platformOnLeft ? -doorAnchor.right : doorAnchor.right;
            Vector3 position = doorAnchor.position + side * sideDistance + Vector3.up * height;
            Vector3 target = doorAnchor.position + doorAnchor.forward * lookAhead + Vector3.up * targetHeight;
            return new CameraPose(position, Quaternion.LookRotation(target - position, Vector3.up));
        }
    }
}
