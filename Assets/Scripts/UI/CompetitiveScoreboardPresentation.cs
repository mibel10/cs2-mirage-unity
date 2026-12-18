using System;
using System.Globalization;
using System.Text;

namespace CS2Prototype.UI
{
    internal static class CompetitiveScoreboardPresentation
    {
        internal static bool IsAlly(string viewerTeam, string subjectTeam)
        {
            return (viewerTeam == "CT" || viewerTeam == "T") && viewerTeam == subjectTeam;
        }

        internal static string SafeName(string value, int limit)
        {
            if (string.IsNullOrWhiteSpace(value) || limit < 1)
                return "---";

            StringBuilder builder = new StringBuilder(Math.Min(value.Length, limit));
            for (int i = 0; i < value.Length && builder.Length < limit; i++)
            {
                char c = value[i];
                if (char.IsControl(c) || char.IsLowSurrogate(c) || char.GetUnicodeCategory(c) == UnicodeCategory.Format || c == '<' || c == '>')
                    continue;

                if (char.IsHighSurrogate(c))
                {
                    if (i + 1 >= value.Length || !char.IsLowSurrogate(value[i + 1]))
                        continue;
                    if (builder.Length + 2 > limit)
                        break;
                    builder.Append(c);
                    builder.Append(value[++i]);
                    continue;
                }

                builder.Append(c);
            }

            return builder.Length == 0 ? "---" : builder.ToString();
        }

        internal static string Row(string name, int kills, int deaths, bool alive, bool showC4, bool mobile)
        {
            string status;
            if (!alive)
                status = "<color=#FF7272>ELIMINADO</color>";
            else if (showC4)
                status = "<color=#FFC94D>C4</color>";
            else
                status = "<color=#83EF95>VIVO</color>";

            string safeName = SafeName(name, mobile ? 12 : 20);
            int clampedKills = Math.Max(0, kills);
            int clampedDeaths = Math.Max(0, deaths);
            return $"{safeName}  •  {clampedKills}K / {clampedDeaths}D  •  {status}";
        }

        internal static string Loadout(string weapon, int money, int? utilities, bool mobile)
        {
            string safeWeapon = SafeName(weapon, mobile ? 11 : 20);
            int safeMoney = Math.Max(0, money);
            string baseText = $"${safeMoney}  •  {safeWeapon}";
            if (utilities.HasValue)
                baseText += $"  •  {Math.Max(0, utilities.Value)} util.";
            return baseText;
        }
    }
}
