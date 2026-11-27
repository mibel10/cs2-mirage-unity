using UnityEngine;

namespace CS2Prototype.Multiplayer
{
    /// <summary>
    /// Attached to Head (4x) and Body (1x) colliders of RemotePlayerAvatar so local shots register against online friends.
    /// </summary>
    public class RemoteHitbox : MonoBehaviour
    {
        public RemotePlayerAvatar ownerAvatar;
        public bool isHead;
        public float damageMultiplier = 1f;
    }
}
