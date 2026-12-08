using CS2Prototype.Multiplayer;
using UnityEngine;

namespace CS2Prototype.Core
{
    /// <summary>Own uGUI overlay; does not change or require HUDController.</summary>
    public sealed class ContextPingView : MonoBehaviour
    {
        private GameObject canvasRoot;
        private readonly UnityEngine.UI.Text[] labels = new UnityEngine.UI.Text[10];
        private PingController input;
        private Camera cameraView;
        private void Start()
        {
            input = GetComponent<PingController>(); cameraView = GetComponentInChildren<Camera>(true);
            canvasRoot = new GameObject("Contextual team pings", typeof(RectTransform), typeof(Canvas), typeof(UnityEngine.UI.CanvasScaler));
            canvasRoot.transform.SetParent(transform, false);
            var canvas = canvasRoot.GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 60;
            var scaler = canvasRoot.GetComponent<UnityEngine.UI.CanvasScaler>();
            scaler.uiScaleMode = UnityEngine.UI.CanvasScaler.ScaleMode.ScaleWithScreenSize; scaler.referenceResolution = new Vector2(1920, 1080);
            for (int i = 0; i < labels.Length; i++)
            {
                var node = new GameObject("Sampled ping", typeof(RectTransform), typeof(UnityEngine.UI.Text)); node.transform.SetParent(canvasRoot.transform, false);
                var text = node.GetComponent<UnityEngine.UI.Text>(); labels[i] = text;
                text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"); text.fontSize = 18;
                text.alignment = TextAnchor.MiddleCenter; text.supportRichText = false; text.raycastTarget = false;
                text.rectTransform.sizeDelta = new Vector2(340, 74);
                var shadow = node.AddComponent<UnityEngine.UI.Shadow>(); shadow.effectColor = Color.black; shadow.effectDistance = new Vector2(1, -1);
            }
            if (Application.isMobilePlatform)
            {
                canvasRoot.AddComponent<UnityEngine.UI.GraphicRaycaster>();
                for (int i = 0; i < 3; i++)
                {
                    int kind = i;
                    var node = new GameObject("Ping input", typeof(RectTransform), typeof(UnityEngine.UI.Image), typeof(UnityEngine.UI.Button));
                    node.transform.SetParent(canvasRoot.transform, false);
                    var rt = (RectTransform)node.transform; rt.anchorMin = rt.anchorMax = new Vector2(.55f + .08f * i, .25f);
                    rt.sizeDelta = new Vector2(130, 44);
                    node.GetComponent<UnityEngine.UI.Image>().color = new Color(.1f, .2f, .28f, .8f);
                    node.GetComponent<UnityEngine.UI.Button>().onClick.AddListener(() => input?.TryPing((PingIntent)kind));
                    var child = new GameObject("Label", typeof(RectTransform), typeof(UnityEngine.UI.Text)); child.transform.SetParent(node.transform, false);
                    var text = child.GetComponent<UnityEngine.UI.Text>(); text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                    text.text = i == 0 ? "PING" : i == 1 ? "ROTA" : "APOIO"; text.alignment = TextAnchor.MiddleCenter; text.raycastTarget = false;
                    var rect = text.rectTransform; rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one; rect.offsetMin = rect.offsetMax = Vector2.zero;
                }
            }
        }
        private void LateUpdate()
        {
            if (canvasRoot == null || input == null || cameraView == null) return;
            var net = OnlineMultiplayerManager.Instance;
            var pings = net?.RoomGameplayReady == true ? net.GetContextPingsForTeam(net.LocalTeam) : input.LocalPings;
            for (int i = 0; i < labels.Length; i++)
            {
                var text = labels[i]; bool show = cameraView.isActiveAndEnabled && i < pings.Count && pings[i].Remaining(Time.realtimeSinceStartupAsDouble) > 0;
                text.gameObject.SetActive(show); if (!show) continue;
                var ping = pings[i]; Vector3 point = cameraView.WorldToViewportPoint(ping.Position + Vector3.up * .22f);
                if (point.z <= 0) { text.gameObject.SetActive(false); continue; }
                text.rectTransform.anchorMin = text.rectTransform.anchorMax = new Vector2(Mathf.Clamp(point.x, .1f, .9f), Mathf.Clamp(point.y, .08f, .92f));
                text.rectTransform.anchoredPosition = Vector2.zero;
                text.color = ping.Type == PingType.Enemy ? new Color(1, .4f, .3f) : ping.Type == PingType.Bomb ? new Color(1, .8f, .3f) : new Color(.4f, .9f, 1);
                string kind = ping.Type == PingType.Enemy ? "INIMIGO OBSERVADO" : ping.Type == PingType.Bomb ? "C4" :
                    ping.Type == PingType.Route ? "ROTA" : ping.Type == PingType.Support ? "APOIO" : ping.Type == PingType.Weapon ? "ARMA" : "LOCAL";
                text.text = $"◇ {kind} · {ping.Remaining(Time.realtimeSinceStartupAsDouble):0.0}s\n{ping.Author} / {ping.Callout}";
            }
        }
        private void OnDestroy() { if (canvasRoot != null) Destroy(canvasRoot); }
    }
}
