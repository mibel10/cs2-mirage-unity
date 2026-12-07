using UnityEngine;

namespace CS2Prototype.Player
{
    /// <summary>Authored climb in the solo training range, not a material-triggered sound.</summary>
    public sealed class TrainingLadder : MonoBehaviour
    {
        internal const float Height = 2.76f;
        internal const float RungSpacing = .36f;
        internal const float ClimbSpeed = 2.35f;
        internal Transform Frame => transform;

        internal static TrainingLadder Build(Transform arena)
        {
            var root = new GameObject("Training_Climb_Tower");
            root.transform.SetParent(arena, false);
            root.transform.localPosition = new Vector3(23f, 0f, 23f);
            var ladder = root.AddComponent<TrainingLadder>();
            // Local +Z faces the platform. The climb lane is .47 m south of its lip.
            ladder.MakePart("Landing deck", new Vector3(0f, 2.50f, 1.38f),
                new Vector3(2.4f, .25f, 2.76f), new Color(.24f, .30f, .38f), true);
            ladder.MakePart("Tower column", new Vector3(-.92f, 1.2f, 1.5f),
                new Vector3(.24f, 2.4f, .24f), new Color(.30f, .38f, .46f), true);
            ladder.MakePart("Tower column", new Vector3(.92f, 1.2f, 1.5f),
                new Vector3(.24f, 2.4f, .24f), new Color(.30f, .38f, .46f), true);
            for (int side = -1; side <= 1; side += 2)
                ladder.MakePart("Ladder rail", new Vector3(.48f * side, 1.48f, -.115f),
                    new Vector3(.075f, 2.96f, .10f), new Color(.90f, .58f, .14f), false);
            for (int i = 1; i <= 7; i++)
                ladder.MakePart("Ladder rung", new Vector3(0f, i * RungSpacing, -.115f),
                    new Vector3(.92f, .045f, .085f), new Color(.63f, .69f, .74f), false);
            return ladder;
        }

        private void MakePart(string label, Vector3 local, Vector3 size, Color tint, bool solid)
        {
            GameObject part = GameObject.CreatePrimitive(PrimitiveType.Cube);
            part.name = label;
            part.transform.SetParent(transform, false);
            part.transform.localPosition = local;
            part.transform.localScale = size;
            part.GetComponent<Collider>().enabled = solid;
            var colors = new MaterialPropertyBlock();
            colors.SetColor("_BaseColor", tint);
            colors.SetColor("_Color", tint);
            part.GetComponent<Renderer>().SetPropertyBlock(colors);
        }

        // 0 = away, 1 = can mount from ground, 2 = can mount from deck.
        internal static int Entry(Vector3 local, float facingDepth)
        {
            if (Mathf.Abs(local.x) > .65f) return 0;
            if (local.y >= -.10f && local.y <= .48f && local.z >= -1.12f &&
                local.z <= -.32f && facingDepth >= .42f) return 1;
            if (local.y >= Height - .22f && local.y <= Height + .35f &&
                local.z >= -.04f && local.z <= .65f && facingDepth <= -.42f) return 2;
            return 0;
        }

        internal static float ClimbHeight(float current, float input, float dt) =>
            Mathf.Clamp(current + Mathf.Clamp(input, -1f, 1f) * ClimbSpeed * Mathf.Max(0f, dt), .04f, Height);
    }
}
