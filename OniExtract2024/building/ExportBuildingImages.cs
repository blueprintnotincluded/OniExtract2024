using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace OniExtract2024.building
{
    /// <summary>
    /// In-game building-image exporter. Triggered from a pause-screen button
    /// (see ConnectionExportPatches). Iterates Assets.BuildingDefs, spawns each
    /// building off-screen, renders it at 200 px/cell via BuildingImageSnapshotter,
    /// and writes ui_image/{prefabId}.png — overwriting the low-res atlas icons
    /// produced by the game-data export. Also handles terrain features (geysers, vents,
    /// volcanoes) and plants, which export their icons but need rects measured in-game.
    ///
    /// Run order: Export Game Data first (all icons), then this in-game
    /// pass (overwrites building icons with hi-res kanim renders, adds terrain rects).
    /// </summary>
    public static class ExportBuildingImages
    {
        private const string ExportName = "building images";

        public static bool IsRunning => InGameExport.Running == ExportName;

        public static string OutputDir =>
            Path.Combine(Util.RootFolder(), "export", "ui_image");

        // Terrain features (geyser variants, vents, volcanoes, oil reservoir) to export rects for.
        // These appear in geyser.json and entities.json but are not BuildingDefs.
        private static readonly string[] TerrainFeaturePrefabNames = new[]
        {
            "GeyserGeneric_big_volcano",
            "GeyserGeneric_chlorine_gas",
            "GeyserGeneric_chlorine_gas_cool",
            "GeyserGeneric_filthy_water",
            "GeyserGeneric_hot_co2",
            "GeyserGeneric_hot_hydrogen",
            "GeyserGeneric_hot_po2",
            "GeyserGeneric_hot_steam",
            "GeyserGeneric_hot_water",
            "GeyserGeneric_liquid_co2",
            "GeyserGeneric_liquid_sulfur",
            "GeyserGeneric_methane",
            "GeyserGeneric_molten_aluminum",
            "GeyserGeneric_molten_cobalt",
            "GeyserGeneric_molten_copper",
            "GeyserGeneric_molten_gold",
            "GeyserGeneric_molten_iron",
            "GeyserGeneric_molten_niobium",
            "GeyserGeneric_molten_tungsten",
            "GeyserGeneric_murky_brine",
            "GeyserGeneric_oil_drip",
            "GeyserGeneric_salt_water",
            "GeyserGeneric_slimy_po2",
            "GeyserGeneric_slush_salt_water",
            "GeyserGeneric_slush_water",
            "GeyserGeneric_small_volcano",
            "GeyserGeneric_steam",
            "NiobiumGeyser",
            "OilWell",
            "SmallReefGeyser",
            "UnderwaterVent",
        };

        // Per-building rendered-image rectangle (cells, footprint-relative), keyed by
        // prefab tag name (== building.json `name`). Filled during the sweep, then merged
        // into database/building.json so the website can place each tight-cropped icon
        // without squishing its overhang. See docs/WEBSITE_POSTPROCESSING.md "uiImageRect".
        private static readonly Dictionary<string, UiImageRect> Rects =
            new Dictionary<string, UiImageRect>();

        // How each of those images was made; becomes building_image_report.json.
        private static readonly Dictionary<string, BuildingImageReportEntry> Report =
            new Dictionary<string, BuildingImageReportEntry>();

        // The same two for the skin and artwork renders in facade_image/, keyed by permit id;
        // they become facade_image_rects.json and facade_image_report.json.
        private static readonly Dictionary<string, UiImageRect> FacadeRects =
            new Dictionary<string, UiImageRect>();
        private static readonly Dictionary<string, BuildingImageReportEntry> FacadeReport =
            new Dictionary<string, BuildingImageReportEntry>();
        private static int facadesRendered, stagesRendered, permitsSkipped;
        // False when the skin and artwork pass kept the previous renders (see RenderPermits).
        private static bool permitsRan;

        public static void Start()
        {
            if (InGameExport.TryBegin(ExportName))
                Game.Instance.StartCoroutine(Run());
        }

        private static IEnumerator Run()
        {
            // Replaced on success; what the user sees if the export throws part-way.
            string summary = "The building images export stopped early. See Player.log for the error.";
            try
            {
                Rects.Clear();
                Report.Clear();
                FacadeRects.Clear();
                FacadeReport.Clear();
                Debug.Log("OniExtract: building-image export started -> " + OutputDir);

                // Rocket modules need a CraftModuleInterface ancestor to find on spawn.
                // Attach the minimum set to the world object so they bind rather than
                // null-ref. Pattern taken from Sgt_Imalas AnimExportTool/Patches.cs.
                var worldGO = ClusterManager.Instance.activeWorld.gameObject;
                worldGO.AddOrGet<ClusterDestinationSelector>();
                worldGO.AddOrGet<ClusterTraveler>();
                worldGO.AddOrGet<Clustercraft>();
                worldGO.AddOrGet<CraftModuleInterface>();

                // Spawn somewhere the surroundings cannot leak into the images; see SpawnArea.
                Vector3 spawnPos = Grid.CellToPos(SpawnArea.Find(out string spawnNote, out bool spawnClear));
                if (spawnClear)
                    Debug.Log("OniExtract: building images " + spawnNote + ".");
                else
                    Debug.LogWarning("OniExtract: building images: " + spawnNote + ".");

                // notRendered: spawned, but gone or empty by the time the snapshot ran, so no
                // image was written (a mod that deletes its own building on spawn, say).
                int exported = 0, skipped = 0, artOnly = 0;
                var notRendered = new List<string>();
                foreach (var def in Assets.BuildingDefs)
                {
                    GameObject temp;
                    bool spawned = BuildingSpawnFilter.IsRenderable(def);
                    if (spawned)
                    {
                        temp = def.Create(spawnPos, null,
                            new List<Tag> { SimHashes.Unobtanium.CreateTag() }, null, 100f, def.BuildingComplete);
                    }
                    else if (BuildingSpawnFilter.HasArt(def))
                    {
                        temp = CreateArtOnly(def, spawnPos);
                    }
                    else
                    {
                        skipped++;
                        continue;
                    }
                    if (temp == null)
                    {
                        skipped++;
                        continue;
                    }

                    // The footprint is passed explicitly because an art-only object has no
                    // Building to derive it from; for a real spawn it is the same value.
                    var snapshotter = temp.AddOrGet<BuildingImageSnapshotter>();
                    snapshotter.StartExport(OutputDir, Rects, def.WidthInCells, def.HeightInCells,
                        Report, spawned ? "spawned" : "artOnly");
                    // Wait for the snapshotter to destroy the temp building. Unity defers
                    // Destroy to end-of-frame, so IsNullOrDestroyed becomes true one frame
                    // after KDestroyGameObject — the while loop handles this robustly.
                    while (!temp.IsNullOrDestroyed())
                        yield return null;

                    // A real spawn that drew nothing (FishFeeder on U60) still has art: draw
                    // that art-only rather than leave the atlas icon behind.
                    if (spawned && !Rects.ContainsKey(def.PrefabID) && BuildingSpawnFilter.HasArt(def))
                    {
                        Debug.LogWarning("OniExtract: " + def.PrefabID + " drew nothing when spawned; rendering it art-only.");
                        spawned = false;
                        temp = CreateArtOnly(def, spawnPos);
                        if (temp != null)
                        {
                            temp.AddOrGet<BuildingImageSnapshotter>().StartExport(OutputDir, Rects,
                                def.WidthInCells, def.HeightInCells, Report, "artOnly");
                            while (!temp.IsNullOrDestroyed())
                                yield return null;
                        }
                    }

                    // The snapshotter records a rect exactly when it writes the PNG, so the
                    // rect is the evidence that this building was exported.
                    if (Rects.ContainsKey(def.PrefabID))
                    {
                        exported++;
                        if (!spawned) artOnly++;
                    }
                    else
                        notRendered.Add(def.PrefabID);
                }

                // Terrain features (geysers, vents, volcanoes, oil reservoir). Not BuildingDefs,
                // so the loop above never reaches them. Spawned through the same path the game
                // uses — KInstantiate + SetActive — because ONI prefabs are stored inactive: a
                // raw Object.Instantiate clone never runs Awake/OnSpawn, so its
                // KBatchedAnimController never registers with KAnimBatchManager and
                // BuildingKanimRenderer draws nothing. The snapshotter then poses and destroys
                // it exactly as it does for buildings, so both paths share one measurement path.
                int terrainExported = 0, terrainSkipped = 0;
                foreach (string prefabName in TerrainFeaturePrefabNames)
                {
                    GameObject prefab = Assets.TryGetPrefab(prefabName);
                    if (prefab == null)
                    {
                        Debug.LogWarning("OniExtract: terrain feature prefab not found: " + prefabName);
                        terrainSkipped++;
                        continue;
                    }

                    // Footprint comes from KBoxCollider2D, which EntityTemplates.ConfigPlacedEntity
                    // sets to exactly (width, height) in cells — the same values geyser.json carries.
                    if (!TryGetFootprint(prefab, out int cellW, out int cellH))
                    {
                        Debug.LogWarning("OniExtract: no KBoxCollider2D footprint on " + prefabName);
                        terrainSkipped++;
                        continue;
                    }

                    GameObject temp = Util.KInstantiate(prefab, spawnPos, Quaternion.identity);
                    if (temp == null)
                    {
                        terrainSkipped++;
                        continue;
                    }
                    temp.SetActive(true);

                    var snapshotter = temp.AddOrGet<BuildingImageSnapshotter>();
                    snapshotter.StartExport(OutputDir, Rects, cellW, cellH, Report, "spawned");
                    while (!temp.IsNullOrDestroyed())
                        yield return null;
                    if (Rects.ContainsKey(prefabName))
                        terrainExported++;
                    else
                        notRendered.Add(prefabName);
                }

                // Plants: every Plant-tagged prefab, which the website draws on the canvas as
                // it draws geysers, so they go through the same spawn-and-measure path. Branch
                // prefabs (ForestTreeBranch and the like, PlantBranch-tagged) are left out: a
                // branch cannot stand without a trunk, and the trees that have fixed branch
                // offsets are drawn whole, trunk and canopy, instead (PlantCanopy). The
                // footprint is the plant's own occupied box (PlantFootprint): a ceiling plant's
                // hangs below its cell, a tree's takes in its branches.
                int plantExported = 0, plantSkipped = 0, canopies = 0;
                var plantIds = new List<string>();
                foreach (KPrefabID kpid in Assets.Prefabs)
                    if (kpid != null && kpid.HasTag(GameTags.Plant) && !kpid.HasTag(GameTags.PlantBranch))
                        plantIds.Add(kpid.PrefabTag.Name);
                plantIds.Sort(StringComparer.Ordinal);
                foreach (string prefabName in plantIds)
                {
                    GameObject prefab = Assets.TryGetPrefab(prefabName);
                    if (prefab == null || !PlantFootprint.TryMeasure(prefab, out CellBox footprint))
                    {
                        Debug.LogWarning("OniExtract: no footprint for plant " + prefabName);
                        plantSkipped++;
                        continue;
                    }

                    GameObject temp = Util.KInstantiate(prefab, spawnPos, Quaternion.identity);
                    if (temp == null)
                    {
                        plantSkipped++;
                        continue;
                    }
                    temp.SetActive(true);
                    // A plant uproots itself, and a crop then dies and destroys itself, when
                    // the cells it monitors are not solid: the floor for most, the ceiling for
                    // a hanging plant, which the spawn site has no ceiling for, the backwall
                    // behind it for the Prehistoric Planet corals and urchins. Monitoring no
                    // cells is a configuration the game itself uses (VineBranch). The monitor
                    // reads its cells in OnSpawn, a frame after SetActive, but a config's
                    // OnPrefabInit runs inside SetActive and may set the cells afresh
                    // (ExtendPlantEntityToRequireBackwall does), so clear them after it.
                    var uprootedMonitor = temp.GetComponent<UprootedMonitor>();
                    if (uprootedMonitor != null)
                        uprootedMonitor.SetNewMonitorCells(new CellOffset[0]);
                    if (PlantCanopy.Attach(temp) > 0)
                        canopies++;

                    var snapshotter = temp.AddOrGet<BuildingImageSnapshotter>();
                    snapshotter.StartExport(OutputDir, Rects, footprint.w, footprint.h, Report, "spawned",
                        footprint: footprint, plant: true);
                    while (!temp.IsNullOrDestroyed())
                        yield return null;
                    if (Rects.ContainsKey(prefabName))
                        plantExported++;
                    else
                        notRendered.Add(prefabName);
                }

                // Skins and artworks: each building again, wearing each of its facades and
                // showing each of its artworks, on the same canvas rules.
                var permits = RenderPermits(spawnPos, notRendered);
                while (permits.MoveNext())
                    yield return permits.Current;

                Debug.Log("OniExtract: building-image export complete -> " + exported + " exported ("
                    + artOnly + " of them art-only), " + skipped + " skipped.");
                Debug.Log("OniExtract: terrain-feature export complete -> " + terrainExported + " exported, " + terrainSkipped + " skipped.");
                Debug.Log("OniExtract: plant export complete -> " + plantExported + " exported (" + canopies
                    + " of them with their branches), " + plantSkipped + " skipped.");
                if (notRendered.Count > 0)
                    Debug.LogWarning("OniExtract: spawned but not rendered (no image written): " + string.Join(", ", notRendered));

                // This sweep measured everything it can render, so its rects replace the
                // store rather than merge into it: see UiImageRectStore.ReplaceAll.
                PatchBuildingJsonRects(Rects, replaceStore: true);
                VerifyRectsMatchPngs(Rects);

                var clipped = new List<string>();
                int grown = 0;
                foreach (var kv in Report)
                {
                    if (kv.Value.clipped) clipped.Add(kv.Key);
                    if (kv.Value.canvasGrownEdges != null) grown++;
                }
                bool reportWritten = BuildingImageReport.ReplaceAll(Report);
                bool facadesWritten = !permitsRan || (FacadeImageRectStore.ReplaceAll(FacadeRects)
                    & BuildingImageReport.ReplaceAll(FacadeReport, BuildingImageReport.FacadePersistPath));
                if (permitsRan)
                    PatchFacadeJson(FacadeRects);
                Debug.Log("OniExtract: skin and artwork renders -> " + FacadeImageRectStore.ImageDir + " ("
                    + facadesRendered + " skins, " + stagesRendered + " artworks, " + permitsSkipped + " skipped)");
                foreach (var kv in FacadeReport)
                    if (kv.Value.clipped) clipped.Add(kv.Key);
                Debug.Log("OniExtract: building image report -> " + BuildingImageReport.PersistPath + " ("
                    + Report.Count + " entries, " + grown + " re-rendered on a wider canvas, " + clipped.Count + " clipped)");
                if (clipped.Count > 0)
                    Debug.LogWarning("OniExtract: clipped at the canvas edge: " + string.Join(", ", clipped));

                summary = "Building images exported: " + exported + " buildings, "
                    + terrainExported + " terrain features, " + plantExported + " plants, "
                    + facadesRendered + " skins and " + stagesRendered + " artworks rendered"
                    + (notRendered.Count > 0 ? ", " + notRendered.Count + " spawned but not rendered" : "")
                    + (clipped.Count > 0 ? ", " + clipped.Count + " clipped" : "")
                    + ".\n" + OutputDir
                    + (reportWritten ? "" : "\nbuilding_image_report.json could not be written. See Player.log.")
                    + (facadesWritten ? "" : "\nfacade_image_rects.json or facade_image_report.json could not be written. See Player.log.")
                    + (spawnClear ? "" : "\nNo clear spot was found to render in, so some images may show their surroundings. See Player.log.");
            }
            finally
            {
                InGameExport.End(summary);
            }
        }

        // Relative aspect deviation past which a PNG is considered not to be the crop its
        // rect was measured from.
        private const float AspectTolerance = 0.02f;

        // The name of the icon file for a prefab, which is NOT always its tag name: the
        // SaveUIFileName option switches between the tag and the localised proper name, and
        // rects are always keyed by tag. Both export passes resolve the filename through
        // ExportUISprite.GetFormatedUIImageFileName, so go through the prefab to get it and
        // fall back to the tag name when the prefab can't be resolved.
        public static string ResolveIconFileName(string prefabTagName)
        {
            try
            {
                GameObject prefab = Assets.TryGetPrefab(prefabTagName);
                KPrefabID kpid = prefab != null ? prefab.GetComponent<KPrefabID>() : null;
                if (kpid != null) return ExportUISprite.GetFormatedUIImageFileName(kpid);
            }
            catch (Exception)
            {
                // fall through
            }
            return prefabTagName;
        }

        // True when the PNG at pngPath is the render this rect was measured from. The contract
        // says the PNG maps linearly onto the rect, so its pixel aspect must equal w:h; an atlas
        // icon or a missing file fails that. Lets the game-data export tell "my write would
        // destroy a measured render" from "my write would restore a missing icon" without
        // trusting the rect key, which can name a different file than the one being written.
        public static bool PngMatchesRect(string pngPath, UiImageRect rect)
        {
            if (rect.w == 0f || rect.h == 0f) return false;
            if (!TryReadPngSize(pngPath, out int pxW, out int pxH) || pxH == 0) return false;
            float pngAspect = (float)pxW / pxH;
            return Mathf.Abs(pngAspect - rect.w / rect.h) / pngAspect <= AspectTolerance;
        }

        // The rect maps its PNG linearly onto the footprint, so w:h must equal the PNG's pixel
        // aspect. Because w/h are derived from the same crop that produced the PNG, a mismatch
        // means the file on disk is no longer that crop — i.e. something overwrote the render
        // (historically the game-data export's Def.GetUISprite icon, which put an atlas "ui" symbol there
        // instead). Cheap header read, no texture decode. Logged, never fatal.
        private static void VerifyRectsMatchPngs(IDictionary<string, UiImageRect> rects)
        {
            if (rects == null || rects.Count == 0) return;

            int checkedCount = 0, mismatched = 0, absent = 0;
            foreach (var kv in rects)
            {
                string path = Path.Combine(OutputDir, ResolveIconFileName(kv.Key) + ".png");
                if (!TryReadPngSize(path, out int pxW, out int pxH))
                {
                    absent++;
                    continue;
                }
                UiImageRect r = kv.Value;
                if (pxH == 0 || r.h == 0f) continue;
                checkedCount++;

                float pngAspect = (float)pxW / pxH;
                float rectAspect = r.w / r.h;
                float relative = Mathf.Abs(pngAspect - rectAspect) / pngAspect;
                if (relative > 0.02f)
                {
                    mismatched++;
                    Debug.LogWarning(string.Format(
                        "OniExtract: uiImageRect aspect mismatch for {0} — png {1}x{2} ({3:F3}) vs rect ({4:F3}), {5:P0} off",
                        kv.Key, pxW, pxH, pngAspect, rectAspect, relative));
                }
            }
            Debug.Log("OniExtract: uiImageRect aspect check -> " + checkedCount + " checked, "
                + mismatched + " mismatched, " + absent + " png missing.");
        }

        private static readonly byte[] PngHeaderPrefix =
        {
            0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A,
            0, 0, 0, 13, (byte)'I', (byte)'H', (byte)'D', (byte)'R',
        };

        // Reads width/height from a PNG's IHDR chunk (bytes 16..23, big-endian) without
        // decoding the image.
        private static bool TryReadPngSize(string path, out int width, out int height)
        {
            width = 0;
            height = 0;
            try
            {
                if (!File.Exists(path)) return false;
                var header = new byte[24];
                using (var fs = File.OpenRead(path))
                {
                    if (fs.Read(header, 0, 24) < 24) return false;
                }
                // 8-byte signature, then a 13-byte IHDR as the first chunk. Anything else is
                // not a PNG we wrote, so it must not count as a measured render.
                for (int i = 0; i < PngHeaderPrefix.Length; i++)
                    if (header[i] != PngHeaderPrefix[i]) return false;
                width = (header[16] << 24) | (header[17] << 16) | (header[18] << 8) | header[19];
                height = (header[20] << 24) | (header[21] << 16) | (header[22] << 8) | header[23];
                return width > 0 && height > 0;
            }
            catch
            {
                return false;
            }
        }

        // Re-export a single already-posed building from the inspector ("touch-up" path):
        // overwrite its ui_image PNG and refresh its uiImageRect in building.json, so a one-off
        // pose tweak lands in the same output the full sweep produces — no full re-run needed.
        // The crop bbox (and thus the rect) can shift when the pose changes, so the rect is
        // always re-merged, not just the PNG.
        public static void ExportSingle(GameObject posedBuilding)
        {
            if (posedBuilding == null || posedBuilding.IsNullOrDestroyed()) return;
            var rects = new Dictionary<string, UiImageRect>();
            var entry = BuildingImageSnapshotter.RenderAndWrite(posedBuilding, OutputDir, rects);
            if (rects.Count > 0)
                PatchBuildingJsonRects(rects, replaceStore: false);
            if (entry != null)
            {
                // The inspector saves the pose as an override before calling this, and only
                // inspects buildings it can spawn.
                entry.pose = "override";
                entry.render = "spawned";
                BuildingImageReport.Merge(posedBuilding.GetComponent<KPrefabID>().PrefabTag.Name, entry);
            }
        }

        // A stand-in for a building that cannot be spawned for real (rocket modules need a
        // rocket, LaunchPad corrupts an achievement, deprecated content corrupts state, ...):
        // the game's own EffectTemplate — an entity carrying a KBatchedAnimController and
        // nothing else, which FXHelpers.CreateEffect uses for one-off effects — given the
        // building's kanim. With no building logic there is nothing to crash, and the image is
        // all the sweep wants. It is placed exactly as BuildingDef.Create places a building
        // (GameUtil.KInstantiate at the def's scene layer), so the renderer frames it and
        // UiImageRect maps it the same way, and it carries the building's prefab tag so the
        // PNG, the pose override and the rect are all keyed as for a real spawn.
        //
        // What it cannot reproduce is anything the building adds at spawn: meters, child
        // controllers, symbols shown or hidden by OnSpawn. The controller settings below are
        // the ones BuildingLoader puts on BuildingComplete, so the authored art matches.
        // animFiles replaces the building's own kanim (a skin's or an artwork's).
        internal static GameObject CreateArtOnly(BuildingDef def, Vector3 pos, KAnimFile[] animFiles = null)
        {
            var source = def.BuildingComplete.GetComponentInChildren<KBatchedAnimController>(true);
            if (source == null) return null;
            GameObject go = CreateArtStandIn(source, pos, def.SceneLayer, def.PrefabID, def.Tag, animFiles ?? def.AnimFiles);
            if (go == null) return null;
            var kbac = go.GetComponent<KBatchedAnimController>();

            // A spawned building's art is centred on its footprint: BuildingComplete.OnPrefabInit
            // (or Rotatable.OnSpawn, the same value at neutral orientation) gives the controller
            // def.GetVisualizerOffset(), half a cell right for an even width. Neither runs here,
            // and the prefab's own controller does not carry the offset, so copying it left every
            // even-width art-only render half a cell left of its footprint, rect included.
            // Offset's setter re-registers the controller with the batcher, so set it once
            // the controller is live rather than on the inactive clone, and only when there
            // is an offset to set (an odd width has none).
            Vector3 offset = def.GetVisualizerOffset();
            if (offset != Vector3.zero)
                kbac.Offset = offset;
            return go;
        }

        // Renders every building skin (Db.GetBuildingFacades) and artwork (Db.GetArtableStages)
        // to facade_image/{permit id}.png, measuring each into FacadeRects/FacadeReport. A
        // building that spawns for the sweep spawns again here and has the skin applied the way
        // the game does (BuildingFacade.ApplyBuildingFacade) or the artwork set (Artable.SetStage);
        // one rendered art-only gets the skin's or artwork's kanim instead. An artwork is posed in
        // its own anim; a skin is posed as its building is (pose_overrides.json, then
        // ActivePose), since a skin's kanim carries the building's anim names.
        private static IEnumerator RenderPermits(Vector3 spawnPos, List<string> notRendered)
        {
            facadesRendered = stagesRendered = permitsSkipped = 0;
            string dir = FacadeImageRectStore.ImageDir;
            // Drop the previous rects before touching a PNG: if the sweep stops part-way (the colony
            // unloads, a write fails), the game-data export then finds new PNGs with no rects and
            // links nothing, rather than a new PNG with an old rect. Without that, keep the old set.
            permitsRan = false;
            try
            {
                if (File.Exists(FacadeImageRectStore.PersistPath))
                    File.Delete(FacadeImageRectStore.PersistPath);
                permitsRan = true;
            }
            catch (Exception e)
            {
                Debug.LogWarning("OniExtract: could not clear " + FacadeImageRectStore.PersistPath
                    + ", so the previous skin and artwork renders are kept: " + e.Message);
            }
            if (!permitsRan)
                yield break;
            if (Directory.Exists(dir))
                foreach (string stale in Directory.GetFiles(dir, "*.png"))
                    File.Delete(stale);

            var facades = new List<Database.BuildingFacadeResource>(Db.GetBuildingFacades().resources);
            facades.Sort((a, b) => string.CompareOrdinal(a.Id, b.Id));
            foreach (var facade in facades)
            {
                if (facade == null) continue;
                int skippedBefore = permitsSkipped;
                var one = RenderPermit(facade.Id, Assets.GetBuildingDef(facade.PrefabID), facade.AnimFile, null, spawnPos,
                    go =>
                    {
                        var bf = go.GetComponent<BuildingFacade>();
                        if (bf == null) throw new InvalidOperationException("no BuildingFacade");
                        bf.ApplyBuildingFacade(facade);
                    });
                while (one.MoveNext())
                    yield return one.Current;
                if (FacadeRects.ContainsKey(facade.Id)) facadesRendered++;
                else if (permitsSkipped == skippedBefore) notRendered.Add(facade.Id);
            }

            var stages = new List<Database.ArtableStage>(Db.GetArtableStages().resources);
            stages.Sort((a, b) => string.CompareOrdinal(a.id, b.id));
            foreach (var stage in stages)
            {
                if (stage == null) continue;
                int skippedBefore = permitsSkipped;
                var one = RenderPermit(stage.id, Assets.GetBuildingDef(stage.prefabId), stage.animFile, stage.anim, spawnPos,
                    go =>
                    {
                        var artable = go.GetComponent<Artable>();
                        if (artable == null) throw new InvalidOperationException("no Artable");
                        artable.SetStage(stage.id, true);
                    });
                while (one.MoveNext())
                    yield return one.Current;
                if (FacadeRects.ContainsKey(stage.id)) stagesRendered++;
                else if (permitsSkipped == skippedBefore) notRendered.Add(stage.id);
            }
        }

        // One skin or artwork render, written as facade_image/{id}.png. The building is spawned
        // as the sweep spawns it and dressed by `apply`, or drawn art-only with `animFile` as its
        // kanim; a spawn that draws nothing is drawn art-only, as in the sweep. `poseAnim` poses
        // that anim instead of choosing one. A permit for a building that is not loaded, or
        // that has neither a safe spawn nor art, is counted skipped.
        private static IEnumerator RenderPermit(string id, BuildingDef def, string animFile, string poseAnim,
            Vector3 pos, Action<GameObject> apply)
        {
            KAnimFile anim = string.IsNullOrEmpty(animFile) ? null : Assets.GetAnim(animFile);
            if (def == null) { permitsSkipped++; yield break; }
            string dir = FacadeImageRectStore.ImageDir;

            bool spawned = BuildingSpawnFilter.IsRenderable(def);
            GameObject temp = null;
            if (spawned)
            {
                try
                {
                    temp = def.Create(pos, null, new List<Tag> { SimHashes.Unobtanium.CreateTag() }, null, 100f, def.BuildingComplete);
                    if (temp != null) apply(temp);
                }
                catch (Exception e)
                {
                    Debug.LogWarning("OniExtract: could not dress " + def.PrefabID + " as " + id + ": " + e.Message);
                    if (temp != null) Util.KDestroyGameObject(temp);
                    temp = null;
                }
                if (temp != null)
                {
                    temp.AddOrGet<BuildingImageSnapshotter>().StartExport(dir, FacadeRects, def.WidthInCells, def.HeightInCells,
                        FacadeReport, "spawned", outputName: id, anim: poseAnim);
                    while (!temp.IsNullOrDestroyed())
                        yield return null;
                }
                if (FacadeRects.ContainsKey(id))
                    yield break;
            }

            if (anim == null || !BuildingSpawnFilter.HasArt(def)) { permitsSkipped++; yield break; }
            if (spawned)
                Debug.LogWarning("OniExtract: " + id + " drew nothing on a spawned " + def.PrefabID + "; rendering it art-only.");
            temp = CreateArtOnly(def, pos, new[] { anim });
            if (temp == null) { permitsSkipped++; yield break; }
            temp.AddOrGet<BuildingImageSnapshotter>().StartExport(dir, FacadeRects, def.WidthInCells, def.HeightInCells,
                FacadeReport, "artOnly", outputName: id, anim: poseAnim);
            while (!temp.IsNullOrDestroyed())
                yield return null;
        }

        // The EffectTemplate entity described above, carrying `source`'s kanim (or `animFiles`
        // when given) and controller settings, named and tagged as `name`/`tag`, placed at `pos`
        // on `layer`, live. The art-only building above and a tree's branch stand-ins
        // (PlantCanopy) are both made here.
        internal static GameObject CreateArtStandIn(KBatchedAnimController source, Vector3 pos,
            Grid.SceneLayer layer, string name, Tag tag, KAnimFile[] animFiles = null)
        {
            GameObject template = Assets.GetPrefab(EffectConfigs.EffectTemplateId);
            if (source == null || template == null) return null;

            GameObject go = GameUtil.KInstantiate(template, pos, layer);
            go.name = name;
            go.GetComponent<KPrefabID>().PrefabTag = tag;

            var kbac = go.GetComponent<KBatchedAnimController>();
            kbac.AnimFiles = animFiles ?? source.AnimFiles;
            // EffectTemplate draws with the Simple material; buildings use Default.
            kbac.materialType = source.materialType;
            kbac.initialAnim = source.initialAnim;
            kbac.initialMode = KAnim.PlayMode.Paused;
            kbac.fgLayer = source.fgLayer;
            kbac.animScale = source.animScale;
            go.SetActive(true);
            return go;
        }

        // Footprint of a non-building placed entity, in cells. EntityTemplates.ConfigPlacedEntity
        // sets KBoxCollider2D.size = new Vector2f(width, height) with the same width/height the
        // config passes (and that geyser.json exports), so the collider is an exact integer
        // footprint, not an approximation.
        private static bool TryGetFootprint(GameObject go, out int cellW, out int cellH)
        {
            cellW = 0;
            cellH = 0;
            KBoxCollider2D collider = go.GetComponent<KBoxCollider2D>();
            if (collider == null) return false;
            cellW = Mathf.RoundToInt(collider.size.x);
            cellH = Mathf.RoundToInt(collider.size.y);
            return cellW > 0 && cellH > 0;
        }

        // Merge the measured uiImageRect for each rendered building into the building.json
        // the game-data export already wrote. Done as a post-pass (not in ExportBuilding)
        // because the rect can only be measured from a live in-game render, which happens
        // in a separate run from the JSON export. The website reads uiImageRect off each
        // bBuildingDefList entry; buildings we did not render keep the legacy
        // stretch-to-footprint fallback (field omitted).
        //
        // replaceStore: true when `rects` is a full sweep's output and so becomes the whole
        // sidecar; false for a single touch-up, which merges into it.
        private static void PatchBuildingJsonRects(IDictionary<string, UiImageRect> rects, bool replaceStore)
        {
            if (rects == null || rects.Count == 0) return;

            // Persist to the durable sidecar first, so the rects survive the next data
            // export even if the full sweep isn't re-run (the game-data export reads this).
            // The direct building.json patch below keeps the CURRENT export correct
            // without another data export. See docs/archive/UIIMAGERECT_DURABILITY.md.
            if (replaceStore)
                UiImageRectStore.ReplaceAll(rects);
            else
                UiImageRectStore.SaveAll(rects);

            string dbDir = BaseExport.BuildExportPath(
                Util.RootFolder(), "database", DlcManager.IsExpansion1Active());
            string path = Path.Combine(dbDir, "building.json");
            if (!File.Exists(path))
            {
                Debug.LogWarning("OniExtract: building.json not found at " + path +
                    " — run Export Game Data first so uiImageRect can be merged in.");
                return;
            }

            JObject root = JObject.Parse(File.ReadAllText(path));
            JArray list = root["bBuildingDefList"] as JArray;
            if (list == null)
            {
                Debug.LogWarning("OniExtract: building.json has no bBuildingDefList; skipping uiImageRect merge.");
                return;
            }

            int placed = 0, removed = 0;
            foreach (JObject entry in list)
            {
                string name = (string)entry["name"];
                if (name != null && rects.TryGetValue(name, out UiImageRect r))
                {
                    entry["uiImageRect"] = new JObject
                    {
                        ["x"] = Round(r.x),
                        ["y"] = Round(r.y),
                        ["w"] = Round(r.w),
                        ["h"] = Round(r.h),
                    };
                    placed++;
                }
                else if (replaceStore && entry.Remove("uiImageRect"))
                {
                    // A full sweep that produced no rect for this building wrote no PNG for
                    // it either, so a rect left from an earlier sweep describes an image this
                    // run does not vouch for. The sidecar no longer has it; neither may this.
                    removed++;
                }
            }

            File.WriteAllText(path, root.ToString(Formatting.Indented));
            Debug.Log("OniExtract: buildings with uiImageRect placement: " + placed + " / " + list.Count
                + (removed > 0 ? ", " + removed + " stale rects removed" : ""));
        }

        // Puts this sweep's skin and artwork renders into the current building_facades.json and
        // artable_stages.json (`image` + `imageRect`, or neither), as PatchBuildingJsonRects does
        // for building.json, so the export is whole without another game-data run. The durable
        // route is facade_image_rects.json, which the game-data export reads.
        private static void PatchFacadeJson(IDictionary<string, UiImageRect> rects)
        {
            string dbDir = BaseExport.BuildExportPath(Util.RootFolder(), "database", DlcManager.IsExpansion1Active());
            foreach (var file in new[] { new[] { "building_facades.json", "facades" }, new[] { "artable_stages.json", "stages" } })
            {
                string path = Path.Combine(dbDir, file[0]);
                try
                {
                    if (!File.Exists(path))
                    {
                        Debug.LogWarning("OniExtract: " + file[0] + " not found at " + path
                            + "; run Export Game Data so the skin and artwork renders are linked from it.");
                        continue;
                    }
                    JObject root = JObject.Parse(File.ReadAllText(path));
                    if (!(root[file[1]] is JArray list)) continue;
                    int placed = 0;
                    foreach (JObject entry in list.OfType<JObject>())
                    {
                        string id = (string)entry["id"];
                        if (id != null && rects.TryGetValue(id, out UiImageRect r))
                        {
                            entry["image"] = "facade_image/" + id + ".png";
                            entry["imageRect"] = new JObject
                            {
                                ["x"] = Round(r.x),
                                ["y"] = Round(r.y),
                                ["w"] = Round(r.w),
                                ["h"] = Round(r.h),
                            };
                            placed++;
                        }
                        else
                        {
                            entry.Remove("image");
                            entry.Remove("imageRect");
                        }
                    }
                    File.WriteAllText(path, root.ToString(Formatting.Indented));
                    Debug.Log("OniExtract: " + file[0] + " entries with a hi-res render: " + placed + " / " + list.Count);
                }
                catch (Exception e)
                {
                    Debug.LogWarning("OniExtract: could not link renders from " + path + ": " + e.Message);
                }
            }
        }

        // 4 decimals ≈ 0.02 px at 200 px/cell — finer than the render — while keeping the
        // JSON readable. Real numbers, never rounded to whole cells (per the contract).
        private static float Round(float v) => Mathf.Round(v * 10000f) / 10000f;
    }
}
