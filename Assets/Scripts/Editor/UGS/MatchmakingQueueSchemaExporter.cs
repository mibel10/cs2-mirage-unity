#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace CS2Prototype.Editor.UGS
{
    /// <summary>
    /// Exports Unity Gaming Services Matchmaker queue schema JSON files for the Unity Dashboard.
    /// Schema reference: https://ugs-config-schemas.unity3d.com/v1/matchmaker/matchmaker-queue.schema.json
    /// </summary>
    public static class MatchmakingQueueSchemaExporter
    {
        private const string MenuRoot = "CS2 Prototype/UGS/Matchmaking/";
        private const string OutputDirectory = "docs/ugs/matchmaking";

        [MenuItem(MenuRoot + "Export All Queue Schemas")]
        public static void ExportAll()
        {
            var results = new List<string>();
            results.Add(ExportQueue(Premier5v5(), "premier_5v5.json"));
            results.Add(ExportQueue(Competitive5v5(), "competitive_5v5.json"));
            results.Add(ExportQueue(Wingman2v2(), "wingman_2v2.json"));
            results.Add(ExportQueue(DeathmatchBackfill(), "deathmatch_backfill.json"));

            AssetDatabase.Refresh();
            string message = "Exported matchmaking queue schemas:\n" + string.Join("\n", results);
            Debug.Log("[UGS Matchmaking] " + message);
            if (!Application.isBatchMode)
                EditorUtility.DisplayDialog("Matchmaking Queue Export", message, "OK");
        }

        [MenuItem(MenuRoot + "Export Premier 5v5")]
        public static void ExportPremier5v5()
        {
            ExportSingle(Premier5v5(), "premier_5v5.json");
        }

        [MenuItem(MenuRoot + "Export Competitive 5v5")]
        public static void ExportCompetitive5v5()
        {
            ExportSingle(Competitive5v5(), "competitive_5v5.json");
        }

        [MenuItem(MenuRoot + "Export Wingman 2v2")]
        public static void ExportWingman2v2()
        {
            ExportSingle(Wingman2v2(), "wingman_2v2.json");
        }

        [MenuItem(MenuRoot + "Export Deathmatch Backfill")]
        public static void ExportDeathmatchBackfill()
        {
            ExportSingle(DeathmatchBackfill(), "deathmatch_backfill.json");
        }

        private static void ExportSingle(Dictionary<string, object> queue, string fileName)
        {
            string path = ExportQueue(queue, fileName);
            AssetDatabase.Refresh();
            Debug.Log($"[UGS Matchmaking] Exported queue schema: {path}");
            if (!Application.isBatchMode)
                EditorUtility.DisplayDialog("Matchmaking Queue Export", $"Exported:\n{path}", "OK");
        }

        private static string ExportQueue(Dictionary<string, object> queue, string fileName)
        {
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string directory = Path.Combine(projectRoot, OutputDirectory);
            Directory.CreateDirectory(directory);

            string fullPath = Path.Combine(directory, fileName);
            string json = SerializeJson(queue, 0) + "\n";
            File.WriteAllText(fullPath, json, new UTF8Encoding(false));
            return Path.Combine(OutputDirectory, fileName).Replace("\\", "/");
        }

        private static Dictionary<string, object> Premier5v5()
        {
            return CreateQueue(
                name: "premier-5v5",
                maxPlayersPerTicket: 5,
                poolName: "premier-5v5-default",
                timeoutSeconds: 120,
                backfillEnabled: false,
                teams: new List<object>
                {
                    CreateTeam("TeamA", 1, 1, 5, 5),
                    CreateTeam("TeamB", 1, 1, 5, 5)
                },
                matchRules: new List<object>());
        }

        private static Dictionary<string, object> Competitive5v5()
        {
            return CreateQueue(
                name: "competitive-5v5",
                maxPlayersPerTicket: 5,
                poolName: "competitive-5v5-default",
                timeoutSeconds: 90,
                backfillEnabled: false,
                teams: new List<object>
                {
                    CreateTeam("CounterTerrorists", 1, 1, 5, 5),
                    CreateTeam("Terrorists", 1, 1, 5, 5)
                },
                matchRules: new List<object>());
        }

        private static Dictionary<string, object> Wingman2v2()
        {
            return CreateQueue(
                name: "wingman-2v2",
                maxPlayersPerTicket: 2,
                poolName: "wingman-2v2-default",
                timeoutSeconds: 60,
                backfillEnabled: false,
                teams: new List<object>
                {
                    CreateTeam("TeamA", 1, 1, 2, 2),
                    CreateTeam("TeamB", 1, 1, 2, 2)
                },
                matchRules: new List<object>());
        }

        private static Dictionary<string, object> DeathmatchBackfill()
        {
            return CreateQueue(
                name: "deathmatch-backfill",
                maxPlayersPerTicket: 4,
                poolName: "deathmatch-backfill-default",
                timeoutSeconds: 45,
                backfillEnabled: true,
                teams: new List<object>
                {
                    CreateTeam("Players", 1, 1, 4, 10,
                        playerCountRelaxations: new List<object>
                        {
                            CreateRangeRelaxation("RangeControl.ReplaceMin", 15, "Oldest", 2)
                        })
                },
                matchRules: new List<object>());
        }

        private static Dictionary<string, object> CreateQueue(
            string name,
            int maxPlayersPerTicket,
            string poolName,
            int timeoutSeconds,
            bool backfillEnabled,
            List<object> teams,
            List<object> matchRules)
        {
            return new Dictionary<string, object>
            {
                ["name"] = name,
                ["enabled"] = true,
                ["maxPlayersPerTicket"] = maxPlayersPerTicket,
                ["defaultPool"] = CreatePool(poolName, timeoutSeconds, backfillEnabled, teams, matchRules),
                ["filteredPools"] = new List<object>()
            };
        }

        private static Dictionary<string, object> CreatePool(
            string name,
            int timeoutSeconds,
            bool backfillEnabled,
            List<object> teams,
            List<object> matchRules)
        {
            return new Dictionary<string, object>
            {
                ["name"] = name,
                ["enabled"] = true,
                ["matchHosting"] = new Dictionary<string, object>
                {
                    ["type"] = "MatchId"
                },
                ["timeoutSeconds"] = timeoutSeconds,
                ["matchLogic"] = new Dictionary<string, object>
                {
                    ["name"] = name + "-logic",
                    ["backfillEnabled"] = backfillEnabled,
                    ["matchDefinition"] = new Dictionary<string, object>
                    {
                        ["teams"] = teams,
                        ["matchRules"] = matchRules
                    }
                },
                ["variants"] = new List<object>()
            };
        }

        private static Dictionary<string, object> CreateTeam(
            string name,
            int teamCountMin,
            int teamCountMax,
            int playerCountMin,
            int playerCountMax,
            List<object> teamCountRelaxations = null,
            List<object> playerCountRelaxations = null)
        {
            return new Dictionary<string, object>
            {
                ["name"] = name,
                ["teamCount"] = CreateRange(teamCountMin, teamCountMax, teamCountRelaxations),
                ["playerCount"] = CreateRange(playerCountMin, playerCountMax, playerCountRelaxations),
                ["teamRules"] = new List<object>()
            };
        }

        private static Dictionary<string, object> CreateRange(int min, int max, List<object> relaxations = null)
        {
            var range = new Dictionary<string, object>
            {
                ["min"] = min,
                ["max"] = max
            };

            if (relaxations != null && relaxations.Count > 0)
            {
                range["relaxations"] = relaxations;
            }

            return range;
        }

        private static Dictionary<string, object> CreateRangeRelaxation(string type, int atSeconds, string ageType, int value)
        {
            return new Dictionary<string, object>
            {
                ["type"] = type,
                ["atSeconds"] = (double)atSeconds,
                ["ageType"] = ageType,
                ["value"] = (double)value
            };
        }

        private static string SerializeJson(object value, int indentLevel)
        {
            var sb = new StringBuilder();
            WriteJson(value, sb, indentLevel);
            return sb.ToString();
        }

        private static void WriteJson(object value, StringBuilder sb, int indentLevel)
        {
            if (value == null)
            {
                sb.Append("null");
                return;
            }

            switch (value)
            {
                case string s:
                    WriteString(s, sb);
                    return;
                case bool b:
                    sb.Append(b ? "true" : "false");
                    return;
                case int i:
                    sb.Append(i);
                    return;
                case long l:
                    sb.Append(l);
                    return;
                case float f:
                    sb.Append(f.ToString(System.Globalization.CultureInfo.InvariantCulture));
                    return;
                case double d:
                    sb.Append(d.ToString("0.0################", System.Globalization.CultureInfo.InvariantCulture));
                    return;
                case Dictionary<string, object> dict:
                    WriteObject(dict, sb, indentLevel);
                    return;
                case List<object> list:
                    WriteArray(list, sb, indentLevel);
                    return;
                default:
                    WriteString(value.ToString(), sb);
                    return;
            }
        }

        private static void WriteObject(Dictionary<string, object> dict, StringBuilder sb, int indentLevel)
        {
            sb.Append("{");
            if (dict.Count == 0)
            {
                sb.Append("}");
                return;
            }

            sb.Append('\n');
            int index = 0;
            foreach (KeyValuePair<string, object> kvp in dict)
            {
                AppendIndent(sb, indentLevel + 1);
                WriteString(kvp.Key, sb);
                sb.Append(": ");
                WriteJson(kvp.Value, sb, indentLevel + 1);
                index++;
                if (index < dict.Count)
                {
                    sb.Append(',');
                }

                sb.Append('\n');
            }

            AppendIndent(sb, indentLevel);
            sb.Append("}");
        }

        private static void WriteArray(List<object> list, StringBuilder sb, int indentLevel)
        {
            sb.Append("[");
            if (list.Count == 0)
            {
                sb.Append("]");
                return;
            }

            sb.Append('\n');
            for (int i = 0; i < list.Count; i++)
            {
                AppendIndent(sb, indentLevel + 1);
                WriteJson(list[i], sb, indentLevel + 1);
                if (i < list.Count - 1)
                {
                    sb.Append(',');
                }

                sb.Append('\n');
            }

            AppendIndent(sb, indentLevel);
            sb.Append("]");
        }

        private static void AppendIndent(StringBuilder sb, int indentLevel)
        {
            sb.Append(' ', indentLevel * 2);
        }

        private static void WriteString(string value, StringBuilder sb)
        {
            sb.Append('"');
            foreach (char c in value)
            {
                switch (c)
                {
                    case '\\': sb.Append("\\\\"); break;
                    case '"': sb.Append("\\\""); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (char.IsControl(c))
                        {
                            sb.Append("\\u");
                            sb.Append(((int)c).ToString("x4"));
                        }
                        else
                        {
                            sb.Append(c);
                        }

                        break;
                }
            }

            sb.Append('"');
        }
    }
}
#endif
