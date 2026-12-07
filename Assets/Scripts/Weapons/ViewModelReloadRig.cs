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

        private readonly List<Part> _mag = new List<Part>(3);
        private Part _offHand, _action;
        private bool _posed;

        internal void Bind()
        {
            _mag.Clear();
            foreach (Transform node in transform)
            {
                switch (node.name)
                {
                    case "Mag": case "MagBase": case "Mag_Upper": case "Mag_Lower": case "BoxMag":
                        _mag.Add(new Part(node));
                        break;
                    case "MirageHandL":
                        _offHand = new Part(node);
                        break;
                    case "BoltHandle": case "Slide": case "HeavySlide":
                        _action = new Part(node);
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
                for (int i=0; i<_mag.Count; i++) _mag[i].Offset(Vector3.zero,Vector3.zero);
                _offHand.Offset(Vector3.zero, Vector3.zero);
                _action.Offset(Vector3.zero, Vector3.zero);
                return;
            }
            _posed = true;
            float extract = Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(.13f,.35f,progress));
            float insert = Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(seat-.20f,seat,progress));
            float offset = extract * (1f-insert);
            Vector3 move = new Vector3((pistol?-.027f:-.044f)*offset,
                -(pistol?.078f:scoped?.115f:.153f)*offset,(scoped?-.027f:.016f)*offset);
            for (int i=0; i<_mag.Count; i++) _mag[i].Offset(move,new Vector3(13f*offset,0f,-20f*offset));
            float work = Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(.06f,.23f,progress)) *
                (1f-Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(seat,.98f,progress)));
            _offHand.Offset(new Vector3(-.031f,-(pistol?.066f:.095f),scoped?-.16f:pistol?-.042f:-.095f)*work+move*.48f,
                new Vector3(0f,24f*work,-29f*work));
            float action = Mathf.Sin(Mathf.PI * Mathf.InverseLerp(seat,1f,progress));
            _action.Offset(new Vector3(scoped?.018f*action:0f,0f,-.034f*action),
                scoped?new Vector3(-9f*action,0f,24f*action):Vector3.zero);
        }
    }
}
