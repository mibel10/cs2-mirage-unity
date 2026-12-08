using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace CS2Prototype.Core
{
    // Non-colliding presentation only. Both creation and display require the offline practice gate.
    public sealed class PracticeWorldLine : IDisposable
    {
        private readonly GameManager game;
        private GameObject root;
        private LineRenderer line;
        private Material material;

        public PracticeWorldLine(GameManager owner) { game = owner; }

        public void Draw(IReadOnlyList<Vector3> points, Color color, bool loop = false)
        {
            if (game == null || !game.IsOfflinePractice || points == null || points.Count < 2) { Hide(); return; }
            if (root == null)
            {
                var shader = Shader.Find("Sprites/Default") ?? Shader.Find("Unlit/Color");
                if (shader == null) return;
                root = new GameObject("Practice / observed markers");
                root.transform.SetParent(game.transform, false);
                line = root.AddComponent<LineRenderer>();
                material = new Material(shader);
                line.sharedMaterial = material;
                line.useWorldSpace = true;
                line.startWidth = line.endWidth = .045f;
                line.shadowCastingMode = ShadowCastingMode.Off;
                line.receiveShadows = false;
            }
            root.SetActive(true);
            line.loop = loop;
            line.startColor = line.endColor = color;
            line.positionCount = points.Count;
            for (int i = 0; i < points.Count; i++) line.SetPosition(i, points[i]);
        }

        public void Ring(Vector3 center, Color color)
        {
            var points = new Vector3[24];
            for (int i = 0; i < points.Length; i++)
            {
                float angle = i * Mathf.PI * 2f / points.Length;
                points[i] = center + new Vector3(Mathf.Cos(angle) * .85f, .08f, Mathf.Sin(angle) * .85f);
            }
            Draw(points, color, true);
        }

        public void Hide() { if (root != null) root.SetActive(false); }

        public void Dispose()
        {
            if (root != null) { root.SetActive(false); UnityEngine.Object.Destroy(root); }
            if (material != null) UnityEngine.Object.Destroy(material);
            root = null; line = null; material = null;
        }
    }
}
