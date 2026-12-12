using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;

namespace OniExtract2024.utils
{
    // Finds the "STRINGS.*" key of a game string from its text, for interface members that
    // return a plain string (IActivationRangeTarget's labels, IThresholdSwitch's tooltips) where
    // the LocString it came from is already gone. Built once from every static LocString field in
    // the STRINGS namespace of the loaded assemblies (game and mods), keyed by the text the
    // player sees.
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
        // its strings), or null.
        public static string KeyOf(LocString s)
        {
            if (s == null) return null;
            string key = s.key.String;
            return string.IsNullOrEmpty(key) ? null : key;
        }

        private static void EnsureBuilt()
        {
            if (keysByText != null) return;
            var index = new Dictionary<string, List<string>>(StringComparer.Ordinal);
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                if (a.IsDynamic) continue;
                Type[] types;
                try { types = a.GetTypes(); }
                catch (ReflectionTypeLoadException e) { types = e.Types.Where(t => t != null).ToArray(); }
                catch (Exception) { continue; }
                foreach (Type t in types)
                {
                    if (t.Namespace != "STRINGS") continue;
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
            }
            keysByText = index;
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
