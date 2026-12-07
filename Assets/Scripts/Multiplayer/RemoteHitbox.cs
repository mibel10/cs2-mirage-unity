using UnityEngine;

namespace CS2Prototype.Multiplayer
{
    /// <summary>
    /// Attached to the animated body parts of RemotePlayerAvatar; region rules are shared with offline hitboxes.
    /// </summary>
    public class RemoteHitbox : MonoBehaviour
    {
        public RemotePlayerAvatar ownerAvatar;
        public bool isHead;
        public float damageMultiplier = 1f;
    }
}
