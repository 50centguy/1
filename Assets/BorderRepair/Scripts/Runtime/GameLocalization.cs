using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;

namespace BorderRepair
{
    public enum GameLanguage { Chinese, Japanese, English }

    public static class GameLocalization
    {
        public const string PreferenceKey = "BorderRepair.DisplayLanguage";
        static readonly string[] Codes = { "zh", "ja", "en" };
        static readonly Dictionary<char, List<string[]>> Phrases = new Dictionary<char, List<string[]>>();
        static GameLanguage? current;
        static bool loaded;
        static readonly Regex NightHeader = new Regex(@"^第 (\d+) 晚　现金 ");
        static readonly Regex OrderHeader = new Regex(@"^第 (\d+)/(\d+) 件 · ");

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ReloadPreference() => current = null;


        public static GameLanguage Language => current ??= ReadPreference();
        public static event Action Changed;

        static GameLanguage ReadPreference()
        {
            int index = Array.IndexOf(Codes, PlayerPrefs.GetString(PreferenceKey, "zh"));
            return index < 0 ? GameLanguage.Chinese : (GameLanguage)index;
        }

        public static void Select(GameLanguage language)
        {
            if ((uint)language >= Codes.Length || Language == language) return;
            current = language;
            PlayerPrefs.SetString(PreferenceKey, Codes[(int)language]);
            PlayerPrefs.Save();
            Changed?.Invoke();
        }

        static void Load()
        {
            if (loaded) return;
            var asset = Resources.Load<TextAsset>("GameText");
            if (!asset) return;
            foreach (string line in asset.text.Split('\n'))
            {
                var row = line.TrimEnd('\r').Split('\t');
                if (row.Length != 3 || row[0].Length == 0) continue;
                if (!Phrases.TryGetValue(row[0][0], out var bucket))
                    Phrases[row[0][0]] = bucket = new List<string[]>();
                bucket.Add(row);
            }
            foreach (var bucket in Phrases.Values)
                bucket.Sort((a, b) => b[0].Length.CompareTo(a[0].Length));
            loaded = true;
        }

        public static string Display(string source)
        {
            var language = Language;
            if (language == GameLanguage.Chinese || string.IsNullOrEmpty(source) ||
                source == "中文" || source == "日本語" || source == "English") return source;
            if (source.StartsWith("第 ", StringComparison.Ordinal))
            {
                var header = NightHeader.Match(source);
                if (header.Success)
                {
                    string night = header.Groups[1].Value;
                    string prefix = language == GameLanguage.Japanese ? $"第{night}夜　所持金 " : $"Night {night}   Cash ";
                    return prefix + Display(source.Substring(header.Length));
                }
                header = OrderHeader.Match(source);
                if (header.Success)
                {
                    string prefix = language == GameLanguage.Japanese ? "依頼 " : "Job ";
                    return prefix + header.Groups[1].Value + "/" + header.Groups[2].Value + " · " +
                        Display(source.Substring(header.Length));
                }
            }
            Load();
            StringBuilder result = null;
            int copied = 0;
            for (int i = 0; i < source.Length; i++)
            {
                if (source[i] == '<')
                {
                    int end = source.IndexOf('>', i + 1);
                    if (end >= 0) { i = end; continue; }
                }
                // Preserve filesystem paths shown by the save menu, including CJK folder names.
                if (i + 2 < source.Length && char.IsLetter(source[i]) && source[i+1] == ':' &&
                    (source[i+2] == '/' || source[i+2] == '\\'))
                {
                    int end = source.IndexOf('\n', i);
                    if (end < 0) break;
                    i = end;
                    continue;
                }
                if (!Phrases.TryGetValue(source[i], out var bucket)) continue;
                foreach (var row in bucket)
                {
                    int count = row[0].Length;
                    if (count > source.Length - i || string.CompareOrdinal(source, i, row[0], 0, count) != 0) continue;
                    result ??= new StringBuilder(source.Length + 24);
                    result.Append(source, copied, i - copied);
                    string value = row[(int)language];
                    if (language == GameLanguage.English && result.Length > 0 && value.Length > 0 &&
                        char.IsLetterOrDigit(result[result.Length-1]) && char.IsLetterOrDigit(value[0])) result.Append(' ');
                    result.Append(value);
                    copied = i + count;
                    if (language == GameLanguage.English && copied < source.Length &&
                        source[copied] < 128 && char.IsLetterOrDigit(source[copied]) &&
                        value.Length > 0 && char.IsLetterOrDigit(value[value.Length-1])) result.Append(' ');
                    i = copied - 1;
                    break;
                }
            }
            return result == null ? source : result.Append(source, copied, source.Length - copied).ToString();
        }
    }
}
