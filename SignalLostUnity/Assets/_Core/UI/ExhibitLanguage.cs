using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Localization.Tables;

namespace SignalLost.Core.UI
{
    public static class ExhibitLanguage
    {
        private static readonly Dictionary<bool, Dictionary<string, string>> tables = new();
        private static Dictionary<string, string> selected;
        public static bool IsEnglish { get; private set; }
        public static event Action LanguageChanged;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset()
        {
            tables.Clear();
            selected = null;
            IsEnglish = false;
            LanguageChanged = null;
        }

        public static void InitializeExhibition()
        {
            if (selected == null) Select(true);
        }

        public static void Select(bool english)
        {
            if (!tables.TryGetValue(english, out var strings))
            {
                var name = english ? "English" : "Chinese";
                var table = Resources.Load<StringTable>("ExhibitionLanguage/" + name);
                if (table == null)
                {
                    Debug.LogError("Missing exhibition string table: " + name);
                    return;
                }
                strings = new Dictionary<string, string>(table.Count, StringComparer.Ordinal);
                foreach (var entry in table.Values)
                    strings.Add(table.SharedData.GetEntry(entry.KeyId).Key, entry.LocalizedValue);
                tables.Add(english, strings);
            }
            selected = strings;
            IsEnglish = english;
            LanguageChanged?.Invoke();
        }

        public static string Local(string source)
        {
            return source != null && selected != null && selected.TryGetValue(source, out var value) ? value : source;
        }
    }
}
