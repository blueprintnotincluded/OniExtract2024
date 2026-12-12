using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;
using UnityEngine;

namespace OniExtract2024.building
{
    /// <summary>
    /// export/facade_image_rects.json: the measured rect of every skin and artwork render in
    /// export/facade_image/, keyed by permit id, in the uiImageRect convention (cells, relative to
    /// the building's footprint). The building-image sweep replaces it; the game-data export
    /// reads it into building_facades.json and artable_stages.json and prunes it to the permits
    /// loaded. The same decoupling as <see cref="UiImageRectStore"/>, for the same reason.
    /// </summary>
    public static class FacadeImageRectStore
    {
        public static string PersistPath =>
            Path.Combine(Util.RootFolder(), "export", "facade_image_rects.json");

        public static string ImageDir =>
            Path.Combine(Util.RootFolder(), "export", "facade_image");

        public static Dictionary<string, UiImageRect> Load()
        {
            try
            {
                if (File.Exists(PersistPath))
                {
                    var data = JsonConvert.DeserializeObject<Dictionary<string, UiImageRect>>(File.ReadAllText(PersistPath));
                    if (data != null) return data;
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning("OniExtract: failed to load " + PersistPath + ": " + e.Message);
            }
            return new Dictionary<string, UiImageRect>();
        }

        public static bool ReplaceAll(IDictionary<string, UiImageRect> rects)
        {
            var sorted = new SortedDictionary<string, UiImageRect>(StringComparer.Ordinal);
            foreach (var kv in rects)
                sorted[kv.Key] = new UiImageRect { x = Round(kv.Value.x), y = Round(kv.Value.y), w = Round(kv.Value.w), h = Round(kv.Value.h) };
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(PersistPath));
                File.WriteAllText(PersistPath, JsonConvert.SerializeObject(sorted, Formatting.Indented));
                return true;
            }
            catch (Exception e)
            {
                Debug.LogWarning("OniExtract: failed to write " + PersistPath + ": " + e);
                return false;
            }
        }

        // Drops the rects and PNGs of permits not in `keep` (a skin from a mod since disabled).
        // Returns how many permits had a rect or PNG removed.
        public static int PruneTo(ICollection<string> keep)
        {
            var keepSet = new HashSet<string>(keep, StringComparer.Ordinal);
            var removed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var rects = Load();
            var stale = new List<string>();
            foreach (string id in rects.Keys)
                if (!keepSet.Contains(id)) stale.Add(id);
            if (stale.Count > 0)
            {
                foreach (string id in stale)
                {
                    rects.Remove(id);
                    removed.Add(id);
                }
                if (!ReplaceAll(rects))
                    throw new IOException("could not write " + PersistPath + " after removing " + stale.Count + " stale rects");
            }
            if (Directory.Exists(ImageDir))
                foreach (string png in ExportPruning.Stale(Directory.GetFiles(ImageDir, "*.png"), keepSet))
                {
                    File.Delete(png);
                    removed.Add(Path.GetFileNameWithoutExtension(png));
                }
            return removed.Count;
        }

        private static float Round(float v) => Mathf.Round(v * 10000f) / 10000f;
    }
}
