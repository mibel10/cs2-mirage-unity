using UnityEngine;

namespace CS2Prototype.Core
{
    /// <summary>
    /// Holds map-specific spawns, bombsites, waypoints, and realistic atmosphere settings for each playable map.
    /// </summary>
    public class MapDefinition : MonoBehaviour
    {
        public string mapId = "mirage";
        public string displayName = "DE_MIRAGE";
        public string subtitle = "A Site • Mid • B Apps";

        [Tooltip("Playable world X/Z footprint for the full-map radar. Leave empty for defaults.")]
        public Rect radarBounds;
        public float radarDeckHeight = 2.35f;
        internal Rect RadarWorldBounds
        {
            get
            {
                if (radarBounds.width > 0f && radarBounds.height > 0f) return radarBounds;
                switch (mapId)
                {
                    case "training": return new Rect(transform.position.x - 28f, transform.position.z - 22f, 56f, 56f);
                    default: return new Rect(transform.position.x - 42f, transform.position.z - 40f, 84f, 80f);
                }
            }
        }

        [Header("Fixed Spawn Areas & Bombsites")]
        public Transform ctSpawnPoint;
        public Transform tSpawnPoint;
        public Transform[] tBotSpawnPoints;
        public Transform[] ctBotSpawnPoints;
        public Transform[] waypoints;
        public Transform bombSiteA;
        public Transform bombSiteB;

        [Header("Menu Camera Preview")]
        public Vector3 menuCamCenter = new Vector3(10f, 3f, -4f);
        public float menuCamRadius = 32f;
        public float menuCamHeight = 14f;

        [Header("Realistic Lighting & Atmosphere")]
        public Color sunColor = new Color(1.0f, 0.93f, 0.82f);
        public float sunIntensity = 1.25f;
        public Vector3 sunEuler = new Vector3(44f, -36f, 0f);
        public Color skyColor = new Color(0.56f, 0.66f, 0.78f);
        public Color ambientSky = new Color(0.42f, 0.50f, 0.60f);
        public Color ambientEquator = new Color(0.40f, 0.36f, 0.31f);
        public Color ambientGround = new Color(0.18f, 0.16f, 0.14f);
        public Color fogColor = new Color(0.68f, 0.64f, 0.58f);
        public float fogDensity = 0.0055f;

        /// Lift only underlit ambient colors, without adding lights or changing sun/shadow direction.
        internal static Color AmbientReadability(Color color, float minLuminance)
        {
            float luminance = color.r * .2126f + color.g * .7152f + color.b * .0722f;
            float lift = Mathf.Max(0f, minLuminance - luminance);
            return new Color(Mathf.Clamp01(color.r + lift), Mathf.Clamp01(color.g + lift),
                Mathf.Clamp01(color.b + lift), color.a);
        }
    }
}
