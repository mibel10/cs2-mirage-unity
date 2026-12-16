using System;
using CS2Prototype.UI;

int checks = 0;
void Check(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
    checks++;
}
void Bounds(int w, int h, float l, float b, float sw, float sh, float factor)
{
    var v = PracticeViewport.Fit(w, h, l, b, sw, sh, factor);
    float x = w * .5f + v.CenterX * factor, y = h * .5f + v.CenterY * factor;
    float halfW = 560 * factor * v.ModalScale, halfH = 327 * factor * v.ModalScale;
    Check(v.ModalScale > 0 && v.ModalScale <= 1, "Escala positiva e limitada.");
    Check(x - halfW >= l && x + halfW <= l + sw && y - halfH >= b && y + halfH <= b + sh,
        "Painel ultrapassou a área segura.");
    Check(Math.Abs(w - v.Right * factor - l - sw) < .002f && Math.Abs(h - v.Top * factor - b - sh) < .002f,
        "Entradas do canto superior não acompanharam o recorte.");
}
var low = PracticeViewport.Fit(800, 450, 0, 0, 800, 450, .625f);
Check(low.ModalScale == 1, "CanvasScaler não deve ser aplicado duas vezes em 800x450.");
var cut = PracticeViewport.Fit(1280, 720, 150, 25, 1100, 655, 1);
Check(cut.CenterX == 60 && cut.CenterY == -7.5f && cut.Right == 30 && cut.Top == 40,
    "Centro/recortes assimétricos incorretos.");
Check(PracticeViewport.Fit(1280, 720, float.NaN, 0, 0, 0, float.NaN).ModalScale == 1,
    "Fallback de transição deve usar a tela inteira.");
foreach (var (w, h) in new[] { (640,360), (800,450), (1280,720), (1920,1080), (2400,1080), (3840,2160) })
foreach (float k in new[] { .4f, .625f, 1f, 1.5f, 2.5f })
{
    Bounds(w, h, 0, 0, w, h, k);
    Bounds(w, h, 41, 15, w - 130, h - 50, k);
    Bounds(w, h, 130, 15, w - 170, h - 50, k);
}
Console.WriteLine($"{checks} verificações de layout; sem renderização no Unity.");
