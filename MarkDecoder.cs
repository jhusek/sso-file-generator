using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace SsoTemplateFileGenerator
{
    public class MarkDecoder
    {
        private static readonly string ConfigPath =
            Path.Combine(AppContext.BaseDirectory, "MarkMappings.json");

        private static readonly Dictionary<string, string> FallbackMarkTypes = new()
        {
            { "4LYR-F1_1.6",  "SF1u60-X/Y" },
            { "4LYR-F1_2",    "SF2u00-X/Y" },
            { "4LYR-F1_2.28", "SF2u28-X/Y" },
            { "4LYR-F1_2.3",  "SF2u30-X/Y" },
            { "4LYR-F1_3.2",  "SF3u20-X/Y" },
            { "4LYR-F1_5",    "SF5u00-X/Y" },
            { "4LYR-CF_1.6",  "SSF1u6X/Y" },
            { "4LYR-CF_2",    "SSF2u0X/Y" },
            { "4LYR-CF_2.3",  "SSF2u3X/Y" },
            { "4LYR-CF_3.2",  "SSF3u2X/Y" },
            { "4LYR-CF_5",    "SSF5u0X/Y" },
            { "3LYR-CF_1.6",  "RSF1u6X/Y" },
            { "3LYR-CF_2",    "RSF2u0X/Y" },
            { "3LYR-CF_2.3",  "RSF2u3X/Y" },
            { "3LYR-CF_3.2",  "RSF3u2X/Y" },
            { "BV_2.8",       "BF2u8V" },
            { "BH_2.8",       "BF2u8H" },
            { "BV_2.3",       "BF2u3V" },
            { "BH_2.3",       "BF2u3H" },
            { "BV_3.2",       "BF3u2V" },
            { "BH_3.2",       "BF3u2H" }
        };

        public Dictionary<string, string> MarkTypes { get; private set; }

        public MarkDecoder()
        {
            MarkTypes = LoadFromFile() ?? new Dictionary<string, string>(FallbackMarkTypes);
        }

        private static Dictionary<string, string>? LoadFromFile()
        {
            if (!File.Exists(ConfigPath)) return null;
            try
            {
                var entries = JsonSerializer.Deserialize<List<MarkMappingEntry>>(
                    File.ReadAllText(ConfigPath));
                return entries?.ToDictionary(e => e.IntelMark, e => e.AsmlMark);
            }
            catch
            {
                return null;
            }
        }

        public static void SaveToFile(Dictionary<string, string> markTypes)
        {
            var entries = markTypes.Select(kv => new MarkMappingEntry
            {
                IntelMark = kv.Key,
                AsmlMark = kv.Value
            }).ToList();

            var json = JsonSerializer.Serialize(entries,
                new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(ConfigPath, json);
        }

        public string DecodeAsmlMarkFromIntelMark(string intelMark)
        {
            var filteredKeys = new List<string>();
            if (intelMark[0] == '4')
                filteredKeys = MarkTypes.Keys.Where(key => key.StartsWith('4')).ToList();
            else if (intelMark[0] == '3')
                filteredKeys = MarkTypes.Keys.Where(key => key.StartsWith('3')).ToList();
            else
                filteredKeys = MarkTypes.Keys.Where(key => !key.StartsWith('3') && !key.StartsWith('4')).ToList();

            var parts = intelMark.Split('-');
            var sizePart = parts.Length > 1 ? parts[1] : intelMark;
            var matchingKey = filteredKeys.FirstOrDefault(key => key.Contains(sizePart))
                ?? MarkTypes.Keys.Where(key => !key.StartsWith('3') && !key.StartsWith('4'))
                                  .FirstOrDefault(key => key.Contains(sizePart));

            if (matchingKey != null && MarkTypes.TryGetValue(matchingKey, out string? asmlMark))
                return asmlMark;

            throw new KeyNotFoundException($"Intel mark type '{intelMark}' not found.");
        }

        private class MarkMappingEntry
        {
            public string IntelMark { get; set; } = string.Empty;
            public string AsmlMark  { get; set; } = string.Empty;
        }
    }
}
