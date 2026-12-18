using UnityEngine;

namespace CS2Prototype.UI
{
    // Small original schematic illustrations. No screenshots or external art.
    internal static class MirageMapPoster
    {
        public static string Tip(string id) => (id ?? "").ToLowerInvariant() switch
        {
            "astrolabio" => "Placas âmbar e azul mudam quais caminhos ficam abertos.",
            "doca9" => "Com a maré alta, use as docas laterais para contornar o túnel.",
            "prisma" => "Ative a segunda placa em até 12 segundos para alternar as diagonais.",
            "torre" => "Pise no azul para chamar o elevador. Entre na plataforma para viajar.",
            "expresso" => "As portas laterais conectam os três trens às plataformas A e B.",
            "horizonte" => "O vagão serve de cobertura móvel e de leitura de linha.",
            "reactor" => "A fica no andar superior; B embaixo. Use a rampa ou o secreto para girar. A ventilação exige agachar.",
            "training" => "No treino, alterne os utilitários para praticar antes das rodadas.",
            "vertigo" => "Confira o radar quando trocar de nível.",
            "cache" => "Acompanhe o radar e espere seu time antes de avançar.",
            _ => "Mantenha um olho no radar para acompanhar seu time e o objetivo."
        };

        public static Texture2D Make(string id)
        {
            const int w = 960, h = 540;
            id = (id ?? "mirage").ToLowerInvariant();
            var pixels = new Color32[w * h];

            Color32 skyTop = new Color32(108, 74, 64, 255);
            Color32 skyBottom = new Color32(24, 28, 38, 255);
            Color32 haze = new Color32(170, 120, 92, 255);
            Color32 structure = new Color32(74, 84, 98, 255);
            Color32 structureDark = new Color32(38, 45, 56, 255);
            Color32 accent = new Color32(240, 167, 92, 255);
            Color32 accent2 = new Color32(136, 214, 238, 255);

            switch (id)
            {
                case "astrolabio": skyTop = new Color32(96, 68, 56, 255); skyBottom = new Color32(26, 24, 36, 255); accent = new Color32(241, 170, 84, 255); accent2 = new Color32(118, 206, 255, 255); break;
                case "doca9": skyTop = new Color32(56, 104, 126, 255); skyBottom = new Color32(18, 34, 46, 255); haze = new Color32(120, 180, 196, 255); accent = new Color32(128, 224, 230, 255); accent2 = new Color32(242, 194, 118, 255); break;
                case "prisma": skyTop = new Color32(74, 66, 126, 255); skyBottom = new Color32(22, 24, 44, 255); haze = new Color32(150, 120, 190, 255); accent = new Color32(236, 146, 186, 255); accent2 = new Color32(138, 214, 238, 255); break;
                case "horizonte": skyTop = new Color32(126, 72, 62, 255); skyBottom = new Color32(28, 30, 38, 255); accent = new Color32(255, 198, 118, 255); accent2 = new Color32(144, 208, 255, 255); break;
                case "training": skyTop = new Color32(78, 112, 86, 255); skyBottom = new Color32(22, 34, 28, 255); haze = new Color32(130, 170, 120, 255); accent = new Color32(180, 220, 120, 255); accent2 = new Color32(240, 236, 190, 255); break;
                case "reactor": skyTop = new Color32(72, 124, 156, 255); skyBottom = new Color32(18, 34, 46, 255); haze = new Color32(140, 188, 208, 255); accent = new Color32(242, 176, 72, 255); accent2 = new Color32(130, 224, 255, 255); break;
                case "vertigo": skyTop = new Color32(122, 150, 176, 255); skyBottom = new Color32(34, 44, 58, 255); haze = new Color32(186, 206, 224, 255); accent = new Color32(250, 196, 110, 255); accent2 = new Color32(150, 220, 255, 255); break;
                case "cache": skyTop = new Color32(120, 118, 108, 255); skyBottom = new Color32(34, 34, 38, 255); haze = new Color32(170, 160, 136, 255); accent = new Color32(242, 176, 92, 255); accent2 = new Color32(150, 210, 170, 255); break;
                default: skyTop = new Color32(112, 78, 68, 255); skyBottom = new Color32(26, 28, 38, 255); accent = new Color32(240, 170, 90, 255); accent2 = new Color32(134, 210, 236, 255); break;
            }

            for (int y = 0; y < h; y++)
            {
                float t = y / (float)(h - 1);
                Color32 c = Color32.Lerp(skyBottom, skyTop, Mathf.SmoothStep(0f, 1f, t));
                if (y > h * 0.45f)
                {
                    float hazeT = Mathf.InverseLerp(h * 0.45f, h * 0.92f, y) * 0.18f;
                    c = Color32.Lerp(c, haze, hazeT);
                }
                for (int x = 0; x < w; x++) pixels[y * w + x] = c;
            }

            void Rect(int x, int y, int dx, int dy, Color32 c)
            {
                int x0 = Mathf.Max(0, x);
                int y0 = Mathf.Max(0, y);
                int x1 = Mathf.Min(w, x + dx);
                int y1 = Mathf.Min(h, y + dy);
                for (int row = y0; row < y1; row++)
                    for (int col = x0; col < x1; col++) pixels[row * w + col] = c;
            }
            void RectAlpha(int x, int y, int dx, int dy, Color32 c, float a)
            {
                int x0 = Mathf.Max(0, x);
                int y0 = Mathf.Max(0, y);
                int x1 = Mathf.Min(w, x + dx);
                int y1 = Mathf.Min(h, y + dy);
                byte alpha = (byte)Mathf.Clamp(Mathf.RoundToInt(a * 255f), 0, 255);
                Color32 cc = new Color32(c.r, c.g, c.b, alpha);
                for (int row = y0; row < y1; row++)
                    for (int col = x0; col < x1; col++)
                    {
                        Color32 dst = pixels[row * w + col];
                        float aa = cc.a / 255f;
                        pixels[row * w + col] = new Color32(
                            (byte)Mathf.Lerp(dst.r, cc.r, aa),
                            (byte)Mathf.Lerp(dst.g, cc.g, aa),
                            (byte)Mathf.Lerp(dst.b, cc.b, aa),
                            255);
                    }
            }
            void Disc(int cx, int cy, int r, Color32 c)
            {
                for (int row = -r; row <= r; row++)
                {
                    int hw = Mathf.FloorToInt(Mathf.Sqrt(r * r - row * row));
                    Rect(cx - hw, cy + row, hw * 2 + 1, 1, c);
                }
            }
            void Line(int x0, int y0, int x1, int y1, int thickness, Color32 c)
            {
                int steps = Mathf.Max(Mathf.Abs(x1 - x0), Mathf.Abs(y1 - y0));
                for (int n = 0; n <= steps; n++)
                {
                    float k = steps > 0 ? (float)n / steps : 0f;
                    int px = Mathf.RoundToInt(Mathf.Lerp(x0, x1, k));
                    int py = Mathf.RoundToInt(Mathf.Lerp(y0, y1, k));
                    Rect(px - thickness / 2, py - thickness / 2, thickness, thickness, c);
                }
            }
            void Frame(int x, int y, int dx, int dy, int t, Color32 c)
            {
                Rect(x, y, dx, t, c);
                Rect(x, y + dy - t, dx, t, c);
                Rect(x, y, t, dy, c);
                Rect(x + dx - t, y, t, dy, c);
            }

            // Ground / horizon base
            Rect(0, 0, w, 150, new Color32(18, 22, 30, 255));
            RectAlpha(0, 145, w, 8, accent, 0.35f);
            RectAlpha(0, 0, w, 90, Color.black, 0.22f);

            // Atmospheric glow
            Disc(730, 360, 90, Color32.Lerp(skyTop, accent, 0.45f));
            Disc(730, 360, 56, Color32.Lerp(skyTop, accent, 0.25f));

            switch (id)
            {
                case "torre":
                    Rect(490, 135, 48, 190, structure); Rect(790, 135, 48, 190, structure);
                    Rect(440, 320, 450, 28, accent); Rect(610, 135, 10, 280, structureDark); Rect(740, 135, 10, 280, structureDark);
                    Rect(612, 200, 130, 78, structure); Rect(612, 198, 130, 10, accent);
                    Line(450, 145, 360, 330, 8, structure); Line(852, 145, 930, 330, 8, structure);
                    RectAlpha(350, 80, 220, 16, accent2, 0.22f);
                    break;
                case "expresso":
                    for (int i = 0; i < 3; i++)
                    {
                        int x = 360 + i * 190;
                        Rect(x, 156, 170, 126, structure);
                        Rect(x, 266, 170, 10, accent);
                        Rect(x + 68, 156, 36, 96, structureDark);
                        for (int j = 0; j < 2; j++)
                        {
                            Rect(x + 14 + j * 112, 204, 44, 42, new Color32(120, 160, 180, 255));
                            Disc(x + 36 + j * 112, 150, 14, structureDark);
                        }
                    }
                    Rect(338, 130, 585, 6, accent);
                    RectAlpha(330, 122, 610, 26, accent2, 0.08f);
                    break;
                case "reactor":
                    Rect(430, 142, 390, 205, structure);
                    Rect(452, 160, 346, 164, new Color32(92, 132, 152, 255));
                    Rect(486, 170, 278, 106, structureDark);
                    Rect(510, 172, 40, 90, new Color32(170, 70, 58, 255));
                    Rect(636, 172, 40, 90, new Color32(170, 70, 58, 255));
                    Rect(444, 332, 362, 14, accent);
                    Line(470, 346, 552, 392, 8, structureDark);
                    Line(552, 392, 760, 392, 8, structureDark);
                    Line(760, 392, 834, 346, 8, structureDark);
                    Rect(858, 150, 56, 178, new Color32(138, 174, 188, 255));
                    Disc(886, 324, 28, new Color32(184, 210, 218, 255));
                    Line(430, 140, 920, 140, 4, accent);
                    Rect(772, 188, 18, 120, accent);
                    RectAlpha(420, 120, 520, 240, accent2, 0.06f);
                    break;
                case "astrolabio":
                    Rect(500, 126, 330, 104, structure);
                    Disc(665, 226, 150, structure);
                    Rect(500, 156, 330, 64, new Color32(86, 94, 108, 255));
                    Line(578, 230, 760, 344, 10, structureDark);
                    Line(596, 242, 764, 344, 4, accent);
                    Rect(566, 124, 24, 94, accent);
                    Rect(736, 124, 24, 94, accent2);
                    Rect(442, 142, 444, 8, accent);
                    break;
                case "doca9":
                    for (int i = 0; i < 7; i++) Rect(400 + i * 66, 165 + ((i * 37) % 100), 62, 100, structure);
                    Rect(420, 214, 500, 68, structureDark);
                    Rect(455, 220, 420, 8, accent);
                    for (int i = 0; i < 6; i++) Line(380 + i * 14, 72 + i * 12, 880 - i * 12, 72 + i * 12, 3, Color32.Lerp(structureDark, accent, .45f));
                    RectAlpha(420, 214, 500, 68, accent2, 0.12f);
                    break;
                case "prisma":
                    for (int i = 0; i < 4; i++)
                    {
                        int x = 490 + i * 96;
                        Rect(x, 152, 58, 150 + i % 2 * 50, structure);
                        Line(x, 152, x + 28, 366, 6, accent);
                        Line(x + 32, 154, x + 58, 308, 4, accent2);
                    }
                    Line(476, 160, 808, 368, 3, accent);
                    Line(488, 362, 800, 154, 3, accent2);
                    break;
                case "horizonte":
                    Rect(470, 140, 390, 154, structure);
                    Rect(488, 304, 330, 20, structureDark);
                    Rect(470, 154, 390, 10, accent);
                    for (int i = 0; i < 5; i++)
                    {
                        Rect(510 + i * 66, 224, 50, 46, structureDark);
                        Disc(534 + i * 66, 138, 14, structureDark);
                    }
                    for (int i = 0; i < 8; i++) Rect(400 + i * 74, 104, 46, 5, accent);
                    Rect(386, 110, 534, 5, structure);
                    break;
                case "training":
                    for (int i = 0; i < 4; i++)
                    {
                        Disc(520 + i * 98, 228 + i % 2 * 38, 44, structure);
                        Disc(520 + i * 98, 228 + i % 2 * 38, 28, accent);
                        Disc(520 + i * 98, 228 + i % 2 * 38, 14, structureDark);
                    }
                    RectAlpha(430, 160, 430, 170, accent2, 0.08f);
                    break;
                case "vertigo":
                    for (int i = 0; i < 4; i++)
                    {
                        Rect(440 + i * 92, 132, 86, 72 + i * 58, structure);
                        Rect(444 + i * 92, 198 + i * 58, 74, 6, accent);
                    }
                    Line(780, 140, 780, 430, 8, structureDark);
                    Line(574, 430, 884, 430, 8, structureDark);
                    break;
                case "cache":
                    for (int i = 0; i < 4; i++)
                    {
                        Rect(446 + i * 102, 142, 88, 92 + ((i * 39) % 110), structure);
                        Rect(446 + i * 102, 164, 86, 6, accent);
                    }
                    Rect(420, 136, 458, 6, accent);
                    RectAlpha(430, 130, 440, 220, accent2, 0.06f);
                    break;
                default: // mirage
                    Rect(560, 145, 282, 132, structure);
                    Disc(700, 264, 74, structure);
                    Rect(676, 142, 46, 110, structureDark);
                    Rect(806, 148, 52, 210, structureDark);
                    Rect(802, 348, 60, 14, accent);
                    Rect(460, 154, 456, 5, accent);
                    RectAlpha(450, 120, 480, 260, accent2, 0.05f);
                    break;
            }

            // Premium framing
            Frame(18, 18, w - 36, h - 36, 2, new Color32(220, 230, 240, 45));
            Frame(22, 22, w - 44, h - 44, 1, new Color32(255, 176, 72, 35));
            RectAlpha(0, 0, w, 28, Color.black, 0.18f);
            RectAlpha(0, h - 28, w, 28, Color.black, 0.18f);

            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                name = "MirageMapPoster_" + id,
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            return tex;
        }
    }
}
