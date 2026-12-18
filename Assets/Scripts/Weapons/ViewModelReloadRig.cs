using System.Collections.Generic;
using UnityEngine;

namespace CS2Prototype.Weapons
{
    /// <summary>Only moves cosmetic parts; the controller owns the ammo transaction and seat sound.</summary>
    [DisallowMultipleComponent]
    public sealed class ViewModelReloadRig : MonoBehaviour
    {
        private struct Part
        {
            public Transform Node;
            public Vector3 Position;
            public Quaternion Rotation;

            public Part(Transform node)
            {
                Node = node;
                Position = node.localPosition;
                Rotation = node.localRotation;
            }

            public void Offset(Vector3 p, Vector3 angles)
            {
                if (Node == null) return;
                Node.localPosition = Position + p;
                Node.localRotation = Rotation * Quaternion.Euler(angles);
            }
        }

        private readonly List<Part> _mag = new List<Part>(4);
        private Part _offHand, _action;
        private bool _posed;
        private bool _actionIsPump;

        internal void Bind()
        {
            _mag.Clear();
            _action = default;
            _offHand = default;
            _actionIsPump = false;
            foreach (Transform node in transform)
            {
                switch (node.name)
                {
                    case "Mag":
                    case "MagBase":
                    case "Mag_Upper":
                    case "Mag_Lower":
                    case "BoxMag":
                        _mag.Add(new Part(node));
                        break;
                    case "MirageHandL":
                        _offHand = new Part(node);
                        break;
                    case "BoltHandle":
                    case "Slide":
                    case "HeavySlide":
                        _action = new Part(node);
                        _actionIsPump = false;
                        break;
                    case "Pump":
                        _action = new Part(node);
                        _actionIsPump = true;
                        break;
                }
            }
        }

        internal void Apply(float progress, float seat, bool pistol, bool scoped)
        {
            if (progress <= 0f || seat <= 0f)
            {
                if (!_posed) return;
                _posed = false;
                for (int i = 0; i < _mag.Count; i++) _mag[i].Offset(Vector3.zero, Vector3.zero);
                _offHand.Offset(Vector3.zero, Vector3.zero);
                _action.Offset(Vector3.zero, Vector3.zero);
                return;
            }

            _posed = true;
            float clamped = Mathf.Clamp01(progress);
            float seatTime = Mathf.Clamp(seat, .45f, .9f);

            // Magazine/hand phase: reach -> extract -> travel -> insert -> settle.
            float reach = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.02f, .16f, clamped));
            float extract = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.14f, .36f, clamped));
            float insert = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(seatTime - .18f, seatTime, clamped));
            float settle = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(seatTime, Mathf.Min(1f, seatTime + .12f), clamped));
            float magOut = extract * (1f - insert);

            Vector3 magTravel = new Vector3(
                (pistol ? -.030f : -.052f) * magOut,
                -(pistol ? .090f : scoped ? .132f : .168f) * magOut,
                (scoped ? -.035f : .020f) * magOut);
            Vector3 magTilt = new Vector3(
                (pistol ? 16f : 12f) * magOut + 4f * settle * insert,
                (pistol ? -4f : 2f) * magOut,
                (pistol ? -24f : -18f) * magOut);

            for (int i = 0; i < _mag.Count; i++)
                _mag[i].Offset(magTravel, magTilt);

            // Support hand follows the magazine, then returns to the fore-end.
            float handPresence = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.03f, .18f, clamped)) *
                                 (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.90f, 1f, clamped)));
            Vector3 handStart = scoped ? new Vector3(-.020f, -.060f, -.120f) : pistol ? new Vector3(-.018f, -.045f, -.030f) : new Vector3(-.028f, -.072f, -.070f);
            Vector3 handToMag = magTravel * .62f + new Vector3(-.018f * magOut, -.020f * magOut, -.010f * magOut);
            Vector3 handPos = Vector3.Lerp(handStart, handToMag, Mathf.Clamp01(reach * .65f + magOut));
            handPos += new Vector3(0f, -.010f * settle * insert, .012f * settle * insert);
            Vector3 handRot = new Vector3(6f * handPresence, 18f * handPresence + 8f * magOut, -26f * handPresence - 10f * magOut);
            _offHand.Offset(handPos * handPresence, handRot);

            // Action phase after seating: slide/bolt/pump rack for a tactile finish.
            float actionWindow = Mathf.InverseLerp(seatTime, 1f, clamped);
            float action = Mathf.Sin(Mathf.Clamp01(actionWindow) * Mathf.PI);
            if (_actionIsPump)
            {
                _action.Offset(new Vector3(0f, -.010f * action, -.085f * action), new Vector3(-6f * action, 0f, 0f));
            }
            else if (scoped)
            {
                // Bolt lift/pull/push/close.
                float lift = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(seatTime, seatTime + .08f, clamped)) *
                             (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.94f, 1f, clamped)));
                _action.Offset(new Vector3(.010f * action + .006f * lift, .006f * lift, -.052f * action),
                    new Vector3(-10f * lift, 0f, 28f * lift));
            }
            else
            {
                // Pistol slide / rifle charging motion.
                float slideBack = Mathf.Clamp01(action);
                _action.Offset(new Vector3(pistol ? .004f * slideBack : 0f, 0f, -(pistol ? .048f : .058f) * slideBack),
                    Vector3.zero);
            }
        }
    }
}
