using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;

namespace OniExtract2024.utils
{
    // Finds the "STRINGS.*" key of a game string from its text, for interface members that
    // return a plain string (IActivationRangeTarget's labels, IThresholdSwitch's tooltips) where
    // the LocString it came from is already gone. Built once from the game's static LocString
    // fields under the STRINGS roots that po_string.json exports (ExportPOString's dictionaries),
    // keyed by the text the player sees, so every key it returns resolves in po_string.json. A
    // mod's own strings are left out: they are not in po_string.json.
    public static class StringKeyIndex
    {
        private static Dictionary<string, List<string>> keysByText;

        // The key whose text is exactly `text`. When several keys share the text, the one whose
        // path contains any of `preferFragments` (case-insensitive, e.g. a prefab id) wins if it
        // is the only such key; otherwise there is no answer and null is returned.
        public static string KeyFor(string text, params string[] preferFragments)
        {
            if (string.IsNullOrEmpty(text)) return null;
            EnsureBuilt();
            List<string> keys;
            if (!keysByText.TryGetValue(text, out keys)) return null;
            if (keys.Count == 1) return keys[0];
            if (preferFragments != null)
            {
                foreach (string fragment in preferFragments.Where(f => !string.IsNullOrEmpty(f)))
                {
                    var preferred = keys.Where(k => k.IndexOf(fragment, StringComparison.OrdinalIgnoreCase) >= 0).ToList();
                    if (preferred.Count == 1) return preferred[0];
                }
            }
            return null;
        }

        // The key a LocString carries (set by LocString.CreateLocStringKeys when the game loads
        // its strings), or null, also when the key is not under a root po_string.json exports
        // (a mod's own strings).
        public static string KeyOf(LocString s)
        {
            if (s == null) return null;
            string key = s.key.String;
            if (string.IsNullOrEmpty(key)) return null;
            string[] parts = key.Split('.');
            return parts.Length > 2 && parts[0] == "STRINGS" && ExportedRoots.Contains(parts[1]) ? key : null;
        }

        // The STRINGS roots po_string.json has a dictionary for: ExportPOString's dictionary fields.
        private static HashSet<string> exportedRoots;
        private static HashSet<string> ExportedRoots
        {
            get
            {
                if (exportedRoots == null)
                    exportedRoots = new HashSet<string>(typeof(ExportPOString)
                        .GetFields(BindingFlags.Public | BindingFlags.Instance)
                        .Where(f => f.FieldType == typeof(Dictionary<string, string>))
                        .Select(f => f.Name), StringComparer.Ordinal);
                return exportedRoots;
            }
        }

        private static void EnsureBuilt()
        {
            if (keysByText != null) return;
            var index = new Dictionary<string, List<string>>(StringComparer.Ordinal);
            Assembly game = typeof(STRINGS.UI).Assembly;
            Type[] types;
            try { types = game.GetTypes(); }
            catch (ReflectionTypeLoadException e) { types = e.Types.Where(t => t != null).ToArray(); }
            foreach (Type t in types)
            {
                if (t.Namespace != "STRINGS" || !ExportedRoots.Contains(RootOf(t).Name)) continue;
                foreach (FieldInfo f in t.GetFields(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly))
                {
                    if (f.FieldType != typeof(LocString)) continue;
                    try
                    {
                        var loc = f.GetValue(null) as LocString;
                        string key = KeyOf(loc) ?? PathOf(t, f);
                        string text = loc == null ? null : loc.ToString();
                        if (string.IsNullOrEmpty(text)) continue;
                        List<string> list;
                        if (!index.TryGetValue(text, out list)) index[text] = list = new List<string>();
                        if (!list.Contains(key)) list.Add(key);
                    }
                    catch (Exception e)
                    {
                        Debug.LogWarning("OniExtract: string " + t.FullName + "." + f.Name + " unreadable: " + e.Message);
                    }
                }
            }
            keysByText = index;
        }

        // The outermost type a nested STRINGS type is declared in (STRINGS.UI for UI.UISIDESCREENS).
        private static Type RootOf(Type t)
        {
            while (t.DeclaringType != null) t = t.DeclaringType;
            return t;
        }

        // STRINGS.UI.UISIDESCREENS.X.Y from the nesting of the declaring types.
        private static string PathOf(Type t, FieldInfo f)
        {
            var parts = new List<string> { f.Name };
            for (Type d = t; d != null; d = d.DeclaringType) parts.Insert(0, d.Name);
            return "STRINGS." + string.Join(".", parts);
        }
    }
}
