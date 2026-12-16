using System;
using System.Globalization;
using System.Text;

namespace CS2Prototype.UI
{
    internal static class CompetitiveScoreboardPresentation
    {
        internal static bool IsAlly(string viewerTeam, string subjectTeam) =>
            (viewerTeam == "CT" || viewerTeam == "T") && viewerTeam == subjectTeam;

        internal static string SafeName(string value, int limit)
        {
            if (string.IsNullOrWhiteSpace(value) || limit < 1) return "—";
            var b = new StringBuilder(Math.Min(value.Length, limit));
            for (int i = 0; i < value.Length && b.Length < limit; i++)
            {
                char c = value[i];
                if (char.IsControl(c) || char.IsLowSurrogate(c) || char.GetUnicodeCategory(c) == UnicodeCategory.Format ||
                    c == '<' || c == '>') continue;
                if (char.IsHighSurrogate(c))
                {
                    if (i + 1 == value.Length || !char.IsLowSurrogate(value[i + 1])) continue;
                    if (b.Length + 2 > limit) break;
                    b.Append(c); b.Append(value[++i]);
                }
                else b.Append(c);
            }
            return b.Length == 0 ? "—" : b.ToString();
        }
        internal static string Row(string name, int kills, int deaths, bool alive, bool showC4, bool mobile)
        {
            string state = !alive ? "<color=#FF7272>FORA</color>" :
                showC4 ? "<color=#FFC94D>C4</color>" : "<color=#83EF95>VIVO</color>";
            return $"{SafeName(name, mobile ? 11 : 19)} · {kills} E / {deaths} M · {state}";
        }
        internal static string Loadout(string weapon, int money, int? utilities, bool mobile) =>
            $"${money} · {SafeName(weapon, mobile ? 10 : 18)}" + (utilities.HasValue ? $" · {utilities.Value} util." : "");
    }
}
