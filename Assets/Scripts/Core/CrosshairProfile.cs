using System;
using System.Globalization;

namespace CS2Prototype.Core
{
    /// <summary>The same finite geometry/settings used by the existing editor and HUD. No aiming logic.</summary>
    public readonly struct CrosshairProfile
    {
        public const int Version = 1;
        public const int MaxCodeLength = 256;
        public readonly int Color;
        public readonly float Size, Thickness, Gap;
        public readonly bool Dynamic, Dot, Outline;

        public CrosshairProfile(int color, float size, float thickness, float gap, bool dynamic, bool dot, bool outline)
        {
            Color = color; Size = size; Thickness = thickness; Gap = gap;
            Dynamic = dynamic; Dot = dot; Outline = outline;
        }

        public bool IsValid => Color >= 0 && Color < 6 && InRange(Size, 4, 22) &&
            InRange(Thickness, 1, 6) && InRange(Gap, 0, 18);

        public float BarOffset(float observedGap = 6f) => Gap + Size * .5f +
            (Dynamic && IsFinite(observedGap) ? Math.Max(0f, observedGap - 6f) : 0f);

        public static CrosshairProfile Preset(int index)
        {
            index = Math.Max(0, Math.Min(2, index));
            return new CrosshairProfile(index == 2 ? 4 : 0, index == 0 ? 9 : index == 1 ? 10 : 4,
                index == 2 ? 1 : 2, index == 2 ? 2 : 5, index == 1, index == 2, true);
        }

        public string Export()
        {
            if (!IsValid) throw new InvalidOperationException("Perfil de mira inválido.");
            return "MIRAGE-CH/1;color=" + Color + ";size=" + Number(Size) + ";thickness=" + Number(Thickness) +
                ";gap=" + Number(Gap) + ";dynamic=" + Bit(Dynamic) + ";dot=" + Bit(Dot) + ";outline=" + Bit(Outline);
        }

        // Deliberately NOT a console-command/CS share-code parser: fixed version, seven fixed fields,
        // no nesting, unknown/duplicate keys, executable commands, locale-dependent numbers or non-finite floats.
        public static bool TryParse(string code, out CrosshairProfile profile, out string error)
        {
            profile = default;
            error = "Código de mira inválido (use MIRAGE-CH/1).";
            if (string.IsNullOrEmpty(code) || code.Length > MaxCodeLength) return false;
            code = code.Trim();
            foreach (char c in code) if (c < 32 || c > 126) return false;
            string[] parts = code.Split(';');
            string[] keys = { "color=", "size=", "thickness=", "gap=", "dynamic=", "dot=", "outline=" };
            if (parts.Length != 8 || parts[0] != "MIRAGE-CH/1") return false;
            var values = new string[7];
            for (int i = 0; i < keys.Length; i++)
            {
                if (!parts[i + 1].StartsWith(keys[i], StringComparison.Ordinal)) return false;
                values[i] = parts[i + 1].Substring(keys[i].Length);
                if (values[i].Length == 0 || values[i].Length > 24) return false;
            }
            if (values[0].Length != 1 || values[0][0] < '0' || values[0][0] > '5' ||
                !ParseNumber(values[1], out float size) || !ParseNumber(values[2], out float thick) ||
                !ParseNumber(values[3], out float gap) || !ParseBit(values[4], out bool dynamic) ||
                !ParseBit(values[5], out bool dot) || !ParseBit(values[6], out bool outline)) return false;
            var candidate = new CrosshairProfile(values[0][0] - '0', size, thick, gap, dynamic, dot, outline);
            if (!candidate.IsValid) { error = "Mira fora dos limites: tamanho 4–22, espessura 1–6, espaço 0–18."; return false; }
            profile = candidate;
            error = null;
            return true;
        }

        public static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
        private static bool InRange(float value, float min, float max) => IsFinite(value) && value >= min && value <= max;
        private static string Number(float value) => value.ToString("R", CultureInfo.InvariantCulture);
        private static string Bit(bool value) => value ? "1" : "0";
        private static bool ParseBit(string value, out bool bit) { bit = value == "1"; return value == "0" || bit; }
        private static bool ParseNumber(string value, out float number) => float.TryParse(value,
            NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign | NumberStyles.AllowExponent,
            CultureInfo.InvariantCulture, out number) && IsFinite(number);
    }
}
