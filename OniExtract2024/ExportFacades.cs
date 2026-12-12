using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Database;
using Newtonsoft.Json;
using STRINGS;
using UnityEngine;
using OniExtract2024.building;
using Path = System.IO.Path;

namespace OniExtract2024
{
    // Building skins (Db.GetBuildingFacades) and artworks (Db.GetArtableStages), the values a
    // blueprint stores under BuildingFacade { CurrentFacade } and Artable { CurrentStage }. Mod
    // skins and artworks register through the same Db calls and come out the same way. Each entry
    // points at its icon in ui_image_facade/, written by the UI sprites step, which runs first.
    // See docs/EXPORT_SCHEMA.md ("building_facades.json", "artable_stages.json").
    public static class ExportFacades
    {
        public static void Run()
        {
            Rects = FacadeImageRectStore.Load();
            var facades = new ExportBuildingFacades();
            foreach (BuildingFacadeResource f in Db.GetBuildingFacades().resources)
            {
                if (f == null)
                    continue;
                try
                {
                    facades.facades.Add(new OutBuildingFacade(f));
                }
                catch (Exception e)
                {
                    Debug.LogWarning("OniExtract: building facade " + f.Id + " not exported: " + e.Message);
                }
            }
            facades.facades.Sort((a, b) => string.CompareOrdinal(a.id, b.id));
            facades.ExportJsonFile();

            var stages = new ExportArtableStages();
            foreach (ArtableStage s in Db.GetArtableStages().resources)
            {
                if (s == null)
                    continue;
                try
                {
                    stages.stages.Add(new OutArtableStage(s));
                }
                catch (Exception e)
                {
                    Debug.LogWarning("OniExtract: artable stage " + s.Id + " not exported: " + e.Message);
                }
            }
            stages.stages.Sort((a, b) => string.CompareOrdinal(a.id, b.id));
            stages.ExportJsonFile();

            // Renders of skins and artworks no longer loaded (a mod since disabled) go too.
            var loaded = new HashSet<string>(StringComparer.Ordinal);
            foreach (var f in Db.GetBuildingFacades().resources) if (f != null) loaded.Add(f.Id);
            foreach (var s in Db.GetArtableStages().resources) if (s != null) loaded.Add(s.id);
            int pruned = FacadeImageRectStore.PruneTo(loaded);
            if (pruned > 0)
                Debug.Log("OniExtract: pruned " + pruned + " stale skin and artwork renders.");

            Debug.Log("OniExtract: " + facades.facades.Count + " building facades ("
                + facades.facades.Count(f => f.sprite == null) + " without an icon), " + stages.stages.Count
                + " artable stages (" + stages.stages.Count(s => s.sprite == null) + " without an icon).");
        }

        // ui_image_facade/{permit set}/{file}.png, as the UI sprites step names it; null when that
        // step wrote no file this run (no real sprite, or the step did not run). The folder is not
        // pruned, so the file alone does not prove the permit still has that icon.
        internal static string SpritePath(string permitSetId, PermitResource permit)
        {
            if (!ExportUISprite.IsRealIcon(permit.GetPermitPresentationInfo().sprite))
                return null;
            string rel = "ui_image_facade/" + permitSetId + "/" + ExportUISprite.GetFacadeUIImageFileName(permit) + ".png";
            return File.Exists(Path.Combine(Util.RootFolder(), "export", rel)) ? rel : null;
        }

        // facade_image_rects.json, read once per run.
        private static Dictionary<string, UiImageRect> Rects = new Dictionary<string, UiImageRect>();

        // The hi-res render of a skin or artwork and its rect, when the building-image tool made
        // one: both or neither.
        internal static void Render(string id, out string image, out UiImageRect? rect)
        {
            image = null;
            rect = null;
            if (!Rects.TryGetValue(id, out UiImageRect r))
                return;
            string rel = "facade_image/" + id + ".png";
            if (!File.Exists(Path.Combine(Util.RootFolder(), "export", rel)))
                return;
            image = rel;
            rect = r;
        }

        internal static List<string> OrNull(string[] ids)
        {
            return ids == null || ids.Length == 0 ? null : ids.ToList();
        }
    }

    public class ExportBuildingFacades : BaseExport
    {
        public override string ExportFileName { get; set; } = "building_facades";
        public List<OutBuildingFacade> facades = new List<OutBuildingFacade>();
    }

    public class ExportArtableStages : BaseExport
    {
        public override string ExportFileName { get; set; } = "artable_stages";
        public List<OutArtableStage> stages = new List<OutArtableStage>();
    }

    public class OutBuildingFacade
    {
        // BuildingFacade.CurrentFacade in a blueprint. "DEFAULT_FACADE" there means the building's
        // own look, and is not an entry here.
        public string id;
        // The building it skins.
        public string prefabId;
        public string name;
        public string description;
        // PermitRarity name: Universal, Loyalty, Common, Decent, Nifty, Splendid, ...
        public string rarity;
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public List<string> requiredDlcIds;
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public List<string> forbiddenDlcIds;
        // The kanim the skin swaps in for the building's own.
        public string animFile;
        // Workable kanims the skin swaps too (interaction anims), by the building's own name.
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public Dictionary<string, string> interactAnims;
        // Free-form values some skins carry (BuildingFacadeResource.Data).
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public Dictionary<string, string> data;
        // The icon, relative to the export folder; null when the UI sprites step wrote none.
        public string sprite;
        // The hi-res render (facade_image/{id}.png, from Export Building Images) and its rect in
        // the uiImageRect convention; both omitted until that tool has run.
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public string image;
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public UiImageRect? imageRect;

        public OutBuildingFacade(BuildingFacadeResource f)
        {
            id = f.Id;
            prefabId = f.PrefabID;
            name = UI.StripLinkFormatting(f.Name);
            description = f.Description;
            rarity = f.Rarity.ToString();
            requiredDlcIds = ExportFacades.OrNull(f.requiredDlcIds);
            forbiddenDlcIds = ExportFacades.OrNull(f.forbiddenDlcIds);
            animFile = f.AnimFile;
            interactAnims = f.InteractFile != null && f.InteractFile.Count > 0 ? f.InteractFile : null;
            data = f.Data != null && f.Data.Count > 0 ? f.Data : null;
            sprite = ExportFacades.SpritePath(Db.Get().Permits.BuildingFacades.Id, f);
            ExportFacades.Render(id, out image, out imageRect);
        }
    }

    public class OutArtableStage
    {
        // Artable.CurrentStage in a blueprint. "Default" there means not yet painted or sculpted,
        // and is not an entry here.
        public string id;
        // The sculpture or canvas building it belongs to.
        public string prefabId;
        public string name;
        public string description;
        // Bad, Okay or Great; null for a stage still awaiting art.
        public string quality;
        // The ArtableStatusType it was registered with.
        public string status;
        // Decor the finished artwork gives.
        public int decor;
        // Whether the artist cheers on finishing it.
        public bool cheerOnComplete;
        public string rarity;
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public List<string> requiredDlcIds;
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public List<string> forbiddenDlcIds;
        // The artwork's kanim, the anim in it, and the symbol drawn (when the stage names one).
        public string animFile;
        public string anim;
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public string symbolName;
        public string sprite;
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public string image;
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public UiImageRect? imageRect;

        public OutArtableStage(ArtableStage s)
        {
            id = s.id;
            prefabId = s.prefabId;
            name = UI.StripLinkFormatting(s.Name);
            description = s.Description;
            status = s.statusItem != null ? s.statusItem.StatusType.ToString() : null;
            quality = ArtworkQuality.ForStatus(status);
            decor = s.decor;
            cheerOnComplete = s.cheerOnComplete;
            rarity = s.Rarity.ToString();
            requiredDlcIds = ExportFacades.OrNull(s.requiredDlcIds);
            forbiddenDlcIds = ExportFacades.OrNull(s.forbiddenDlcIds);
            animFile = s.animFile;
            anim = s.anim;
            symbolName = string.IsNullOrEmpty(s.symbolName) ? null : s.symbolName;
            sprite = ExportFacades.SpritePath(Db.Get().Permits.ArtableStages.Id, s);
            ExportFacades.Render(id, out image, out imageRect);
        }
    }
}
