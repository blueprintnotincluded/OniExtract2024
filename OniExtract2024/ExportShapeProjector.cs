using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json;
using OniExtract2024.utils;
using UnityEngine;
using Path = System.IO.Path;

namespace OniExtract2024
{
    // The Shape Projector mod (Sgt_Imalas): what the website needs to show and edit the shapes a
    // blueprint's SP_PlanShapeProjector stores, read from the loaded mod by reflection so this
    // repo takes no reference to it.
    //   export/database/shape_projector.json   the shapes, origins, defaults and tint symbols
    //   export/shape_projector/{id}.png        the side screen's shape and origin icons
    //   export/shape_projector/cell_fixtures.json  the mod's own CalculateShape results for a
    //                                              fixed matrix of shapes, so the website can
    //                                              prove its port against the real thing
    // Written only when the mod is loaded; otherwise all three are deleted, like any other
    // output of a prefab that is no longer loaded. See docs/EXPORT_SCHEMA.md ("shape_projector.json").
    public class ExportShapeProjector : BaseExport
    {
        public override string ExportFileName { get; set; } = "shape_projector";

        public string prefabId = ShapeProjectorDefaults.PrefabId;
        public string modVersion;
        // RRGGBBAA, as the mod's Blueprints_GetData writes HighlightColor.
        public string defaultHighlightColor;
        // The symbols ShapeProjectorLogic tints with HighlightColor.
        public List<string> tintableSymbols;
        public OutShapeProjectorNewShape newShape = new OutShapeProjectorNewShape();
        public int minWidth = ShapeProjectorDefaults.MinDimension;
        public int minHeight = ShapeProjectorDefaults.MinDimension;
        public List<OutShapeProjectorShape> shapes = new List<OutShapeProjectorShape>();
        public List<OutShapeProjectorOrigin> origins = new List<OutShapeProjectorOrigin>();
        public string fixturesFile = "cell_fixtures.json";
        public int fixtureCount;
        public int fixtureFailures;

        [JsonIgnore] public static string AssetDir => Path.Combine(Util.RootFolder(), "export", "shape_projector");

        private const BindingFlags AnyStatic = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        private const BindingFlags AnyInstance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        private const int MaxLoggedFailures = 5;

        // Writes the three outputs when the mod is loaded, deletes them when it is not.
        public static void Run()
        {
            var export = new ExportShapeProjector();
            Type modAssets = FindModAssets();
            if (modAssets == null)
            {
                export.Prune();
                return;
            }
            if (Directory.Exists(AssetDir))
                Directory.Delete(AssetDir, true);
            Directory.CreateDirectory(AssetDir);
            export.Collect(modAssets);
            export.ExportJsonFile();
            Debug.Log("OniExtract: Shape Projector " + export.modVersion + ": " + export.shapes.Count + " shapes, "
                + export.origins.Count + " origins, " + export.fixtureCount + " cell fixtures, "
                + export.fixtureFailures + " failed.");
        }

        private static Type FindModAssets()
        {
            foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
                if (asm.GetName().Name == ShapeProjectorDefaults.AssemblyName)
                    return asm.GetType(ShapeProjectorDefaults.ModAssetsType);
            return null;
        }

        private void Prune()
        {
            string json = Path.Combine(GetDatabaseLocation(), ExportFileName + ".json");
            bool removed = false;
            if (File.Exists(json))
            {
                File.Delete(json);
                removed = true;
            }
            if (Directory.Exists(AssetDir))
            {
                Directory.Delete(AssetDir, true);
                removed = true;
            }
            if (removed)
                Debug.Log("OniExtract: Shape Projector not loaded; removed its previous output.");
        }

        private void Collect(Type modAssets)
        {
            modVersion = ModVersion(modAssets.Assembly);
            ReadPrefabDefaults(modAssets.Assembly);

            var shapeSprites = SpriteMap(modAssets, "ShapeSymbolMap");
            var originSprites = SpriteMap(modAssets, "OriginSymbolMap");
            List<string> shapeIds = shapeSprites.Keys.ToList();
            if (shapeIds.Count == 0)
                shapeIds = ConstantsNamed(modAssets, "Shape_");
            List<string> originIds = originSprites.Keys.ToList();
            if (originIds.Count == 0)
                originIds = ConstantsNamed(modAssets, "Origin_");
            SortOrigins(modAssets, originIds);

            var results = WriteFixtures(modAssets, shapeIds, originIds);

            foreach (string id in shapeIds)
                shapes.Add(new OutShapeProjectorShape
                {
                    id = id,
                    sprite = WriteSprite(shapeSprites, id),
                    rotationMatters = results.Count == 0 ? (bool?)null : ShapeProjectorFixtures.RotationMatters(id, results),
                });
            foreach (string id in originIds)
                origins.Add(new OutShapeProjectorOrigin { id = id, sprite = WriteSprite(originSprites, id) });
        }

        // The version in the mod's mod_info.yaml, else its assembly version.
        private static string ModVersion(Assembly asm)
        {
            KMod.Manager manager = Global.Instance != null ? Global.Instance.modManager : null;
            if (manager != null)
                foreach (KMod.Mod mod in manager.mods)
                {
                    ICollection<Assembly> dlls = mod.loaded_mod_data != null ? mod.loaded_mod_data.dlls : null;
                    if (dlls != null && dlls.Contains(asm) && mod.packagedModInfo != null
                        && !string.IsNullOrEmpty(mod.packagedModInfo.version))
                        return mod.packagedModInfo.version;
                }
            return asm.GetName().Version.ToString();
        }

        // HighlightColor's initialiser and the Tintables list are on the prefab's component.
        private void ReadPrefabDefaults(Assembly asm)
        {
            try
            {
                Type logic = asm.GetType(ShapeProjectorDefaults.LogicType);
                GameObject prefab = Assets.TryGetPrefab(ShapeProjectorDefaults.PrefabId);
                Component component = logic == null || prefab == null ? null : prefab.GetComponent(logic);
                if (component == null)
                {
                    Debug.LogWarning("OniExtract: Shape Projector: no " + ShapeProjectorDefaults.LogicType + " on "
                        + ShapeProjectorDefaults.PrefabId + "; its default colour and tint symbols are not exported.");
                    return;
                }
                object colour = logic.GetField("HighlightColor", AnyInstance)?.GetValue(component);
                if (colour is Color c)
                    defaultHighlightColor = c.ToHexString();
                if (logic.GetField("Tintables", AnyInstance)?.GetValue(component) is IEnumerable<string> tints)
                    tintableSymbols = tints.ToList();
            }
            catch (Exception e)
            {
                Debug.LogWarning("OniExtract: Shape Projector: could not read the prefab's defaults: " + e.Message);
            }
        }

        private static Dictionary<string, Sprite> SpriteMap(Type modAssets, string field)
        {
            var map = new Dictionary<string, Sprite>();
            if (modAssets.GetField(field, AnyStatic)?.GetValue(null) is IDictionary dict)
                foreach (DictionaryEntry entry in dict)
                    if (entry.Key is string key && entry.Value is Sprite sprite)
                        map[key] = sprite;
            if (map.Count == 0)
                Debug.LogWarning("OniExtract: Shape Projector: ModAssets." + field + " is empty or missing.");
            return map;
        }

        private static List<string> ConstantsNamed(Type modAssets, string prefix)
        {
            return modAssets.GetFields(AnyStatic)
                .Where(f => f.IsLiteral && f.FieldType == typeof(string) && f.Name.StartsWith(prefix, StringComparison.Ordinal))
                .Select(f => (string)f.GetRawConstantValue())
                .ToList();
        }

        // The order the side screen's origin picker shows (ModAssets.OriginIconSort).
        private static void SortOrigins(Type modAssets, List<string> originIds)
        {
            MethodInfo sort = modAssets.GetMethod("OriginIconSort", AnyStatic, null,
                new[] { typeof(string), typeof(string) }, null);
            if (sort == null)
            {
                Debug.LogWarning("OniExtract: Shape Projector: ModAssets.OriginIconSort not found; origins left in load order.");
                return;
            }
            try
            {
                var comparison = (Comparison<string>)Delegate.CreateDelegate(typeof(Comparison<string>), sort);
                originIds.Sort(comparison);
            }
            catch (Exception e)
            {
                Debug.LogWarning("OniExtract: Shape Projector: could not sort origins: " + e.Message);
            }
        }

        private static string WriteSprite(Dictionary<string, Sprite> sprites, string id)
        {
            if (!sprites.TryGetValue(id, out Sprite sprite))
                return null;
            try
            {
                AnimTool.WriteSpriteUntrimmedToFile(sprite, AssetDir, id);
                return id + ".png";
            }
            catch (Exception e)
            {
                Debug.LogWarning("OniExtract: Shape Projector: could not write sprite " + id + ": " + e.Message);
                return null;
            }
        }

        // Calls the mod's own ModAssets.CalculateShape for the fixture matrix and writes the
        // results. Every call is guarded: a mod refactor costs fixtures and a warning, not the
        // export. Returns each plain-matrix case with its formatted offsets.
        private List<KeyValuePair<ShapeFixtureCase, string>> WriteFixtures(Type modAssets,
            List<string> shapeIds, List<string> originIds)
        {
            var results = new List<KeyValuePair<ShapeFixtureCase, string>>();
            MethodInfo calculate = modAssets.GetMethods(AnyStatic).FirstOrDefault(m =>
                m.Name == "CalculateShape" && m.GetParameters().Length == 4
                && m.GetParameters()[0].ParameterType == typeof(int)
                && m.GetParameters()[1].ParameterType == typeof(string)
                && m.GetParameters()[3].ParameterType == typeof(HashSet<int>));
            if (calculate == null)
            {
                Debug.LogWarning("OniExtract: Shape Projector: ModAssets.CalculateShape(int, string, ShapeData, HashSet<int>) not found; no cell fixtures.");
                return results;
            }
            Type shapeData = calculate.GetParameters()[2].ParameterType;
            MethodInfo linkedHeight = modAssets.GetMethod("GetLinkedHeight", AnyStatic, null,
                new[] { shapeData, typeof(int) }, null);

            if (!TryProjectorCell(out int cell, out int originX, out int originY))
                return results;

            var lines = new List<string>();
            int failures = 0;
            foreach (ShapeFixtureCase c in ShapeProjectorFixtures.Matrix(shapeIds, originIds))
            {
                string offsets = Calculate(calculate, shapeData, cell, originX, originY, c, ref failures);
                if (offsets == null)
                    continue;
                results.Add(new KeyValuePair<ShapeFixtureCase, string>(c, offsets));
                lines.Add(ShapeProjectorFixtures.CaseJson(c, offsets));
            }

            if (linkedHeight == null)
                Debug.LogWarning("OniExtract: Shape Projector: ModAssets.GetLinkedHeight(ShapeData, int) not found; no linked-dimensions fixtures.");
            else
                foreach (ShapeFixtureCase template in ShapeProjectorFixtures.LinkedCases(shapeIds, ShapeProjectorDefaults.CentreOriginId))
                {
                    ShapeFixtureCase c;
                    try
                    {
                        object data = NewShapeData(shapeData, template);
                        c = template.WithHeight((int)linkedHeight.Invoke(null, new[] { data, (object)template.Width }));
                    }
                    catch (Exception e)
                    {
                        LogFailure(ref failures, template, e);
                        continue;
                    }
                    string offsets = Calculate(calculate, shapeData, cell, originX, originY, c, ref failures);
                    if (offsets != null)
                        lines.Add(ShapeProjectorFixtures.CaseJson(c, offsets));
                }

            fixtureCount = lines.Count;
            fixtureFailures = failures;
            var header = new[]
            {
                "\"prefabId\": " + ShapeProjectorFixtures.Quote(ShapeProjectorDefaults.PrefabId),
                "\"modVersion\": " + ShapeProjectorFixtures.Quote(modVersion),
                "\"cells\": " + ShapeProjectorFixtures.Quote("[dx, dy] from the projector's cell, y up, sorted by dx then dy"),
                "\"failures\": " + failures,
            };
            File.WriteAllText(Path.Combine(AssetDir, fixturesFile), ShapeProjectorFixtures.FileJson(header, lines));
            return results;
        }

        // The middle of a world big enough that no case reaches an edge the mod clips to: the
        // active one when it is, otherwise the first that is (a rocket interior is too small).
        // With none, no fixtures are written rather than clipped ones passed off as expected cells.
        private static bool TryProjectorCell(out int cell, out int x, out int y)
        {
            cell = Grid.InvalidCell;
            x = y = 0;
            // The widest case is 25 cells, its linked height at most 29.
            const int needed = 64;
            ClusterManager clusters = ClusterManager.Instance;
            WorldContainer world = clusters == null ? null
                : new[] { clusters.activeWorld }.Concat(clusters.WorldContainers)
                    .FirstOrDefault(w => w != null && w.WorldSize.x >= needed && w.WorldSize.y >= needed);
            if (world == null)
            {
                Debug.LogWarning("OniExtract: Shape Projector: no world is " + needed + "x" + needed
                    + " cells or larger; no cell fixtures written.");
                return false;
            }
            x = world.WorldOffset.x + world.WorldSize.x / 2;
            y = world.WorldOffset.y + world.WorldSize.y / 2;
            cell = Grid.XYToCell(x, y);
            return Grid.IsValidCell(cell);
        }

        private static string Calculate(MethodInfo calculate, Type shapeData, int cell, int originX, int originY,
            ShapeFixtureCase c, ref int failures)
        {
            try
            {
                object data = NewShapeData(shapeData, c);
                var cells = new HashSet<int>();
                calculate.Invoke(null, new[] { cell, c.ShapeId, data, cells });
                return ShapeProjectorFixtures.OffsetsJson(cells.Select(result =>
                {
                    Grid.CellToXY(result, out int cx, out int cy);
                    return new[] { cx - originX, cy - originY };
                }));
            }
            catch (Exception e)
            {
                LogFailure(ref failures, c, e);
                return null;
            }
        }

        private static object NewShapeData(Type shapeData, ShapeFixtureCase c)
        {
            object data = Activator.CreateInstance(shapeData, true);
            Set(shapeData, data, "shapeId", c.ShapeId);
            Set(shapeData, data, "originId", c.OriginId);
            Set(shapeData, data, "width", c.Width);
            Set(shapeData, data, "height", c.Height);
            Set(shapeData, data, "rotationState", c.RotationState);
            Set(shapeData, data, "isThicc", c.IsThicc);
            Set(shapeData, data, "linkedDimensions", c.LinkedDimensions);
            Set(shapeData, data, "isActive", true);
            return data;
        }

        private static void Set(Type type, object target, string field, object value)
        {
            FieldInfo f = type.GetField(field, AnyInstance);
            if (f == null)
                throw new MissingFieldException(type.FullName, field);
            f.SetValue(target, value);
        }

        private static void LogFailure(ref int failures, ShapeFixtureCase c, Exception e)
        {
            failures++;
            if (failures <= MaxLoggedFailures)
                Debug.LogWarning("OniExtract: Shape Projector: cell fixture " + c.ShapeId + " " + c.OriginId + " "
                    + c.Width + "x" + c.Height + " r" + c.RotationState + (c.IsThicc ? " thick" : "") + " failed: "
                    + (e.InnerException ?? e).Message);
        }
    }

    public class OutShapeProjectorShape
    {
        public string id;
        // File name in export/shape_projector/; null when the sprite could not be written.
        public string sprite;
        // Whether rotationState changes the cells, measured from the fixtures; null without them.
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public bool? rotationMatters;
    }

    public class OutShapeProjectorOrigin
    {
        public string id;
        public string sprite;
    }

    // A shape added from the side screen (ShapeProjectorLogic.AddNewShape), copied from the
    // mod's source: the values sit in a method body, out of reflection's reach.
    public class OutShapeProjectorNewShape
    {
        public string shapeId = ShapeProjectorDefaults.NewShapeId;
        public string originId = ShapeProjectorDefaults.NewShapeOriginId;
        public int width = ShapeProjectorDefaults.NewShapeWidth;
        public int height = ShapeProjectorDefaults.NewShapeHeight;
        public int rotationState = 0;
        public bool isActive = ShapeProjectorDefaults.NewShapeIsActive;
        public bool isThicc = ShapeProjectorDefaults.NewShapeIsThicc;
        public bool linkedDimensions = ShapeProjectorDefaults.NewShapeLinkedDimensions;
    }
}
