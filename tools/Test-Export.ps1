<#
.SYNOPSIS
Checks an export folder: contract invariants, the documented spot checks, and a
field-by-field comparison against a snapshot of an earlier export.

.DESCRIPTION
An export can only be judged by looking at what the game wrote. This script does the looking
that used to be done by hand after every in-game run.

  1. Snapshot.  -Snapshot copies the current export to a baseline folder. Do this BEFORE the
     in-game run you want to judge, because the game overwrites the export in place.

  2. Invariants and spot checks (always run, on -ExportDir alone):
       - the export-contract invariants from CLAUDE.md (utilities[] present with known types,
         viewMode a game overlay name or null, uiImageRect never null, an icon for every
         building, 16 sprites per connectable, every rect matching its PNG's aspect, the
         utilityIndicators set complete, a category_icons/ PNG for each build-menu category and
         no other, no icon or rect left over from an earlier run);
       - connection_sprite_cells.json: one entry per connectable, its canvas the PNGs' size, and
         the all-connected state (15.png) covering the declared cell. Overhang past the cell is
         listed, not failed;
       - building_image_report.json: the same prefabs as ui_image_rects.json, and no image
         clipped at the canvas edge;
       - plants: every Plant-tagged entity (branch prefabs aside) has a width/height and
         footprintOffset in entities.json, a rendered PNG and a rect, and was a real spawn.
         Ceiling plants, footprints that differ from the collider rounding, and plants left
         in the anim they spawned with are listed;
       - an outlier scan, which fails nothing: images (plants included) much smaller or larger
         than their footprint (outside 0.85-1.6 of it on either axis), images reaching past the box their
         anim's frames cover (child controllers, surroundings), clipped images, and connection
         sprites overhanging their cell. Those a human has accepted are listed in KnownOutliers
         with the reason, apart from new ones;
       - the layer and tag shapes of the replacement fields (docs/EXPORT_SCHEMA.md,
         "Replacement fields");
       - the spot checks listed in docs/WEBSITE_ROCKET_MODULES.md section 5,
         docs/AREA_OF_EFFECT.md "Verification checklist", docs/EXPORT_SCHEMA.md
         "Replacement fields" and "Blueprint settings" (which also prints the carrier count
         of every blueprintDataKeys key), and docs/GAME_INTERNALS.md "Secondary conduit
         ports" and "Radbolt ports".
     A spot check naming a building this export does not contain (no Spaced Out, say) is
     reported as skipped, not failed.

  3. Comparison against the baseline (skipped when there is no baseline):
       - every JSON file, value by value. Arrays of records are matched by their name/id, so
         a building is compared with the same building even if the list order moved. A change
         is reported as a path: building.json /bBuildingDefList[Door]/prioritizable: true -> false
       - every PNG under ui_image, ui_image_facade, connection_sprites and category_icons. Renders are not
         byte-stable from one run to the next, so a PNG that differs in bytes is decoded and
         compared by size, by outline (which pixels are opaque) and by colour. Small
         differences count as the same image; see -OutlineTolerance / -ColourTolerance.

A behaviour-neutral change should report no JSON differences and no changed images.

The exit code is 0 when everything passed and nothing differs, 1 otherwise. The full list of
differences goes to -ReportPath; the console shows the first -MaxDetail lines of each kind.

PowerShell 5.1 has no usable parser for a 2 MB JSON file, so the work is done in C# against
the game's own Newtonsoft.Json.dll, which is why -GameLibs is needed.

.PARAMETER ExportDir
The export folder the game writes. Default: Documents\Klei\OxygenNotIncluded\export

.PARAMETER BaselineDir
Where the snapshot lives. Default: Documents\Klei\OxygenNotIncluded\export-baseline

.PARAMETER Snapshot
Copy ExportDir to BaselineDir and stop. Refuses to replace an existing baseline without -Force.

.PARAMETER AllowPartialExport
A complete export has ui_image_rects.json, building_image_report.json, connection_sprites and
connection_sprite_cells.json, and their absence is a failure. Pass this when checking an export where only Export Game Data has run, to have the
missing pieces reported as skipped instead.

.PARAMETER GameLibs
The game's Managed folder, for Newtonsoft.Json.dll.

.PARAMETER OutlineTolerance
Percentage of an image's pixels that may flip between opaque and transparent before the
image counts as changed. Default 0.5.

.PARAMETER ColourTolerance
Mean per-channel difference (0-255) over the opaque pixels before the image counts as
changed. Default 4.

.EXAMPLE
.\tools\Test-Export.ps1 -Snapshot
# ...run the game, export...
.\tools\Test-Export.ps1
#>
[CmdletBinding()]
param(
    [string]$ExportDir = "$env:USERPROFILE\Documents\Klei\OxygenNotIncluded\export",
    [string]$BaselineDir = "$env:USERPROFILE\Documents\Klei\OxygenNotIncluded\export-baseline",
    [switch]$Snapshot,
    [switch]$Force,
    [switch]$SkipImages,
    [switch]$AllowPartialExport,
    [string]$GameLibs = 'C:\Program Files (x86)\Steam\steamapps\common\OxygenNotIncluded\OxygenNotIncluded_Data\Managed',
    [double]$OutlineTolerance = 0.5,
    [double]$ColourTolerance = 4,
    [int]$MaxDetail = 40,
    [string]$ReportPath = (Join-Path $env:TEMP 'oniextract-export-report.txt')
)

$ErrorActionPreference = 'Stop'

# PowerShell's location and .NET's current directory are separate, and the C# below resolves
# relative paths against the latter. Make every path absolute here so both halves agree.
function Resolve-FullPath([string]$path) {
    $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($path)
}
$ExportDir = Resolve-FullPath $ExportDir
$BaselineDir = Resolve-FullPath $BaselineDir
$ReportPath = Resolve-FullPath $ReportPath
$GameLibs = Resolve-FullPath $GameLibs

# What an export consists of. `images\` and building.pre-mod-merge.json, which older runs left
# in the same folder, are not written by the current mod and are left out.
$exportDirs = @('database', 'ui_image', 'ui_image_facade', 'facade_image', 'connection_sprites', 'category_icons', 'shape_projector')
$exportFiles = @('ui_image_rects.json', 'pose_overrides.json', 'connection_sprite_cells.json', 'building_image_report.json', 'facade_image_rects.json', 'facade_image_report.json', 'shape_projector\cell_fixtures.json')
$imageDirs = @('ui_image', 'ui_image_facade', 'facade_image', 'connection_sprites', 'category_icons', 'shape_projector')

if (-not (Test-Path (Join-Path $ExportDir 'database\building.json'))) {
    throw "No database\building.json under $ExportDir -- wrong -ExportDir, or Export Game Data has not been run."
}

# --- snapshot -------------------------------------------------------------------------
if ($Snapshot) {
    if ((Test-Path $BaselineDir) -and -not $Force) {
        throw "$BaselineDir already exists. Pass -Force to replace it, or -BaselineDir to keep both."
    }
    New-Item -ItemType Directory -Force $BaselineDir | Out-Null
    # A re-snapshot with -Force must end up holding exactly what the export holds: a piece
    # the export no longer has is removed from the baseline too, or the next comparison
    # would report it as "removed" from an export that never had it. Only these named
    # pieces are touched; anything else in the baseline folder is left alone.
    foreach ($d in $exportDirs) {
        $src = Join-Path $ExportDir $d
        $dst = Join-Path $BaselineDir $d
        if (-not (Test-Path $src)) {
            if (Test-Path $dst) { Remove-Item $dst -Recurse -Force }
            continue
        }
        # /MIR drops files the export no longer has.
        robocopy $src $dst /MIR /NFL /NDL /NJH /NJS /NP | Out-Null
        if ($LASTEXITCODE -ge 8) { throw "robocopy failed for $d (exit $LASTEXITCODE)" }
    }
    foreach ($f in $exportFiles) {
        $src = Join-Path $ExportDir $f
        $dst = Join-Path $BaselineDir $f
        if (Test-Path $src) { Copy-Item $src $dst -Force }
        elseif (Test-Path $dst) { Remove-Item $dst -Force }
    }
    $count = (Get-ChildItem $BaselineDir -Recurse -File | Measure-Object).Count
    Write-Host "Snapshot of $ExportDir -> $BaselineDir ($count files)."
    exit 0
}

# --- the C# half ----------------------------------------------------------------------
$newtonsoft = Join-Path $GameLibs 'Newtonsoft.Json.dll'
if (-not (Test-Path $newtonsoft)) { throw "Newtonsoft.Json.dll not found in $GameLibs -- pass -GameLibs." }
Add-Type -Path $newtonsoft
Add-Type -AssemblyName System.Drawing

# Written for the C# 5 compiler that Windows PowerShell 5.1 ships: no string interpolation,
# no ?. operator, no out-variable declarations.
$source = @'
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

public class OniCheck
{
    public string Group;
    public string Name;
    public string Status;   // PASS, FAIL or SKIP
    public string Detail;
}

public static class OniExportCheck
{
    // ---- loading ----

    public static JToken Load(string path)
    {
        using (var sr = new StreamReader(path, Encoding.UTF8))
        using (var jr = new JsonTextReader(sr))
        {
            // Keep strings that look like dates as strings, so they compare as written.
            jr.DateParseHandling = DateParseHandling.None;
            return JToken.Load(jr);
        }
    }

    static string Short(JToken t)
    {
        if (t == null) return "<absent>";
        string s = t.ToString(Formatting.None);
        return s.Length <= 90 ? s : s.Substring(0, 87) + "...";
    }

    // ---- JSON comparison ----

    public static List<string> Diff(JToken a, JToken b)
    {
        var o = new List<string>();
        Walk("", a, b, o);
        return o;
    }

    static void Walk(string path, JToken a, JToken b, List<string> o)
    {
        if (JToken.DeepEquals(a, b)) return;

        if (a.Type == JTokenType.Object && b.Type == JTokenType.Object)
        {
            var oa = (JObject)a;
            var ob = (JObject)b;
            foreach (var p in oa.Properties())
            {
                var q = ob.Property(p.Name);
                if (q == null) o.Add(path + "/" + p.Name + ": removed (was " + Short(p.Value) + ")");
                else Walk(path + "/" + p.Name, p.Value, q.Value, o);
            }
            foreach (var p in ob.Properties())
                if (oa.Property(p.Name) == null)
                    o.Add(path + "/" + p.Name + ": added (" + Short(p.Value) + ")");
            return;
        }

        if (a.Type == JTokenType.Array && b.Type == JTokenType.Array)
        {
            WalkArray(path, (JArray)a, (JArray)b, o);
            return;
        }

        o.Add(path + ": " + Short(a) + " -> " + Short(b));
    }

    // Property names that identify a record within an array, in order of preference.
    static readonly string[] KeyCandidates = { "name", "id", "Id", "prefabId", "Key", "tag" };

    static Dictionary<string, JToken> IndexBy(JArray arr, string key)
    {
        var map = new Dictionary<string, JToken>(StringComparer.Ordinal);
        foreach (var t in arr)
        {
            var obj = t as JObject;
            if (obj == null) return null;
            var v = obj[key] as JValue;
            if (v == null || v.Type != JTokenType.String) return null;
            string k = (string)v;
            if (map.ContainsKey(k)) return null;   // not unique, so not a key
            map[k] = t;
        }
        return map;
    }

    static bool AllPrimitive(JArray arr)
    {
        foreach (var t in arr) if (t is JContainer) return false;
        return true;
    }

    static void WalkArray(string path, JArray a, JArray b, List<string> o)
    {
        // Records: match by identity, so a reordered or lengthened list still compares each
        // record with its own counterpart.
        foreach (string key in KeyCandidates)
        {
            if (a.Count == 0 || b.Count == 0) break;
            var ma = IndexBy(a, key);
            var mb = ma == null ? null : IndexBy(b, key);
            if (ma == null || mb == null) continue;

            foreach (var kv in ma)
            {
                JToken other;
                if (!mb.TryGetValue(kv.Key, out other)) o.Add(path + "[" + kv.Key + "]: removed");
                else Walk(path + "[" + kv.Key + "]", kv.Value, other, o);
            }
            foreach (var kv in mb)
                if (!ma.ContainsKey(kv.Key)) o.Add(path + "[" + kv.Key + "]: added");

            var orderA = ma.Keys.Where(k => mb.ContainsKey(k)).ToList();
            var orderB = mb.Keys.Where(k => ma.ContainsKey(k)).ToList();
            if (!orderA.SequenceEqual(orderB)) o.Add(path + ": same records, different order");
            return;
        }

        // Plain values: tell a reshuffle apart from a real change.
        if (AllPrimitive(a) && AllPrimitive(b))
        {
            var sa = a.Select(t => t.ToString(Formatting.None)).ToList();
            var sb = b.Select(t => t.ToString(Formatting.None)).ToList();
            var onlyA = new List<string>(sa);
            var onlyB = new List<string>();
            foreach (string s in sb) { if (!onlyA.Remove(s)) onlyB.Add(s); }
            if (onlyA.Count == 0 && onlyB.Count == 0)
            {
                o.Add(path + ": same items, different order");
                return;
            }
            string msg = path + ":";
            if (onlyA.Count > 0) msg += " removed [" + Clip(string.Join(", ", onlyA)) + "]";
            if (onlyB.Count > 0) msg += " added [" + Clip(string.Join(", ", onlyB)) + "]";
            o.Add(msg);
            return;
        }

        if (a.Count != b.Count) o.Add(path + ": length " + a.Count + " -> " + b.Count);
        int n = Math.Min(a.Count, b.Count);
        for (int i = 0; i < n; i++) Walk(path + "[" + i + "]", a[i], b[i], o);
    }

    static string Clip(string s) { return s.Length <= 160 ? s : s.Substring(0, 157) + "..."; }

    // ---- image comparison ----

    static int[] Pixels(Bitmap bmp)
    {
        var rect = new Rectangle(0, 0, bmp.Width, bmp.Height);
        var data = bmp.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            var px = new int[bmp.Width * bmp.Height];
            // Stride is exactly 4 * Width for 32bpp, so the rows are contiguous.
            Marshal.Copy(data.Scan0, px, 0, px.Length);
            return px;
        }
        finally { bmp.UnlockBits(data); }
    }

    // "identical"  - same bytes
    // "equivalent" - different bytes, same size, outline and colour within tolerance
    // anything else describes the difference
    public static string ComparePng(string pathA, string pathB, double outlineTolPct, double colourTol)
    {
        byte[] ba = File.ReadAllBytes(pathA);
        byte[] bb = File.ReadAllBytes(pathB);
        if (ba.Length == bb.Length)
        {
            bool same = true;
            for (int i = 0; i < ba.Length; i++) if (ba[i] != bb[i]) { same = false; break; }
            if (same) return "identical";
        }

        using (var msA = new MemoryStream(ba))
        using (var msB = new MemoryStream(bb))
        using (var A = new Bitmap(msA))
        using (var B = new Bitmap(msB))
        {
            if (A.Width != B.Width || A.Height != B.Height)
                return "size " + A.Width + "x" + A.Height + " -> " + B.Width + "x" + B.Height;

            int[] xa = Pixels(A);
            int[] xb = Pixels(B);
            long outline = 0, opaque = 0, colour = 0;
            for (int i = 0; i < xa.Length; i++)
            {
                int pa = xa[i], pb = xb[i];
                bool oa = ((pa >> 24) & 255) > 16;
                bool ob = ((pb >> 24) & 255) > 16;
                if (oa != ob) { outline++; continue; }
                if (!oa) continue;
                opaque++;
                colour += Math.Abs(((pa >> 16) & 255) - ((pb >> 16) & 255))
                        + Math.Abs(((pa >> 8) & 255) - ((pb >> 8) & 255))
                        + Math.Abs((pa & 255) - (pb & 255));
            }
            double outlinePct = xa.Length == 0 ? 0 : 100.0 * outline / xa.Length;
            double meanColour = opaque == 0 ? 0 : colour / (3.0 * opaque);
            if (outlinePct <= outlineTolPct && meanColour <= colourTol) return "equivalent";
            return string.Format("pixels: {0:F2}% of the outline moved, mean colour difference {1:F1}/255",
                outlinePct, meanColour);
        }
    }

    // The opaque bounding box of a PNG, in pixels with y down, using the mod's own crop
    // threshold (alpha > 0.03, i.e. 8 or more out of 255). False when nothing is opaque.
    public static bool OpaqueBox(string path, out int minX, out int minY, out int maxX, out int maxY)
    {
        minX = minY = int.MaxValue; maxX = maxY = -1;
        using (var bmp = new Bitmap(path))
        {
            int[] px = Pixels(bmp);
            int w = bmp.Width;
            for (int i = 0; i < px.Length; i++)
            {
                if (((px[i] >> 24) & 255) < 8) continue;
                int x = i % w, y = i / w;
                if (x < minX) minX = x;
                if (x > maxX) maxX = x;
                if (y < minY) minY = y;
                if (y > maxY) maxY = y;
            }
        }
        return maxX >= 0;
    }

    public static bool PngSize(string path, out int w, out int h)
    {
        w = 0; h = 0;
        if (!File.Exists(path)) return false;
        var head = new byte[24];
        using (var fs = File.OpenRead(path)) { if (fs.Read(head, 0, 24) < 24) return false; }
        if (head[1] != (byte)'P' || head[2] != (byte)'N' || head[3] != (byte)'G') return false;
        w = (head[16] << 24) | (head[17] << 16) | (head[18] << 8) | head[19];
        h = (head[20] << 24) | (head[21] << 16) | (head[22] << 8) | head[23];
        return w > 0 && h > 0;
    }

    // ---- invariants and spot checks ----

    static readonly HashSet<string> ConnectionTypes = new HashSet<string> {
        "PowerInput", "PowerOutput", "GasInput", "GasOutput", "LiquidInput", "LiquidOutput",
        "SolidInput", "SolidOutput", "LogicInput", "LogicOutput", "LogicRibbonInput",
        "LogicRibbonOutput", "LogicReset", "HighEnergyParticleInput", "HighEnergyParticleOutput" };

    // The directions a HighEnergyParticleOutput port can carry (the game's EightDirection).
    static readonly string[] RadboltDirections = {
        "Up", "UpLeft", "Left", "DownLeft", "Down", "DownRight", "Right", "UpRight" };

    static readonly HashSet<string> ViewModes = new HashSet<string> {
        "Power", "GasConduit", "LiquidConduit", "SolidConveyor", "Logic", "Oxygen", "Decor",
        "Light", "Temperature", "Rooms", "Radiation", "Disease", "Crop" };

    // Optional per-building keys documented as "omitted when they do not apply": present
    // means a real value, so null (or false, for the flags) is a contract break.
    static readonly string[] OmittedNotNull = {
        "uiImageRect", "mod", "modTitle", "areasOfEffect", "attachPoints", "attachableTo",
        "rocketModulePerformance", "moduleBuildConditions", "valve", "limitValve",
        "userControlledCapacity", "door", "tileLayer", "replacementLayer",
        "replacementCandidateLayers", "replacementTags", "runtimeTags" };
    static readonly string[] OmittedNotFalse = { "isRocketModule", "userNameable", "prioritizable" };

    // The port-indicator sprites utilities[] entries are drawn with (OutUtilityPort.cs). The
    // website looks each up by this exact file name and fails its import when one is missing.
    static readonly string[] Indicators = {
        "input", "output", "electrical_disconnected", "logicInput", "logicOutput", "logicResetUpdate",
        "logic_ribbon_all_in", "logic_ribbon_all_out" };

    static readonly string[] RocketKeys = {
        "isRocketModule", "attachPoints", "attachableTo", "rocketModulePerformance", "moduleBuildConditions" };
    static readonly string[] SettingsKeys = {
        "valve", "limitValve", "userControlledCapacity", "door", "userNameable", "prioritizable" };
    static readonly string[] ReplacementKeys = {
        "tileLayer", "replacementLayer", "replacementCandidateLayers", "replacementTags", "runtimeTags" };

    class Run
    {
        public List<OniCheck> Out = new List<OniCheck>();
        public Dictionary<string, JObject> ByName = new Dictionary<string, JObject>(StringComparer.Ordinal);
        // Plant-tagged entities from entities.json, branch prefabs left out, by prefab id.
        public Dictionary<string, JObject> Plants = new Dictionary<string, JObject>(StringComparer.Ordinal);
        public Dictionary<string, string> SpriteOverhang = new Dictionary<string, string>(StringComparer.Ordinal);
        public JObject Report;
        public JObject Rects;

        public void Add(string group, string name, bool ok, string detail)
        {
            Out.Add(new OniCheck { Group = group, Name = name, Status = ok ? "PASS" : "FAIL", Detail = ok ? "" : detail });
        }

        // A piece of the export that one of the in-game tools writes. The website needs it,
        // so its absence fails unless the caller said this export is knowingly partial.
        public void Missing(string name, string detail, bool allowPartial)
        {
            Out.Add(new OniCheck { Group = "invariant", Name = name, Status = allowPartial ? "SKIP" : "FAIL",
                Detail = allowPartial ? detail : detail + " (pass -AllowPartialExport if that is expected)" });
        }

        // Runs a spot check against one named building, or records a skip when this
        // export does not contain it.
        public void On(string group, string building, string what, Func<JObject, string> test)
        {
            JObject b;
            string name = building + ": " + what;
            if (!ByName.TryGetValue(building, out b))
            {
                Out.Add(new OniCheck { Group = group, Name = name, Status = "SKIP", Detail = "not in this export" });
                return;
            }
            // A spot check reads fields by cast; a missing or mistyped one is a failed
            // check, not a reason to stop checking everything else.
            string problem;
            try { problem = test(b); }
            catch (Exception e) { problem = "entry is malformed: " + e.Message; }
            Add(group, name, problem == null, problem);
        }
    }

    static string Sample(List<string> names)
    {
        return names.Count + " (" + string.Join(", ", names.Take(8)) + (names.Count > 8 ? ", ..." : "") + ")";
    }

    static bool Has(JObject b, string key) { return b.Property(key) != null; }

    static bool IsNull(JToken t) { return t == null || t.Type == JTokenType.Null; }

    static string AnyOf(JObject b, string[] keys)
    {
        var present = keys.Where(k => Has(b, k)).ToList();
        return present.Count == 0 ? null : "has " + string.Join(", ", present);
    }

    static bool Near(double a, double b) { return Math.Abs(a - b) < 1e-6; }

    // Compares a building's gas, liquid and solid ports with the expected set, each written
    // "GasInput(-1,0)" with a trailing * when isSecondary. Other port types are not looked at.
    static string ConduitPortsAre(JObject b, params string[] expected)
    {
        var actual = new List<string>();
        foreach (var u in (b["utilities"] as JArray ?? new JArray()).OfType<JObject>())
        {
            string type = (string)u["type"];
            if (!type.StartsWith("Gas") && !type.StartsWith("Liquid") && !type.StartsWith("Solid")) continue;
            actual.Add(type + "(" + (int)(double)u["offset"]["x"] + "," + (int)(double)u["offset"]["y"] + ")"
                + (IsTrue(u["isSecondary"]) ? "*" : ""));
        }
        actual.Sort(StringComparer.Ordinal);
        var want = expected.OrderBy(s => s, StringComparer.Ordinal).ToList();
        return actual.SequenceEqual(want) ? null
            : "conduit ports are [" + string.Join(" ", actual) + "], expected [" + string.Join(" ", want) + "]";
    }

    // Compares a building's radbolt ports with the expected set, each written
    // "HighEnergyParticleOutput(0,1)". A trailing ">" expects some direction, ">Left" that one,
    // and neither expects none.
    static string RadboltPortsAre(JObject b, params string[] expected)
    {
        var actual = new List<string>();
        foreach (var u in (b["utilities"] as JArray ?? new JArray()).OfType<JObject>())
        {
            string type = (string)u["type"];
            if (!type.StartsWith("HighEnergyParticle")) continue;
            string at = type + "(" + (int)(double)u["offset"]["x"] + "," + (int)(double)u["offset"]["y"] + ")";
            string direction = Str(u["direction"]);
            string any = at + ">";
            actual.Add(direction == null ? at : expected.Contains(any) ? any : any + direction);
        }
        actual.Sort(StringComparer.Ordinal);
        var want = expected.OrderBy(s => s, StringComparer.Ordinal).ToList();
        return actual.SequenceEqual(want) ? null
            : "radbolt ports are [" + string.Join(" ", actual) + "], expected [" + string.Join(" ", want) + "]";
    }

    static bool ContainsString(JToken arr, string value)
    {
        var a = arr as JArray;
        return a != null && a.Any(t => t.Type == JTokenType.String && (string)t == value);
    }

    static JObject Area(JObject b, string kind)
    {
        var areas = b["areasOfEffect"] as JArray;
        if (areas == null) return null;
        return areas.OfType<JObject>().FirstOrDefault(a => (string)a["kind"] == kind);
    }

    static string AreaIs(JObject b, string kind, string shape, int cells, double ox, double oy)
    {
        var a = Area(b, kind);
        if (a == null) return "no areasOfEffect entry of kind " + kind;
        var c = a["cells"] as JArray;
        int n = c == null ? 0 : c.Count;
        if ((string)a["shape"] != shape) return "shape is " + Short(a["shape"]) + ", expected " + shape;
        if (n != cells) return n + " cells, expected " + cells;
        if (!Near((double)a["origin"]["x"], ox) || !Near((double)a["origin"]["y"], oy))
            return "origin is " + Short(a["origin"]) + ", expected (" + ox + "," + oy + ")";
        return null;
    }

    // Two {x, y, w, h} rects equal to within the sidecar's 4-decimal rounding. Compared as numbers
    // rather than with JToken.DeepEquals, which tells 2 from 2.0.
    static bool SameRect(JToken a, JToken b)
    {
        foreach (string k in new[] { "x", "y", "w", "h" })
        {
            double u, v;
            if (!Number(a, k, out u) || !Number(b, k, out v) || Math.Abs(u - v) > 0.0001) return false;
        }
        return true;
    }

    static bool Number(JToken parent, string key, out double value)
    {
        value = 0;
        var obj = parent as JObject;
        var v = obj == null ? null : obj[key];
        if (v == null || (v.Type != JTokenType.Float && v.Type != JTokenType.Integer)) return false;
        value = (double)v;
        return true;
    }

    static bool IsTrue(JToken t) { return t != null && t.Type == JTokenType.Boolean && (bool)t; }

    static string Str(JToken t) { return t != null && t.Type == JTokenType.String ? (string)t : null; }

    // The ObjectLayer name a layer int stands for. Null when it is not an index into the root
    // objectLayerNames, or is the game's "unset" (NumLayers, the last name), which a
    // per-building field must omit rather than emit.
    static string LayerName(JArray names, JToken v)
    {
        if (names == null || v == null || v.Type != JTokenType.Integer) return null;
        // As a long: an int cast throws on a value past Int32, and this runs in the invariant
        // loop, where an exception would end the whole check instead of failing one building.
        long i = (long)v;
        return i >= 0 && i < names.Count - 1 ? Str(names[(int)i]) : null;
    }

    static string LayerIs(JArray names, JObject b, string key, string expected)
    {
        string name = LayerName(names, b[key]);
        return name == expected ? null : key + " is " + Short(b[key]) + " (" + (name ?? "no such layer") + "), expected " + expected;
    }

    static string ListIs(JObject b, string key, Func<JToken, string> name, params string[] expected)
    {
        var a = b[key] as JArray;
        return a != null && a.Select(name).SequenceEqual(expected) ? null
            : key + " is " + Short(b[key]) + ", expected " + string.Join(", ", expected);
    }

    static string Absent(JObject b, string key) { return Has(b, key) ? "has " + key + " " + Short(b[key]) : null; }

    static bool HasTag(JObject b, string tag)
    {
        var a = b["tags"] as JArray;
        return a != null && a.OfType<JObject>().Any(t => Str(t["Name"]) == tag);
    }

    static bool RectMatchesPng(JToken rect, string png, out string detail)
    {
        detail = null;
        int w, h;
        if (!PngSize(png, out w, out h)) { detail = "no PNG"; return false; }
        double rw, rh;
        if (!Number(rect, "w", out rw) || !Number(rect, "h", out rh)) { detail = "rect has no numeric w/h"; return false; }
        if (rw <= 0 || rh <= 0) { detail = "empty rect"; return false; }
        double pngAspect = (double)w / h;
        double off = Math.Abs(pngAspect - rw / rh) / pngAspect;
        if (off > 0.02) { detail = string.Format("png {0}x{1} vs rect {2}x{3}, {4:P0} off", w, h, rw, rh, off); return false; }
        return true;
    }

    // Anti-aliasing softens the cell edge by a pixel or so on either side.
    const int CellTolerancePx = 2;
    // Wires and pipes draw a few pixels of outline past the cell; only overhang beyond this
    // share of the cell is worth a human's look.
    const double OverhangFraction = 0.1;

    // connection_sprite_cells.json declares where the cell sits on each connectable's PNGs; the
    // website scales and anchors the sprites from it. Its canvas must be the PNGs' size, and the
    // all-connected state (15.png) must cover the whole cell, because every edge of that state
    // joins a neighbour. Art past the cell is overhang: allowed, and reported, because that is
    // what used to break the website's measuring (the transit tube's corner fillets).
    static void CheckSpriteCells(Run r, string exportDir, string[] dirs, bool allowPartial)
    {
        string path = Path.Combine(exportDir, "connection_sprite_cells.json");
        if (!File.Exists(path))
        {
            r.Missing("connection_sprite_cells.json is present", "absent: written by the connection-sprite tool since 2026-10", allowPartial);
            return;
        }
        var cells = (JObject)Load(path);
        var unmatched = new List<string>();
        var badSize = new List<string>();
        var uncovered = new List<string>();
        var overhang = new List<string>();
        var names = new HashSet<string>(dirs.Select(d => Path.GetFileName(d)), StringComparer.Ordinal);
        foreach (var p in cells.Properties())
            if (!names.Contains(p.Name)) unmatched.Add(p.Name + " (no directory)");
        foreach (string d in dirs)
        {
            string id = Path.GetFileName(d);
            var c = cells[id] as JObject;
            if (c == null) { unmatched.Add(id + " (no entry)"); continue; }
            double cw, ch, x, y, w, h;
            if (!Number(c["canvas"], "w", out cw) || !Number(c["canvas"], "h", out ch)
                || !Number(c["cell"], "x", out x) || !Number(c["cell"], "y", out y)
                || !Number(c["cell"], "w", out w) || !Number(c["cell"], "h", out h) || w <= 0 || h <= 0)
            {
                badSize.Add(id + " (malformed entry)");
                continue;
            }
            for (int i = 0; i < 16; i++)
            {
                int pw, ph;
                if (PngSize(Path.Combine(d, i + ".png"), out pw, out ph) && (pw != (int)cw || ph != (int)ch))
                {
                    badSize.Add(id + " (" + i + ".png " + pw + "x" + ph + ", declared " + cw + "x" + ch + ")");
                    break;
                }
            }
            string all = Path.Combine(d, "15.png");
            int minX, minY, maxX, maxY;
            if (!File.Exists(all)) continue;
            if (!OpaqueBox(all, out minX, out minY, out maxX, out maxY)) { uncovered.Add(id + " (15.png is empty)"); continue; }
            string box = (maxX - minX + 1) + "x" + (maxY - minY + 1) + " at (" + minX + "," + minY + ")";
            string cell = w + "x" + h + " at (" + x + "," + y + ")";
            if (minX > x + CellTolerancePx || minY > y + CellTolerancePx
                || maxX + 1 < x + w - CellTolerancePx || maxY + 1 < y + h - CellTolerancePx)
                uncovered.Add(id + " (15.png opaque " + box + ", cell " + cell + ")");
            else if (minX < x - w * OverhangFraction || minY < y - h * OverhangFraction
                || maxX + 1 > x + w * (1 + OverhangFraction) || maxY + 1 > y + h * (1 + OverhangFraction))
            {
                overhang.Add(id + " (" + box + " around the " + cell + " cell)");
                r.SpriteOverhang[id] = "connection sprite 15.png is " + box + " around a " + cell + " cell";
            }
        }
        r.Add("invariant", "connection_sprite_cells.json has an entry for exactly the connection_sprites directories", unmatched.Count == 0, Sample(unmatched));
        r.Add("invariant", "every connectable's PNGs are the canvas size connection_sprite_cells.json declares", badSize.Count == 0, Sample(badSize));
        r.Add("invariant", "every connectable's 15.png covers its declared cell", uncovered.Count == 0, Sample(uncovered));
        r.Out.Add(new OniCheck { Group = "info", Name = "connectables whose 15.png overhangs the cell", Status = "PASS", Detail = Sample(overhang) });
    }

    // Plants: the website draws every Plant-tagged entity on the canvas the way it draws
    // geysers, from ui_image/<id>.png placed by its ui_image_rects.json entry over the
    // footprint the entity's width/height/footprintOffset declare (docs/EXPORT_SCHEMA.md,
    // "Plant footprint"). The game-data export writes the footprint; the building-image tool
    // renders the image and measures the rect against the same box. Branch prefabs
    // (PlantBranch-tagged) are not drawn: the trees that carry them are rendered whole.
    static void CheckPlants(Run r, string exportDir, string uiDir)
    {
        string path = Path.Combine(exportDir, "database", "entities.json");
        if (!File.Exists(path))
        {
            r.Add("invariant", "database/entities.json is present", false, "missing");
            return;
        }
        var list = ((JObject)Load(path))["entities"] as JArray;
        if (list == null)
        {
            r.Add("invariant", "entities.json has an entities list", false, "missing");
            return;
        }
        foreach (var e in list.OfType<JObject>())
        {
            var k = e["kPrefabID"] as JObject;
            string name = Str(e["name"]);
            if (name == null || k == null || !HasTag(k, "Plant") || HasTag(k, "PlantBranch")) continue;
            r.Plants[name] = e;
        }

        var noFootprint = new List<string>();
        var noRect = new List<string>();
        var noImage = new List<string>();
        var notSpawned = new List<string>();
        var hanging = new List<string>();
        var differs = new List<string>();
        var defaultPose = new List<string>();
        foreach (var kv in r.Plants)
        {
            JObject e = kv.Value;
            double w, h, ox, oy;
            var offset = e["footprintOffset"] as JObject;
            if (!Number(e, "width", out w) || !Number(e, "height", out h) || w < 1 || h < 1
                || offset == null || !Number(offset, "x", out ox) || !Number(offset, "y", out oy))
            {
                noFootprint.Add(kv.Key);
            }
            else
            {
                if (oy < 0) hanging.Add(kv.Key + " (" + w + "x" + h + " from (" + ox + "," + oy + "))");
                var collider = e["kBoxCollider2D"] as JObject;
                double cw, ch;
                if (collider != null && Number(collider, "x", out cw) && Number(collider, "y", out ch)
                    && (Math.Round(cw) != w || Math.Round(ch) != h))
                    differs.Add(kv.Key + " (" + w + "x" + h + ", collider " + Math.Round(cw) + "x" + Math.Round(ch) + ")");
            }

            if (r.Rects != null && r.Rects[kv.Key] == null) noRect.Add(kv.Key);
            if (!File.Exists(Path.Combine(uiDir, kv.Key + ".png"))) noImage.Add(kv.Key);
            if (r.Report != null)
            {
                var entry = r.Report[kv.Key] as JObject;
                if (entry == null) notSpawned.Add(kv.Key + " (no report entry)");
                else
                {
                    if (Str(entry["render"]) != "spawned") notSpawned.Add(kv.Key + " (" + (Str(entry["render"]) ?? "<none>") + ")");
                    if (Str(entry["pose"]) == "default") defaultPose.Add(kv.Key + " (" + (Str(entry["anim"]) ?? "no anim") + ")");
                }
            }
        }
        r.Add("invariant", "every plant has an integer width/height and a footprintOffset", noFootprint.Count == 0, Sample(noFootprint));
        r.Add("invariant", "every plant has ui_image/<name>.png", noImage.Count == 0, Sample(noImage));
        if (r.Rects != null)
            r.Add("invariant", "every plant has a ui_image_rects.json entry", noRect.Count == 0, Sample(noRect));
        if (r.Report != null)
            r.Add("invariant", "every rendered plant is a real spawn", notSpawned.Count == 0, Sample(notSpawned));
        else
            r.Out.Add(new OniCheck { Group = "invariant", Name = "every rendered plant is a real spawn", Status = "SKIP", Detail = "no building_image_report.json to read" });
        r.Out.Add(new OniCheck { Group = "info", Name = "plants", Status = "PASS", Detail = r.Plants.Count.ToString() });
        r.Out.Add(new OniCheck { Group = "info", Name = "plants hanging below their cell", Status = "PASS", Detail = Sample(hanging) });
        r.Out.Add(new OniCheck { Group = "info", Name = "plants whose footprint differs from the collider rounding", Status = "PASS", Detail = Sample(differs) });
        r.Out.Add(new OniCheck { Group = "info", Name = "plants posed in the anim they spawned with (no grown anim found)", Status = "PASS", Detail = Sample(defaultPose) });
    }

    // building_image_report.json says how the building-image sweep made each image. The sweep
    // writes it and ui_image_rects.json from the same renders, so they cover the same prefabs.
    // An image whose art reached the canvas edge was cut off, and its rect describes the cut
    // rather than the building.
    static void CheckImageReport(Run r, string exportDir, JObject rects, bool allowPartial)
    {
        string path = Path.Combine(exportDir, "building_image_report.json");
        if (!File.Exists(path))
        {
            r.Missing("building_image_report.json is present", "absent: written by the building-image tool since 2026-10", allowPartial);
            return;
        }
        var report = (JObject)Load(path);
        r.Report = report;
        var unmatched = new List<string>();
        foreach (var p in rects.Properties())
            if (report[p.Name] == null) unmatched.Add(p.Name + " (no report entry)");
        foreach (var p in report.Properties())
            if (rects[p.Name] == null) unmatched.Add(p.Name + " (no rect)");
        var clipped = new List<string>();
        var grown = new List<string>();
        var noExtent = new List<string>();
        int artOnly = 0;
        foreach (var p in report.Properties())
        {
            var e = p.Value as JObject;
            if (e == null) continue;
            if (IsTrue(e["clipped"])) clipped.Add(p.Name + " (" + Short(e["clippedEdges"]) + " of " + Short(e["canvasPx"]) + ")");
            if (e["canvasGrownEdges"] != null) grown.Add(p.Name + " " + Short(e["canvasGrownEdges"]));
            if (e["animBBoxCells"] == null) noExtent.Add(p.Name + " (" + (Str(e["anim"]) ?? "no anim") + ")");
            if (Str(e["render"]) == "artOnly") artOnly++;
        }
        r.Add("invariant", "building_image_report.json and ui_image_rects.json cover the same prefabs", unmatched.Count == 0, Sample(unmatched));
        r.Add("invariant", "no building image is clipped at the canvas edge", clipped.Count == 0, Sample(clipped));
        r.Out.Add(new OniCheck { Group = "info", Name = "building images rendered art-only", Status = "PASS", Detail = artOnly.ToString() });
        r.Out.Add(new OniCheck { Group = "info", Name = "building images re-rendered on a wider canvas", Status = "PASS", Detail = Sample(grown) });
        r.Out.Add(new OniCheck { Group = "info", Name = "building images whose anim has no measurable extent", Status = "PASS", Detail = Sample(noExtent) });
    }

    // ---- outliers ----

    // Buildings that show up in the outlier scan for a reason a human has looked at and
    // accepted, with that reason. They are still listed, apart from the new ones, so a change
    // to one of them is not lost.
    // Reviewed against the 2026-10-18 export (four in-game runs), image by image.
    const string SmallArt = "the art is smaller than its footprint";
    const string BigArt = "the art reaches past its footprint, as in game";
    const string Bridge = "a bridge: thin art across its span";
    const string JointPlate = "a joint plate: 1x1 in building.json, art spans the wall it crosses";
    const string Deprecated = "deprecated, art-only, narrower than its footprint";
    static readonly Dictionary<string, string> KnownOutliers = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        { "AirBorneCritterCondo", SmallArt },
        { "BatteryMedium", "0.12 cells of its charge meter (hidden on the root, drawn by the meter child) fall outside the measured box; the image is right" },
        { "BottleEmptierConduitLiquid", SmallArt },
        { "CeilingLight", SmallArt },
        { "CreatureAirTrap", BigArt },
        { "CreatureGroundTrap", "working_loop pose; the trap is lower than its footprint" },
        { "CreatureTrap", Deprecated },
        { "CrownMoulding", "decor moulding: a strip wider than its cell" },
        { "FirePole", BigArt },
        { "FishFeeder", "hangs below its footprint, as in game" },
        { "GasConduitOverflow", Deprecated },
        { "GasConduitPreferentialFlow", Deprecated },
        { "LiquidConduitOverflow", Deprecated },
        { "LiquidConduitPreferentialFlow", Deprecated },
        { "GravitasBathroomStall", "Gravitas prop, art-only" },
        { "GravitasPedestal", SmallArt },
        { "HotTub", SmallArt },
        { "HydrogenGenerator", SmallArt },
        { "ItemPedestal", SmallArt },
        { "Juicer", SmallArt },
        { "LiquidConduitBridge", Bridge },
        { "LogicWireBridge", Bridge },
        { "SolidConduitBridge", Bridge },
        { "WireRubberBridge", Bridge },
        { "WireBridgeHighWattage", JointPlate },
        { "WireRefinedBridgeHighWattage", JointPlate },
        { "TravelTubeWallBridge", JointPlate },
        { "LiquidCooledFan", "deprecated, art-only: its water jug is the meter placeholder, hidden as in game" },
        { "LogicLightSensor", BigArt },
        { "LogicPowerRelay", SmallArt },
        { "LogicSwitch", SmallArt },
        { "MissileLauncher", SmallArt },
        { "MonumentMiddle", "the monument's middle is wider than its footprint; clipped before 2026-10-18" },
        { "NoseconeHarvest", "rocket module, art-only" },
        { "ObjectDispenser", BigArt },
        { "Outhouse", SmallArt },
        { "OxyliteRefinery", SmallArt },
        { "Oxysconce", SmallArt },
        { "RadiationLight", "its only active anim draws the light cone" },
        { "RationBox", SmallArt },
        { "ReefGenerator", SmallArt },
        { "Shelf", SmallArt },
        { "SolidLogicValve", BigArt },
        { "SolidTransferArm", "the sweeper's reach is a child controller" },
        { "SpaceHeater", SmallArt },
        { "SpecialCargoBayCluster", "partial art: art-only shows the window strip only; needs a pose override" },
        { "StaterpillarGenerator", "partial art: the building is the egg; the critter is not part of it" },
        { "StaterpillarGasConnector", "partial art: the building is the egg; the critter is not part of it" },
        { "StaterpillarLiquidConnector", "partial art: the building is the egg; the critter is not part of it" },
        { "TravelTube", "corner fillets past the cell; connection_sprite_cells.json declares the cell" },
        { "UnderwaterVentDrill", "idle pose: the drill hangs above the bottom of its footprint" },
        { "WallToilet", "wall-mounted: the bowl stands out of the wall" },
        { "WaterCooler", SmallArt },
        // Judged from the 2026-11-29 U60 run.
        { "Trampoline", "the flagpoles and the round bed reach past its 2x4 footprint, as in game" },
        { "NC_NaturalPlanter", "Natural Construction: the trellis stands above the planter, as in game" },
        { "NC_NaturalPlanterWide", "Natural Construction: the trellis stands above the planter, as in game" },
        // Plants, judged from the 2026-11-07 runs: wild art is drawn as the game draws it.
        { "BlueGrass", BigArt },
        { "CritterTrapPlant", "idle_open pose: the open trap spreads wide and flat, as in game" },
        { "Dinofern", BigArt },
        { "FilterPlant", SmallArt },
        { "GardenDecorPlant", SmallArt },
        { "GasGrass", BigArt },
        { "SaltySticksPlant", SmallArt },
        { "SeaLettuce", SmallArt },
        { "SpaceTree", "trunk and five bare branches (fill frame 0, flower meters hidden) inside the 3x3 canopy box" },
        { "VineMother", BigArt },
    };

    // An image this much smaller or larger than its footprint, on either axis, is worth a look:
    // partial art (a bare egg for StaterpillarGenerator), effects (a light cone on a 1x1 lamp).
    const double FillMin = 0.85, FillMax = 1.6;
    // Slack when comparing an image's rect with the box its anim's frames cover: the box comes
    // from symbol boxes in kanim pixels at 0.005 cells each, and anti-aliasing adds a fringe.
    const double ExtentToleranceCells = 0.05;

    // A short list of images and sprites whose geometry is unusual, for a human to eyeball
    // instead of 500 images. Nothing here fails the run.
    static void Outliers(Run r)
    {
        var found = new SortedDictionary<string, List<string>>(StringComparer.Ordinal);
        Action<string, string> add = (name, why) =>
        {
            List<string> reasons;
            if (!found.TryGetValue(name, out reasons)) found[name] = reasons = new List<string>();
            reasons.Add(why);
        };

        foreach (var kv in r.ByName)
        {
            // A wire or pipe's icon is its inventory sprite; the website draws the building
            // from its connection sprites, checked below.
            if (IsTrue(kv.Value["isUtility"])) continue;
            var rect = kv.Value["uiImageRect"] as JObject;
            double w, h, cw, ch;
            if (rect == null || !Number(rect, "w", out w) || !Number(rect, "h", out h)) continue;
            if (!Number(kv.Value, "widthInCells", out cw) || !Number(kv.Value, "heightInCells", out ch) || cw <= 0 || ch <= 0) continue;
            double fx = w / cw, fy = h / ch;
            if (fx < FillMin || fx > FillMax || fy < FillMin || fy > FillMax)
                add(kv.Key, string.Format("image is {0:F2} x {1:F2} cells on a {2}x{3} footprint", w, h, cw, ch));
        }

        // Plants likewise, against the footprint entities.json declares.
        foreach (var kv in r.Plants)
        {
            var rect = r.Rects == null ? null : r.Rects[kv.Key] as JObject;
            double w, h, cw, ch;
            if (rect == null || !Number(rect, "w", out w) || !Number(rect, "h", out h)) continue;
            if (!Number(kv.Value, "width", out cw) || !Number(kv.Value, "height", out ch) || cw <= 0 || ch <= 0) continue;
            double fx = w / cw, fy = h / ch;
            if (fx < FillMin || fx > FillMax || fy < FillMin || fy > FillMax)
                add(kv.Key, string.Format("image is {0:F2} x {1:F2} cells on a {2}x{3} footprint", w, h, cw, ch));
        }

        if (r.Report != null)
        {
            foreach (var p in r.Report.Properties())
            {
                var e = p.Value as JObject;
                if (e == null) continue;
                if (IsTrue(e["clipped"])) add(p.Name, "clipped at the canvas edge " + Short(e["clippedEdges"]));
                var box = e["animBBoxCells"] as JObject;
                var rect = r.Rects == null ? null : r.Rects[p.Name] as JObject;
                double bx, by, bw, bh, x, y, w, h;
                if (box == null || rect == null
                    || !Number(box, "x", out bx) || !Number(box, "y", out by) || !Number(box, "w", out bw) || !Number(box, "h", out bh)
                    || !Number(rect, "x", out x) || !Number(rect, "y", out y) || !Number(rect, "w", out w) || !Number(rect, "h", out h))
                    continue;
                double t = ExtentToleranceCells;
                if (x < bx - t || y < by - t || x + w > bx + bw + t || y + h > by + bh + t)
                    add(p.Name, string.Format("image ({0:F2},{1:F2} {2:F2}x{3:F2}) reaches past the frame box of {4} ({5:F2},{6:F2} {7:F2}x{8:F2})",
                        x, y, w, h, Str(e["anim"]) ?? "its anim", bx, by, bw, bh));
            }
        }

        foreach (var kv in r.SpriteOverhang) add(kv.Key, kv.Value);

        foreach (var kv in found)
        {
            string known;
            bool isKnown = KnownOutliers.TryGetValue(kv.Key, out known);
            r.Out.Add(new OniCheck { Group = "outlier", Name = kv.Key, Status = isKnown ? "KNOWN" : "NEW",
                Detail = string.Join("; ", kv.Value) + (isKnown ? " -- known: " + known : "") });
        }
    }

    public static List<OniCheck> Check(string exportDir, bool allowPartial)
    {
        var r = new Run();
        var root = (JObject)Load(Path.Combine(exportDir, "database", "building.json"));
        var list = root["bBuildingDefList"] as JArray;
        r.Add("invariant", "building.json has a bBuildingDefList", list != null && list.Count > 0, "missing or empty");
        if (list == null) return r.Out;

        var duplicates = new List<string>();
        foreach (var t in list.OfType<JObject>())
        {
            string name = (string)t["name"];
            if (name == null || r.ByName.ContainsKey(name)) duplicates.Add(name ?? "<no name>");
            else r.ByName[name] = t;
        }
        r.Add("invariant", "building names are present and unique", duplicates.Count == 0, Sample(duplicates));

        string uiDir = Path.Combine(exportDir, "ui_image");
        var badUtilities = new List<string>();
        var badTypes = new List<string>();
        var badDirections = new List<string>();
        bool radboltPorts = false;
        var badViewMode = new List<string>();
        var nullKeys = new List<string>();
        var falseKeys = new List<string>();
        var noIcon = new List<string>();
        var badRect = new List<string>();
        var badReplaceable = new List<string>();
        var badLayers = new List<string>();
        var badTagLists = new List<string>();
        int withRect = 0, withPorts = 0, modded = 0, replacers = 0;

        var layerNames = root["objectLayerNames"] as JArray;
        r.Add("invariant", "building.json has objectLayerNames ending in NumLayers",
            layerNames != null && layerNames.Count > 1 && Str(layerNames[layerNames.Count - 1]) == "NumLayers",
            layerNames == null ? "missing" : "is " + Short(layerNames));

        foreach (var kv in r.ByName)
        {
            JObject b = kv.Value;
            var utilities = b["utilities"] as JArray;
            if (utilities == null) badUtilities.Add(kv.Key);
            else
            {
                if (utilities.Count > 0) withPorts++;
                foreach (var u in utilities)
                {
                    var port = u as JObject;
                    string type = port == null || port["type"] == null ? null : port["type"].ToString();
                    if (type == null || !ConnectionTypes.Contains(type) || port["offset"] == null)
                    {
                        badTypes.Add(kv.Key + ":" + (type ?? "<none>"));
                        break;
                    }
                    if (type.StartsWith("HighEnergyParticle")) radboltPorts = true;
                    // direction belongs to radbolt outputs only, and is omitted, not null.
                    if (Has(port, "direction")
                        && (type != "HighEnergyParticleOutput" || !RadboltDirections.Contains(Str(port["direction"]))))
                        badDirections.Add(kv.Key + ":" + type + " " + Short(port["direction"]));
                }
            }

            if (!Has(b, "viewMode")) badViewMode.Add(kv.Key + ":<absent>");
            else if (!IsNull(b["viewMode"])
                && (b["viewMode"].Type != JTokenType.String || !ViewModes.Contains((string)b["viewMode"])))
                badViewMode.Add(kv.Key + ":" + Short(b["viewMode"]));

            foreach (string k in OmittedNotNull)
                if (Has(b, k) && IsNull(b[k])) nullKeys.Add(kv.Key + "." + k);
            foreach (string k in OmittedNotFalse)
                if (Has(b, k) && (b[k].Type != JTokenType.Boolean || !(bool)b[k])) falseKeys.Add(kv.Key + "." + k);

            if (!Has(b, "replaceable") || b["replaceable"].Type != JTokenType.Boolean) badReplaceable.Add(kv.Key);
            if (Has(b, "replacementLayer")) replacers++;
            if (layerNames != null)
            {
                var layers = new List<JToken> { b["objectLayer"] };
                if (Has(b, "tileLayer")) layers.Add(b["tileLayer"]);
                if (Has(b, "replacementLayer")) layers.Add(b["replacementLayer"]);
                if (Has(b, "replacementCandidateLayers"))
                {
                    var candidates = b["replacementCandidateLayers"] as JArray;
                    if (candidates == null) layers.Add(null);
                    else layers.AddRange(candidates);
                }
                if (layers.Any(l => LayerName(layerNames, l) == null)) badLayers.Add(kv.Key);
            }
            foreach (string k in new[] { "replacementTags", "runtimeTags" })
            {
                if (!Has(b, k)) continue;
                var names = b[k] as JArray;
                if (names == null || names.Any(t => Str(t) == null) || (k == "runtimeTags" && names.Count == 0))
                    badTagLists.Add(kv.Key + "." + k);
            }

            string png = Path.Combine(uiDir, kv.Key + ".png");
            if (!File.Exists(png)) noIcon.Add(kv.Key);

            if (Has(b, "mod")) modded++;
            if (Has(b, "uiImageRect") && !IsNull(b["uiImageRect"]))
            {
                withRect++;
                string why;
                if (File.Exists(png) && !RectMatchesPng(b["uiImageRect"], png, out why)) badRect.Add(kv.Key + " (" + why + ")");
            }
        }

        r.Add("invariant", "every building has a utilities[] array", badUtilities.Count == 0, Sample(badUtilities));
        r.Add("invariant", "every utilities[] entry has an offset and a known ConnectionType name", badTypes.Count == 0, Sample(badTypes));
        r.Add("invariant", "utilities[].direction is only on HighEnergyParticleOutput ports and names an EightDirection", badDirections.Count == 0, Sample(badDirections));
        r.Add("invariant", "viewMode is a game overlay name or null (never a hash, never absent)", badViewMode.Count == 0, Sample(badViewMode));
        r.Add("invariant", "optional keys are omitted, never null", nullKeys.Count == 0, Sample(nullKeys));
        r.Add("invariant", "optional flags are omitted, never false", falseKeys.Count == 0, Sample(falseKeys));
        r.Add("invariant", "every building has a boolean replaceable", badReplaceable.Count == 0, Sample(badReplaceable));
        r.Add("invariant", "every layer int names an ObjectLayer other than NumLayers", badLayers.Count == 0, Sample(badLayers));
        r.Add("invariant", "replacementTags and runtimeTags are arrays of tag names", badTagLists.Count == 0, Sample(badTagLists));
        r.Add("invariant", "every building has ui_image/<name>.png", noIcon.Count == 0, Sample(noIcon));
        r.Add("invariant", "every uiImageRect matches its PNG's aspect within 2%", badRect.Count == 0, Sample(badRect));

        // The indicator set is declared in building.json so the website can read it rather
        // than assert it; the eight names are the contract and each needs its PNG.
        var indicators = root["utilityIndicators"] as JArray;
        var indicatorNames = new List<string>();
        if (indicators != null)
            foreach (var t in indicators) { string s = Str(t); if (s != null) indicatorNames.Add(s); }
        var missingIndicators = new List<string>();
        foreach (string n in Indicators)
            if (!indicatorNames.Contains(n) || !File.Exists(Path.Combine(uiDir, n + ".png"))) missingIndicators.Add(n);
        r.Add("invariant", "utilityIndicators names the 8 indicator sprites and each has ui_image/<name>.png",
            indicators != null && missingIndicators.Count == 0, indicators == null ? "missing" : Sample(missingIndicators));
        // Radbolt ports are drawn with nine more: one input icon and an arrow per direction.
        // Required once any building has such a port.
        if (radboltPorts)
        {
            var missingRadbolt = new List<string>();
            var radboltIcons = new List<string> { "input" };
            radboltIcons.AddRange(RadboltDirections.Select(d => d.ToLowerInvariant()));
            foreach (string suffix in radboltIcons)
            {
                string n = "legend_high_energy_particles_" + suffix;
                if (!indicatorNames.Contains(n) || !File.Exists(Path.Combine(uiDir, n + ".png"))) missingRadbolt.Add(n);
            }
            r.Add("invariant", "utilityIndicators names the 9 radbolt port sprites and each has ui_image/<name>.png",
                missingRadbolt.Count == 0, Sample(missingRadbolt));
        }

        // Path 1 writes the sprite each build-menu tab shows, named by its categoryIcon, into
        // category_icons/, clearing the folder first: one PNG per category, and nothing else.
        var categories = root["buildMenuCategories"] as JArray;
        var iconNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var missingCategoryIcons = new List<string>();
        string categoryDir = Path.Combine(exportDir, "category_icons");
        if (categories != null)
            foreach (var c in categories)
            {
                string n = Str(c["categoryIcon"]);
                if (n == null) { missingCategoryIcons.Add(Str(c["categoryName"]) + " (no categoryIcon)"); continue; }
                iconNames.Add(n);
                if (!File.Exists(Path.Combine(categoryDir, n + ".png"))) missingCategoryIcons.Add(n);
            }
        var extraCategoryIcons = new List<string>();
        if (Directory.Exists(categoryDir))
            foreach (string f in Directory.GetFiles(categoryDir, "*.png"))
                if (!iconNames.Contains(Path.GetFileNameWithoutExtension(f))) extraCategoryIcons.Add(Path.GetFileName(f));
        r.Add("invariant", "every buildMenuCategories[].categoryIcon has category_icons/<categoryIcon>.png",
            categories != null && missingCategoryIcons.Count == 0, categories == null ? "missing" : Sample(missingCategoryIcons));
        r.Add("invariant", "category_icons/ holds no PNG that no build-menu category names",
            extraCategoryIcons.Count == 0, Sample(extraCategoryIcons));

        // Each run prunes ui_image/ and ui_image_rects.json to the prefabs loaded at the time,
        // so a PNG or a rect that no current prefab accounts for was left by an earlier run
        // with a different mod set, and would reach the website as current. uiSpriteInfos
        // keys every prefab that has an icon, buildings and terrain features included.
        HashSet<string> known = null;
        string spriteInfoPath = Path.Combine(exportDir, "database", "uiSpriteInfo.json");
        if (File.Exists(spriteInfoPath))
        {
            known = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string n in r.ByName.Keys) known.Add(n);
            foreach (string n in Indicators) known.Add(n);
            foreach (string n in indicatorNames) known.Add(n);
            var infos = ((JObject)Load(spriteInfoPath))["uiSpriteInfos"] as JObject;
            if (infos != null) foreach (var p in infos.Properties()) known.Add(p.Name);
            var orphanIcons = new List<string>();
            if (Directory.Exists(uiDir))
                foreach (string f in Directory.GetFiles(uiDir, "*.png"))
                {
                    string n = Path.GetFileNameWithoutExtension(f);
                    if (!known.Contains(n)) orphanIcons.Add(n);
                }
            r.Add("invariant", "every ui_image PNG is a building, a uiSpriteInfos prefab or a utility indicator", orphanIcons.Count == 0, Sample(orphanIcons));
        }

        // The sidecar: buildings must agree with building.json, and every entry (terrain
        // features included) must describe the PNG that is actually on disk.
        string sidecarPath = Path.Combine(exportDir, "ui_image_rects.json");
        if (File.Exists(sidecarPath))
        {
            var sidecar = (JObject)Load(sidecarPath);
            var disagree = new List<string>();
            var sidecarBad = new List<string>();
            var orphanRects = new List<string>();
            foreach (var p in sidecar.Properties())
            {
                JObject b;
                if (r.ByName.TryGetValue(p.Name, out b))
                {
                    if (!Has(b, "uiImageRect") || !JToken.DeepEquals(b["uiImageRect"], p.Value)) disagree.Add(p.Name);
                }
                string why;
                if (!RectMatchesPng(p.Value, Path.Combine(uiDir, p.Name + ".png"), out why)) sidecarBad.Add(p.Name + " (" + why + ")");
                if (known != null && !known.Contains(p.Name)) orphanRects.Add(p.Name);
            }
            r.Add("invariant", "ui_image_rects.json agrees with building.json for every building in both", disagree.Count == 0, Sample(disagree));
            r.Add("invariant", "every ui_image_rects.json entry matches its PNG's aspect within 2%", sidecarBad.Count == 0, Sample(sidecarBad));
            if (known != null)
                r.Add("invariant", "every ui_image_rects.json entry is a building or a uiSpriteInfos prefab", orphanRects.Count == 0, Sample(orphanRects));
            r.Out.Add(new OniCheck { Group = "info", Name = "ui_image_rects.json entries", Status = "PASS", Detail = sidecar.Count.ToString() });
            r.Rects = sidecar;
            CheckImageReport(r, exportDir, sidecar, allowPartial);
        }
        else
        {
            r.Missing("ui_image_rects.json is present", "absent: the building-image tool has not run on this export", allowPartial);
        }

        // Connection sprites: a directory is the website's signal that a building is a
        // connectable, and it expects all 16 states inside.
        string spriteRoot = Path.Combine(exportDir, "connection_sprites");
        if (Directory.Exists(spriteRoot))
        {
            var incomplete = new List<string>();
            var notConnectable = new List<string>();
            var dirs = Directory.GetDirectories(spriteRoot);
            foreach (string d in dirs)
            {
                string id = Path.GetFileName(d);
                for (int i = 0; i < 16; i++)
                    if (!File.Exists(Path.Combine(d, i + ".png"))) { incomplete.Add(id); break; }
                JObject b;
                if (!r.ByName.TryGetValue(id, out b)) notConnectable.Add(id + " (no building)");
                else if (!IsTrue(b["isUtility"]) && !IsTrue(b["isKAnimTile"])) notConnectable.Add(id);
            }
            r.Add("invariant", "every connection_sprites directory has 0.png .. 15.png", incomplete.Count == 0, Sample(incomplete));
            r.Add("invariant", "every connection_sprites directory is a tile or utility building", notConnectable.Count == 0, Sample(notConnectable));
            r.Out.Add(new OniCheck { Group = "info", Name = "connection_sprites directories", Status = "PASS", Detail = dirs.Length.ToString() });
            CheckSpriteCells(r, exportDir, dirs, allowPartial);
        }
        else
        {
            r.Missing("connection_sprites is present", "absent: the connection-sprite tool has not run on this export", allowPartial);
        }

        CheckPlants(r, exportDir, uiDir);
        Outliers(r);

        r.Out.Add(new OniCheck { Group = "info", Name = "buildings", Status = "PASS", Detail = r.ByName.Count.ToString() });
        r.Out.Add(new OniCheck { Group = "info", Name = "buildings with ports", Status = "PASS", Detail = withPorts.ToString() });
        r.Out.Add(new OniCheck { Group = "info", Name = "buildings with uiImageRect", Status = "PASS", Detail = withRect.ToString() });
        r.Out.Add(new OniCheck { Group = "info", Name = "modded buildings", Status = "PASS", Detail = modded.ToString() });
        r.Out.Add(new OniCheck { Group = "info", Name = "buildings with a replacementLayer", Status = "PASS", Detail = replacers.ToString() });

        // ---- docs/WEBSITE_ROCKET_MODULES.md section 5 ----
        const string R = "rocket/settings";
        var menu = root["rocketModuleMenu"] as JArray;
        if (menu == null || menu.Count == 0)
        {
            r.Out.Add(new OniCheck { Group = R, Name = "rocketModuleMenu", Status = "SKIP", Detail = "empty: no Spaced Out rocket modules in this export" });
        }
        else
        {
            var ids = menu.Select(t => t.ToString()).ToList();
            bool startOk = ids.Count >= 3 && ids[0] == "CO2Engine" && ids[1] == "SugarEngine" && ids[2] == "SteamEngineCluster";
            bool endOk = ids.Count >= 2 && ids[ids.Count - 2] == "ArtifactCargoBay" && ids[ids.Count - 1] == "ScannerModule";
            r.Add(R, "rocketModuleMenu starts CO2Engine, SugarEngine, SteamEngineCluster and ends ArtifactCargoBay, ScannerModule",
                startOk && endOk, "is " + Clip(string.Join(", ", ids)));
            var wrong = new List<string>();
            foreach (string id in ids)
            {
                JObject b;
                if (!r.ByName.TryGetValue(id, out b)) { wrong.Add(id + " (no entry)"); continue; }
                bool module = IsTrue(b["isRocketModule"]);
                bool hidden = Has(b, "showInBuildMenu") && b["showInBuildMenu"].Type == JTokenType.Boolean && !(bool)b["showInBuildMenu"];
                if (!module || !hidden) wrong.Add(id);
            }
            r.Add(R, "every rocketModuleMenu id is an entry with isRocketModule true and showInBuildMenu false", wrong.Count == 0, Sample(wrong));
        }

        r.On(R, "LaunchPad", "attachPoints is one Rocket point at (0,2), no attachableTo", b =>
        {
            var pts = b["attachPoints"] as JArray;
            if (pts == null || pts.Count != 1) return "attachPoints is " + Short(b["attachPoints"]);
            if (!Near((double)pts[0]["offset"]["x"], 0) || !Near((double)pts[0]["offset"]["y"], 2) || (string)pts[0]["tag"] != "Rocket")
                return "attachPoints is " + Short(pts);
            return Has(b, "attachableTo") ? "has attachableTo " + Short(b["attachableTo"]) : null;
        });
        r.On(R, "KeroseneEngineCluster", "attachableTo Rocket, point at (0,5), enginePower > 0, EngineOnBottom", b =>
        {
            if ((string)b["attachableTo"] != "Rocket") return "attachableTo is " + Short(b["attachableTo"]);
            var pts = b["attachPoints"] as JArray;
            if (pts == null || pts.Count == 0 || !Near((double)pts[0]["offset"]["x"], 0) || !Near((double)pts[0]["offset"]["y"], 5))
                return "attachPoints is " + Short(b["attachPoints"]);
            var perf = b["rocketModulePerformance"];
            if (perf == null || (double)perf["enginePower"] <= 0) return "rocketModulePerformance is " + Short(perf);
            return ContainsString(b["moduleBuildConditions"], "EngineOnBottom") ? null : "moduleBuildConditions is " + Short(b["moduleBuildConditions"]);
        });
        r.On(R, "NoseconeBasic", "attachableTo Rocket, no attachPoints, TopOnly", b =>
        {
            if ((string)b["attachableTo"] != "Rocket") return "attachableTo is " + Short(b["attachableTo"]);
            if (Has(b, "attachPoints")) return "has attachPoints " + Short(b["attachPoints"]);
            return ContainsString(b["moduleBuildConditions"], "TopOnly") ? null : "moduleBuildConditions is " + Short(b["moduleBuildConditions"]);
        });
        r.On(R, "ManualGenerator", "no rocketry keys, showInBuildMenu true", b =>
        {
            string any = AnyOf(b, RocketKeys);
            if (any != null) return any;
            return Has(b, "showInBuildMenu") && (bool)b["showInBuildMenu"] ? null : "showInBuildMenu is " + Short(b["showInBuildMenu"]);
        });
        r.On(R, "LiquidValve", "valve is {conduitType: Liquid, maxFlow: 10}", b =>
        {
            var v = b["valve"];
            return v != null && (string)v["conduitType"] == "Liquid" && Near((double)v["maxFlow"], 10) ? null : "valve is " + Short(v);
        });
        r.On(R, "LiquidLimitValve", "limitValve.maxLimitKg present", b =>
        {
            var v = b["limitValve"];
            return v != null && !IsNull(v["maxLimitKg"]) ? null : "limitValve is " + Short(v);
        });
        r.On(R, "StorageLocker", "capacity range matches storage, source StorageLocker, userNameable, prioritizable", b =>
        {
            var c = b["userControlledCapacity"];
            var s = b["storage"];
            if (c == null || s == null) return "userControlledCapacity " + Short(c) + ", storage " + Short(s);
            if (!Near((double)c["maxCapacity"], (double)s["capacityKg"])) return "maxCapacity " + Short(c["maxCapacity"]) + " vs storage.capacityKg " + Short(s["capacityKg"]);
            if ((string)c["source"] != "StorageLocker") return "source is " + Short(c["source"]);
            if (!Has(b, "userNameable")) return "no userNameable";
            return Has(b, "prioritizable") ? null : "no prioritizable";
        });
        r.On(R, "StorageTile", "userControlledCapacity.source is StorageTile.Def", b =>
        {
            var c = b["userControlledCapacity"];
            return c != null && (string)c["source"] == "StorageTile.Def" ? null : "userControlledCapacity is " + Short(c);
        });
        r.On(R, "Door", "door.doorType Internal, prioritizable", b =>
        {
            var d = b["door"];
            if (d == null || (string)d["doorType"] != "Internal") return "door is " + Short(d);
            return Has(b, "prioritizable") ? null : "no prioritizable";
        });
        r.On(R, "Wire", "no settings keys", b => AnyOf(b, SettingsKeys));
        r.On(R, "Tile", "no settings keys", b => AnyOf(b, SettingsKeys));
        r.On(R, "GasLogicValve", "no valve", b => Has(b, "valve") ? "has valve " + Short(b["valve"]) : null);

        // ---- docs/GAME_INTERNALS.md "Secondary conduit ports" ----
        // Ports declared through ISecondaryInput / ISecondaryOutput. The first six buildings
        // exported no conduit ports at all until the interfaces were read directly.
        const string C = "conduit ports";
        r.On(C, "HabitatModuleSmall", "gas and liquid in on the left, out on the right", b =>
            ConduitPortsAre(b, "GasInput(-1,0)", "GasOutput(1,0)", "LiquidInput(-1,1)", "LiquidOutput(1,1)"));
        r.On(C, "HabitatModuleMedium", "gas and liquid in on the left, out on the right", b =>
            ConduitPortsAre(b, "GasInput(-2,0)", "GasOutput(2,0)", "LiquidInput(-2,3)", "LiquidOutput(2,3)"));
        r.On(C, "RocketInteriorGasInputPort", "one gas input", b => ConduitPortsAre(b, "GasInput(0,0)"));
        r.On(C, "RocketInteriorGasOutputPort", "one gas output", b => ConduitPortsAre(b, "GasOutput(0,0)"));
        r.On(C, "RocketInteriorLiquidInputPort", "one liquid input", b => ConduitPortsAre(b, "LiquidInput(0,0)"));
        r.On(C, "RocketInteriorLiquidOutputPort", "one liquid output", b => ConduitPortsAre(b, "LiquidOutput(0,0)"));
        r.On(C, "WarpConduitSender", "gas, liquid and solid inputs", b =>
            ConduitPortsAre(b, "GasInput(0,1)", "LiquidInput(1,1)", "SolidInput(2,1)"));
        r.On(C, "WarpConduitReceiver", "gas, liquid and solid outputs, none secondary", b =>
            ConduitPortsAre(b, "GasOutput(-1,1)", "LiquidOutput(0,1)", "SolidOutput(1,1)"));
        r.On(C, "RailGun", "solid, liquid and gas inputs", b =>
            ConduitPortsAre(b, "SolidInput(-1,0)", "LiquidInput(0,0)", "GasInput(1,0)"));
        r.On(C, "RailGunPayloadOpener", "solid, liquid and gas outputs", b =>
            ConduitPortsAre(b, "SolidOutput(-1,0)", "LiquidOutput(0,0)", "GasOutput(1,0)"));
        r.On(C, "JetSuitLocker", "oxygen input plus the fuel input above it", b =>
            ConduitPortsAre(b, "GasInput(0,0)", "LiquidInput(0,1)"));
        r.On(C, "GasConduitPreferentialFlow", "its second port is an input", b =>
            ConduitPortsAre(b, "GasInput(0,0)", "GasInput(0,1)*", "GasOutput(1,0)"));
        r.On(C, "LiquidConduitOverflow", "its second port is an output", b =>
            ConduitPortsAre(b, "LiquidInput(0,0)", "LiquidOutput(1,0)", "LiquidOutput(1,1)*"));
        r.On(C, "GasFilter", "filtered output is secondary", b =>
            ConduitPortsAre(b, "GasInput(-1,0)", "GasOutput(1,0)", "GasOutput(0,0)*"));

        // ---- docs/GAME_INTERNALS.md "Radbolt ports" ----
        const string H = "radbolt ports";
        r.On(H, "HighEnergyParticleSpawner", "output at (0,1) with a direction, no input", b =>
            RadboltPortsAre(b, "HighEnergyParticleOutput(0,1)>"));
        r.On(H, "HighEnergyParticleRedirector", "input at (0,0), output at (0,1) with a direction", b =>
            RadboltPortsAre(b, "HighEnergyParticleInput(0,0)", "HighEnergyParticleOutput(0,1)>"));
        r.On(H, "HEPBridgeTile", "input at (1,0), output at (0,0) pointing Left", b =>
            RadboltPortsAre(b, "HighEnergyParticleInput(1,0)", "HighEnergyParticleOutput(0,0)>Left"));
        r.On(H, "HEPBattery", "input at (0,1), output at (0,2) with no direction", b =>
            RadboltPortsAre(b, "HighEnergyParticleInput(0,1)", "HighEnergyParticleOutput(0,2)"));
        r.On(H, "NuclearResearchCenter", "input at (-2,1)", b => RadboltPortsAre(b, "HighEnergyParticleInput(-2,1)"));
        r.On(H, "HEPEngine", "input at (0,3)", b => RadboltPortsAre(b, "HighEnergyParticleInput(0,3)"));
        r.On(H, "RailGun", "input at (-2,1)", b => RadboltPortsAre(b, "HighEnergyParticleInput(-2,1)"));
        r.On(H, "ResearchCenter", "no radbolt ports", b => RadboltPortsAre(b));

        // ---- docs/EXPORT_SCHEMA.md "Replacement fields" ----
        const string P = "replacement";
        Func<JToken, string> layer = t => LayerName(layerNames, t);
        // Since U60 a backwall can sit behind a tile, so tiles and backwalls no longer
        // replace each other.
        r.On(P, "Tile", "replaces FloorTiles/Ladders on FoundationTile, LadderTile", b =>
        {
            if (!IsTrue(b["replaceable"])) return "replaceable is " + Short(b["replaceable"]);
            if (!HasTag(b, "FloorTiles")) return "tags has no FloorTiles";
            return LayerIs(layerNames, b, "tileLayer", "FoundationTile")
                ?? LayerIs(layerNames, b, "replacementLayer", "ReplacementTile")
                ?? ListIs(b, "replacementCandidateLayers", layer, "FoundationTile", "LadderTile")
                ?? ListIs(b, "replacementTags", Str, "FloorTiles", "Ladders")
                ?? Absent(b, "runtimeTags");
        });
        r.On(P, "Ladder", "replaces Ladders on its tileLayer, carries runtime tag Ladders", b =>
        {
            return LayerIs(layerNames, b, "tileLayer", "LadderTile")
                ?? LayerIs(layerNames, b, "replacementLayer", "ReplacementLadder")
                ?? Absent(b, "replacementCandidateLayers")
                ?? ListIs(b, "replacementTags", Str, "Ladders")
                ?? ListIs(b, "runtimeTags", Str, "Ladders");
        });
        r.On(P, "ExteriorWall", "replaces Backwall on Backwall", b =>
        {
            return LayerIs(layerNames, b, "replacementLayer", "ReplacementBackwall")
                ?? ListIs(b, "replacementCandidateLayers", layer, "Backwall")
                ?? ListIs(b, "replacementTags", Str, "Backwall")
                ?? Absent(b, "tileLayer");
        });
        r.On(P, "Wire", "tileLayer WireTile, replacementLayer ReplacementWire, no replacementTags", b =>
        {
            return LayerIs(layerNames, b, "tileLayer", "WireTile")
                ?? LayerIs(layerNames, b, "replacementLayer", "ReplacementWire")
                ?? Absent(b, "replacementTags");
        });
        r.On(P, "PressureDoor", "on FoundationTile, no replacementLayer, no FloorTiles tag", b =>
        {
            if (HasTag(b, "FloorTiles")) return "tags has FloorTiles";
            return LayerIs(layerNames, b, "tileLayer", "FoundationTile") ?? Absent(b, "replacementLayer");
        });
        r.On(P, "PixelPack", "replaceable false", b =>
            Has(b, "replaceable") && b["replaceable"].Type == JTokenType.Boolean && !(bool)b["replaceable"]
                ? null : "replaceable is " + Short(b["replaceable"]));
        r.On(P, "ManualGenerator", "replaceable true, no other replacement keys", b =>
            IsTrue(b["replaceable"]) ? AnyOf(b, ReplacementKeys) : "replaceable is " + Short(b["replaceable"]));

        // ---- docs/AREA_OF_EFFECT.md "Verification checklist" ----
        const string A = "area of effect";
        r.On(A, "AirFilter", "13-cell diamond intake", b => AreaIs(b, "elementIntake", "diamond", 13, 0, 0));
        r.On(A, "CeilingLight", "55-cell light cone", b => AreaIs(b, "light", "cone", 55, 0, 0));
        r.On(A, "FloorLamp", "49-cell light circle at (0,1)", b => AreaIs(b, "light", "circle", 49, 0, 1));
        r.On(A, "AutoMiner", "144-cell operating rect", b =>
        {
            var a = Area(b, "operationRange");
            var c = a == null ? null : a["cells"] as JArray;
            return c != null && c.Count == 144 ? null : "operationRange has " + (c == null ? "no" : c.Count.ToString()) + " cells";
        });
        r.On(A, "SteamTurbine2", "5 cells, all at y = -2", b =>
        {
            var a = Area(b, "operationRange");
            var c = a == null ? null : a["cells"] as JArray;
            if (c == null || c.Count != 5) return "operationRange has " + (c == null ? "no" : c.Count.ToString()) + " cells";
            return c.All(cell => (int)cell[1] == -2) ? null : "cells are " + Short(c);
        });
        r.On(A, "ManualGenerator", "no areasOfEffect key", b => Has(b, "areasOfEffect") ? "has areasOfEffect" : null);
        r.On(A, "WaterTrap", "no operationRange", b => Area(b, "operationRange") != null ? "has an operationRange" : null);

        CheckBlueprintSettings(r);
        CheckShapeProjector(r, exportDir);
        CheckReceptacles(r, exportDir);
        CheckFacades(r, exportDir);
        CheckFacadeImages(r, exportDir, allowPartial);

        return r.Out;
    }

    // ---- docs/EXPORT_SCHEMA.md "Blueprint settings" ----
    // blueprintDataKeys and the per-key objects. The carrier counts are printed (not checked)
    // so they can be compared with the website's own tables.
    static readonly string[] ExcludedBlueprintKeys = { "Prioritizable", "UserNameable" };
    static readonly string[][] KeyedObjects = {
        new[] { "turboMode", "ITurboModeControl" }, new[] { "suitLocker", "SuitLocker" },
        new[] { "thresholdSwitch", "IThresholdSwitch" }, new[] { "filterable", "Filterable" },
        new[] { "spaceHeater", "SpaceHeater" }, new[] { "activationRange", "IActivationRangeTarget" } };

    static List<string> BlueprintKeys(JObject b)
    {
        var a = b["blueprintDataKeys"] as JArray;
        return a == null ? new List<string>() : a.Select(t => Str(t)).ToList();
    }

    static string KeysInclude(JObject b, params string[] keys)
    {
        var have = BlueprintKeys(b);
        var missing = keys.Where(k => !have.Contains(k)).ToList();
        return missing.Count == 0 ? null : "blueprintDataKeys " + Short(b["blueprintDataKeys"]) + " lacks " + string.Join(", ", missing);
    }

    static string KeysExclude(JObject b, params string[] keys)
    {
        var have = BlueprintKeys(b);
        var present = keys.Where(k => have.Contains(k)).ToList();
        return present.Count == 0 ? null : "blueprintDataKeys has " + string.Join(", ", present);
    }

    static string FirstProblem(params string[] problems)
    {
        return problems.FirstOrDefault(p => p != null);
    }

    static void CheckBlueprintSettings(Run r)
    {
        const string B = "blueprint settings";
        var unsorted = new List<string>();
        var excluded = new List<string>();
        var objectWithoutKey = new List<string>();
        var keyWithoutObject = new List<string>();
        var notObject = new List<string>();
        var counts = new SortedDictionary<string, int>(StringComparer.Ordinal);
        foreach (var kv in r.ByName)
        {
            JObject b = kv.Value;
            if (Has(b, "blueprintDataKeys"))
            {
                var keys = BlueprintKeys(b);
                var sorted = keys.Distinct().OrderBy(k => k, StringComparer.Ordinal).ToList();
                if (keys.Count == 0 || keys.Any(k => k == null) || !keys.SequenceEqual(sorted)) unsorted.Add(kv.Key);
                if (keys.Any(k => ExcludedBlueprintKeys.Contains(k))) excluded.Add(kv.Key);
                foreach (string k in keys.Where(k => k != null))
                {
                    int n;
                    counts.TryGetValue(k, out n);
                    counts[k] = n + 1;
                }
            }
            var have = BlueprintKeys(b);
            foreach (var pair in KeyedObjects)
            {
                // A present field must be an object: null or a scalar is not the facts behind a key.
                bool hasObject = b[pair[0]] is JObject;
                if (Has(b, pair[0]) && !hasObject) notObject.Add(kv.Key + "." + pair[0] + " = " + Short(b[pair[0]]));
                bool hasKey = have.Contains(pair[1]);
                if (hasObject && !hasKey) objectWithoutKey.Add(kv.Key + "." + pair[0]);
                if (hasKey && !hasObject) keyWithoutObject.Add(kv.Key + "." + pair[0]);
            }
        }
        r.Add(B, "blueprintDataKeys is non-empty, distinct and in ordinal order", unsorted.Count == 0, Sample(unsorted));
        r.Add(B, "blueprintDataKeys never lists Prioritizable or UserNameable", excluded.Count == 0, Sample(excluded));
        r.Add(B, "turboMode/suitLocker/thresholdSwitch/filterable/spaceHeater/activationRange are objects when present", notObject.Count == 0, Sample(notObject));
        r.Add(B, "every turboMode/suitLocker/thresholdSwitch/filterable/spaceHeater/activationRange has its key", objectWithoutKey.Count == 0, Sample(objectWithoutKey));
        r.Add(B, "every ITurboModeControl/SuitLocker/IThresholdSwitch/Filterable/SpaceHeater/IActivationRangeTarget key has its object", keyWithoutObject.Count == 0, Sample(keyWithoutObject));
        r.Out.Add(new OniCheck { Group = "info", Name = "blueprintDataKeys carriers per key", Status = "PASS",
            Detail = string.Join(", ", counts.Select(c => c.Key + " " + c.Value)) });

        r.On(B, "GasFilter", "Filterable, phase Gas", b =>
            FirstProblem(KeysInclude(b, "Filterable"), Str(b["filterable"] == null ? null : b["filterable"]["elementState"]) == "Gas" ? null : "filterable is " + Short(b["filterable"])));
        r.On(B, "LiquidFilter", "Filterable, phase Liquid", b =>
            FirstProblem(KeysInclude(b, "Filterable"), Str(b["filterable"] == null ? null : b["filterable"]["elementState"]) == "Liquid" ? null : "filterable is " + Short(b["filterable"])));
        r.On(B, "SolidFilter", "Filterable, phase Solid", b =>
            FirstProblem(KeysInclude(b, "Filterable"), Str(b["filterable"] == null ? null : b["filterable"]["elementState"]) == "Solid" ? null : "filterable is " + Short(b["filterable"])));
        r.On(B, "DevPumpGas", "Filterable, phase Gas (from DevPump.elementState)", b =>
            Str(b["filterable"] == null ? null : b["filterable"]["elementState"]) == "Gas" ? null : "filterable is " + Short(b["filterable"]));
        r.On(B, "LogicTimerSensor", "LogicTimerSensor", b => KeysInclude(b, "LogicTimerSensor"));
        r.On(B, "AstronautTrainingCenter", "ITurboModeControl, 1200 W -> 2400 W, turbo effect at half the ride", b =>
        {
            var t = b["turboMode"];
            string p = KeysInclude(b, "ITurboModeControl");
            if (p != null) return p;
            if (t == null || Str(t["source"]) != "AstronautTrainingCenter") return "turboMode is " + Short(t);
            if (!Near((double)t["powerWatts"], 1200) || !Near((double)t["turboPowerWatts"], 2400)) return "turboMode power is " + Short(t);
            return Str(t["turboEffectId"]) == "AstronautTrainingCenterTurbo" && Near((double)t["turboEffectMinRideFraction"], 0.5) ? null : "turboMode effects are " + Short(t);
        });
        r.On(B, "LiquidHeater", "ITurboModeControl and SpaceHeater, 960 W -> 4000 W, no slider", b =>
        {
            var t = b["turboMode"];
            var h = b["spaceHeater"];
            string p = KeysInclude(b, "ITurboModeControl", "SpaceHeater");
            if (p != null) return p;
            if (t == null || Str(t["source"]) != "SpaceHeater" || !Near((double)t["powerWatts"], 960) || !Near((double)t["turboPowerWatts"], 4000))
                return "turboMode is " + Short(t);
            if (IsTrue(t["defaultOn"])) return "turboMode.defaultOn is true";
            return h != null && h["sliderShown"] != null && !(bool)h["sliderShown"] ? null : "spaceHeater is " + Short(h);
        });
        r.On(B, "SpaceHeater", "SpaceHeater with a slider, no ITurboModeControl", b =>
        {
            var h = b["spaceHeater"];
            return FirstProblem(KeysInclude(b, "SpaceHeater"), KeysExclude(b, "ITurboModeControl"),
                h != null && IsTrue(h["sliderShown"]) ? null : "spaceHeater is " + Short(h));
        });
        r.On(B, "SuitLocker", "SuitLocker holding Atmo_Suit", b =>
        {
            var s = b["suitLocker"];
            return FirstProblem(KeysInclude(b, "SuitLocker"),
                s != null && ContainsString(s["outfitTags"], "Atmo_Suit") ? null : "suitLocker is " + Short(s));
        });
        r.On(B, "StorageTile", "StorageTile, without TreeFilterable or IUserControlledCapacity", b =>
            FirstProblem(KeysInclude(b, "StorageTile"), KeysExclude(b, "TreeFilterable", "IUserControlledCapacity")));
        r.On(B, "StorageLocker", "TreeFilterable added at spawn, IUserControlledCapacity", b =>
        {
            var tf = b["treeFilterable"] as JObject;
            return FirstProblem(KeysInclude(b, "TreeFilterable", "IUserControlledCapacity"),
                tf != null && IsTrue(tf["addedAtSpawn"]) && tf["storageFilters"] is JArray ? null : "treeFilterable is " + Short(tf));
        });
        r.On(B, "Refrigerator", "TreeFilterable, FoodStorage", b => KeysInclude(b, "TreeFilterable", "FoodStorage"));
        r.On(B, "GasLogicValve", "no Valve", b => KeysExclude(b, "Valve"));
        r.On(B, "GasValve", "Valve", b => KeysInclude(b, "Valve"));
        r.On(B, "LogicTemperatureSensor", "IThresholdSwitch stored in kelvin", b =>
        {
            var t = b["thresholdSwitch"];
            return FirstProblem(KeysInclude(b, "IThresholdSwitch"),
                t != null && Str(t["storedUnit"]) == "kelvin" && Has((JObject)t, "titleKey") ? null : "thresholdSwitch is " + Short(t));
        });
        r.On(B, "LogicCritterCountSensor", "its own key and IThresholdSwitch (count)", b =>
            FirstProblem(KeysInclude(b, "LogicCritterCountSensor", "IThresholdSwitch"),
                b["thresholdSwitch"] != null && Str(b["thresholdSwitch"]["storedUnit"]) == "count" ? null : "thresholdSwitch is " + Short(b["thresholdSwitch"])));
        r.On(B, "BatterySmart", "IActivationRangeTarget 0-100 with label keys", b =>
        {
            var a = b["activationRange"];
            if (a == null) return "no activationRange";
            if (!Near((double)a["minValue"], 0) || !Near((double)a["maxValue"], 100)) return "activationRange is " + Short(a);
            return FirstProblem(KeysInclude(b, "IActivationRangeTarget"),
                Has((JObject)a, "activateLabelKey") && Has((JObject)a, "deactivateLabelKey") ? null : "activationRange has no label keys: " + Short(a));
        });
        r.On(B, "Generator", "EnergyGenerator", b => KeysInclude(b, "EnergyGenerator"));
        r.On(B, "ManualGenerator", "EnergyGenerator (ManualGenerator)", b => KeysInclude(b, "EnergyGenerator"));
        r.On(B, "MethaneGenerator", "no EnergyGenerator (ignoreBatteryRefillPercent)", b => KeysExclude(b, "EnergyGenerator"));
        r.On(B, "Door", "Door and AccessControl", b => KeysInclude(b, "Door", "AccessControl"));
        r.On(B, "SP_PlanShapeProjector", "ShapeProjector_ShapeProjectorLogic (Shape Projector mod)", b => KeysInclude(b, "ShapeProjector_ShapeProjectorLogic"));
    }

    // The Shape Projector mod's catalogue, icons and cell fixtures: present exactly when the
    // mod's building is, and the fixtures agree with cells worked out by hand from the mod's
    // source (ShapeProjector/ModAssets.cs).
    static void CheckShapeProjector(Run r, string exportDir)
    {
        const string G = "shape projector";
        const string Prefab = "SP_PlanShapeProjector";
        string catalogPath = Path.Combine(exportDir, "database", "shape_projector.json");
        string assetDir = Path.Combine(exportDir, "shape_projector");
        bool hasBuilding = r.ByName.ContainsKey(Prefab);
        bool hasCatalog = File.Exists(catalogPath);
        r.Add("invariant", "shape_projector.json is present exactly when " + Prefab + " is exported",
            hasBuilding == hasCatalog,
            hasBuilding ? "the building is exported but database/shape_projector.json is not"
                        : "database/shape_projector.json is left over from a run with the mod enabled");
        if (!hasCatalog)
        {
            r.Out.Add(new OniCheck { Group = G, Name = "Shape Projector output", Status = "SKIP", Detail = "the mod is not in this export" });
            return;
        }

        var catalog = Load(catalogPath) as JObject;
        var shapes = (catalog == null ? null : catalog["shapes"] as JArray) ?? new JArray();
        var origins = (catalog == null ? null : catalog["origins"] as JArray) ?? new JArray();
        r.Add(G, "catalogue lists 8 shapes and 9 origins", shapes.Count == 8 && origins.Count == 9,
            shapes.Count + " shapes, " + origins.Count + " origins");
        var noSprite = new List<string>();
        foreach (var e in shapes.OfType<JObject>().Concat(origins.OfType<JObject>()))
        {
            string sprite = Str(e["sprite"]);
            if (sprite == null || !File.Exists(Path.Combine(assetDir, sprite))) noSprite.Add(Str(e["id"]) ?? "<no id>");
        }
        r.Add(G, "every shape and origin has its icon in shape_projector/", noSprite.Count == 0, Sample(noSprite));
        r.Add(G, "origins start with the centre", origins.Count > 0 && Str(origins[0]["id"]) == "shape_origin_center",
            origins.Count > 0 ? "first origin is " + Short(origins[0]["id"]) : "no origins");
        r.Add(G, "default HighlightColor is white", Str(catalog["defaultHighlightColor"]) == "FFFFFFFF",
            "defaultHighlightColor is " + Short(catalog["defaultHighlightColor"]));
        var tints = catalog["tintableSymbols"] as JArray;
        r.Add(G, "tintable symbols are tintable_bloom, tintable_fx, tintable_off",
            tints != null && tints.Select(t => (string)t).OrderBy(s => s, StringComparer.Ordinal)
                .SequenceEqual(new[] { "tintable_bloom", "tintable_fx", "tintable_off" }),
            "tintableSymbols is " + Short(catalog["tintableSymbols"]));
        foreach (string id in new[] { "shapeproject_circle", "shapeproject_rect", "shapeproject_diamond", "shapeproject_octagon" })
            r.Add(G, id + " does not turn", RotationMatters(shapes, id) == false, "rotationMatters is " + Short(RotationToken(shapes, id)));
        foreach (string id in new[] { "shapeproject_triangle_equilateral", "shapeproject_triangle_rightangle" })
            r.Add(G, id + " turns", RotationMatters(shapes, id) == true, "rotationMatters is " + Short(RotationToken(shapes, id)));

        string fixturesPath = Path.Combine(assetDir, "cell_fixtures.json");
        if (!File.Exists(fixturesPath))
        {
            r.Add(G, "cell_fixtures.json is present", false, "absent: see Player.log for 'Shape Projector'");
            return;
        }
        var fixtures = Load(fixturesPath) as JObject;
        var cases = (fixtures == null ? null : fixtures["cases"] as JArray) ?? new JArray();
        r.Add(G, "no fixture call failed", fixtures != null && fixtures["failures"] != null && (int)fixtures["failures"] == 0,
            "failures is " + Short(fixtures == null ? null : fixtures["failures"]));
        // 8 shapes x 9 origins x 6 sizes x 4 rotations x 2 thicknesses, plus 8 x 7 widths x 4 linked.
        r.Add(G, "3680 fixtures, matching the catalogue", cases.Count == 3680
            && fixtures["count"] != null && (int)fixtures["count"] == cases.Count
            && catalog["fixtureCount"] != null && (int)catalog["fixtureCount"] == cases.Count,
            cases.Count + " cases, count " + Short(fixtures["count"]) + ", catalogue " + Short(catalog["fixtureCount"]));
        var empty = cases.OfType<JObject>().Where(c => !((c["cells"] as JArray) ?? new JArray()).Any())
            .Select(c => FixtureName(c)).ToList();
        r.Add(G, "every fixture has cells", empty.Count == 0, Sample(empty));

        // Worked out by hand from ModAssets.cs (2026-12-11).
        FixtureIs(r, cases, "shapeproject_circle", "shape_origin_center", 1, 1, 0, false, "[[0,0]]");
        FixtureIs(r, cases, "shapeproject_rect", "shape_origin_bl", 2, 3, 0, false, "[[0,0],[0,1],[0,2],[1,0],[1,1],[1,2]]");
        FixtureIs(r, cases, "shapeproject_circle", "shape_origin_center", 5, 5, 0, false,
            "[[-2,-1],[-2,0],[-2,1],[-1,-2],[-1,2],[0,-2],[0,2],[1,-2],[1,2],[2,-1],[2,0],[2,1]]");
        FixtureIs(r, cases, "shapeproject_circle", "shape_origin_center", 5, 5, 0, true,
            "[[-2,-1],[-2,0],[-2,1],[-1,-2],[-1,-1],[-1,1],[-1,2],[0,-2],[0,2],[1,-2],[1,-1],[1,1],[1,2],[2,-1],[2,0],[2,1]]");
        FixtureCountIs(r, cases, "shapeproject_rect", "shape_origin_tr", 7, 7, 0, false, 24);
        FixtureCountIs(r, cases, "shapeproject_rect", "shape_origin_center", 12, 12, 3, true, 44);

        // The hi-res render goes through the building's own OnSpawn, which hides the joint arms.
        var report = r.Report;
        var entry = report == null ? null : report[Prefab] as JObject;
        if (entry == null)
            r.Out.Add(new OniCheck { Group = G, Name = Prefab + " is rendered spawned", Status = "SKIP", Detail = "no building_image_report.json entry" });
        else
            r.Add(G, Prefab + " is rendered spawned", Str(entry["render"]) == "spawned", "render is " + Short(entry["render"]));
    }

    static JToken RotationToken(JArray shapes, string id)
    {
        var s = shapes.OfType<JObject>().FirstOrDefault(e => Str(e["id"]) == id);
        return s == null ? null : s["rotationMatters"];
    }

    static bool? RotationMatters(JArray shapes, string id)
    {
        var t = RotationToken(shapes, id);
        if (t == null || t.Type != JTokenType.Boolean) return null;
        return (bool)t;
    }

    static string FixtureName(JObject c)
    {
        return Str(c["shapeId"]) + " " + Str(c["originId"]) + " " + Short(c["width"]) + "x" + Short(c["height"])
            + " r" + Short(c["rotationState"]) + (IsTrue(c["isThicc"]) ? " thick" : "") + (IsTrue(c["linkedDimensions"]) ? " linked" : "");
    }

    static JObject FindFixture(JArray cases, string shape, string origin, int w, int h, int rotation, bool thick)
    {
        return cases.OfType<JObject>().FirstOrDefault(c => Str(c["shapeId"]) == shape && Str(c["originId"]) == origin
            && (int)c["width"] == w && (int)c["height"] == h && (int)c["rotationState"] == rotation
            && IsTrue(c["isThicc"]) == thick && !IsTrue(c["linkedDimensions"]));
    }

    static void FixtureIs(Run r, JArray cases, string shape, string origin, int w, int h, int rotation, bool thick, string cells)
    {
        string name = shape + " " + origin + " " + w + "x" + h + " r" + rotation + (thick ? " thick" : "") + " cells";
        var c = FindFixture(cases, shape, origin, w, h, rotation, thick);
        string actual = c == null ? null : c["cells"].ToString(Formatting.None);
        r.Add("shape projector", name, actual == cells, c == null ? "no such fixture" : "cells are " + actual + ", expected " + cells);
    }

    static void FixtureCountIs(Run r, JArray cases, string shape, string origin, int w, int h, int rotation, bool thick, int count)
    {
        string name = shape + " " + origin + " " + w + "x" + h + " r" + rotation + (thick ? " thick" : "") + " has " + count + " cells";
        var c = FindFixture(cases, shape, origin, w, h, rotation, thick);
        var a = c == null ? null : c["cells"] as JArray;
        r.Add("shape projector", name, a != null && a.Count == count, a == null ? "no such fixture" : a.Count + " cells");
    }

    // What farm tiles, planters, incubators and pedestals accept (receptacle), and the plant
    // each seed grows into (items.json seeds[].plantableSeed).
    static void CheckReceptacles(Run r, string exportDir)
    {
        const string G = "receptacles";
        var unsorted = new List<string>();
        var plotWithout = new List<string>();
        foreach (var kv in r.ByName)
        {
            var rec = kv.Value["receptacle"] as JObject;
            if (kv.Value["plantablePlot"] is JObject && rec == null) plotWithout.Add(kv.Key);
            if (rec == null) continue;
            var ids = ((rec["acceptedEntities"] as JArray) ?? new JArray()).Select(x => Str(x)).ToList();
            if (ids.Any(x => x == null) || !ids.SequenceEqual(ids.Distinct().OrderBy(x => x, StringComparer.Ordinal))) unsorted.Add(kv.Key);
        }
        r.Add("invariant", "every plantablePlot building has a receptacle", plotWithout.Count == 0, Sample(plotWithout));
        r.Add("invariant", "receptacle.acceptedEntities are distinct and in ordinal order", unsorted.Count == 0, Sample(unsorted));

        r.On(G, "FarmTile", "crop and water seeds, rotatable, no backwall or large seeds", b => ReceptacleIs(b, "PlantablePlot",
            new[] { "CropSeed", "WaterSeed" }, "BasicSingleHarvestPlantSeed KelpPlantSeed SpiceVineSeed", "PlanktonCoralSeed DewPalmSeed", true));
        r.On(G, "PlanterBox", "crop seeds that grow up", b => ReceptacleIs(b, "PlantablePlot",
            new[] { "CropSeed" }, "BasicSingleHarvestPlantSeed", "KelpPlantSeed SpiceVineSeed", false));
        r.On(G, "WideFarmTile", "large seeds only", b => ReceptacleIs(b, "PlantablePlot",
            null, "DewPalmSeed", "BasicSingleHarvestPlantSeed", false));
        r.On(G, "LargeBackwallFarm", "backwall seeds", b => ReceptacleIs(b, "PlantablePlot",
            null, "PlanktonCoralSeed UrchinPlantSeed", "BasicSingleHarvestPlantSeed", false));
        r.On(G, "EggIncubator", "eggs", b => ReceptacleIs(b, "EggIncubator", new[] { "Egg" }, "HatchEgg", "BasicSingleHarvestPlantSeed", null));
        r.On(G, "ItemPedestal", "any direction, pedestal-displayable only", b =>
        {
            var rec = b["receptacle"] as JObject;
            if (rec == null) return "no receptacle";
            if (Str(rec["direction"]) != "Any" || Str(rec["requiredTag"]) != "PedestalDisplayable")
                return "direction " + Short(rec["direction"]) + ", requiredTag " + Short(rec["requiredTag"]);
            return ReceptacleIs(b, "OrnamentReceptacle", null, "BasicSingleHarvestPlantSeed HatchEgg", "", null);
        });
        r.On(G, "FarmTile", "plants stay tame", b => IsTrue(b["receptacle"] == null ? null : b["receptacle"]["plantedWild"]) ? "plantedWild is true" : null);
        foreach (string nc in new[] { "NC_NaturalPlanter", "NC_NaturalPlanterWide", "NC_NaturalPlanterBackwall" })
            r.On(G, nc, "plants grow wild", b => IsTrue(b["receptacle"] == null ? null : b["receptacle"]["plantedWild"]) ? null : "receptacle is " + Short(b["receptacle"]));

        string itemsPath = Path.Combine(exportDir, "database", "items.json");
        var items = File.Exists(itemsPath) ? Load(itemsPath) as JObject : null;
        var seeds = items == null ? new List<JObject>() : ((items["seeds"] as JArray) ?? new JArray()).OfType<JObject>().ToList();
        // Any entities.json entry, not only r.Plants: Wheezewort (ColdBreather) carries no Plant tag
        // on its prefab, so it is not in r.Plants, but the website can still find it by name.
        string entitiesPath = Path.Combine(exportDir, "database", "entities.json");
        var entities = File.Exists(entitiesPath) ? Load(entitiesPath) as JObject : null;
        var entityNames = new HashSet<string>(entities == null ? new List<string>()
            : ((entities["entities"] as JArray) ?? new JArray()).OfType<JObject>().Select(e => Str(e["name"])).Where(n => n != null));
        var noPlant = new List<string>();
        foreach (var s in seeds)
        {
            var ps = s["plantableSeed"] as JObject;
            string plant = ps == null ? null : Str(ps["plantId"]);
            if (plant == null || !entityNames.Contains(plant)) noPlant.Add(Str(s["name"]) + " -> " + (plant ?? "<none>"));
        }
        r.Add("invariant", "every seed names its plant, an entities.json entity", seeds.Count > 0 && noPlant.Count == 0,
            seeds.Count == 0 ? "no seeds in items.json" : Sample(noPlant));
        SeedIs(r, seeds, "BasicSingleHarvestPlantSeed", "BasicSingleHarvestPlant", "Top");
        SeedIs(r, seeds, "SpiceVineSeed", "SpiceVine", "Bottom");
    }

    // depositTags (null: not checked), the class, prefabs that must and must not be accepted
    // (space-separated), and whether it is rotatable (null: not checked).
    static string ReceptacleIs(JObject b, string type, string[] depositTags, string accepts, string rejects, bool? rotatable)
    {
        var rec = b["receptacle"] as JObject;
        if (rec == null) return "no receptacle";
        if (Str(rec["type"]) != type) return "type is " + Short(rec["type"]) + ", expected " + type;
        var tags = ((rec["depositTags"] as JArray) ?? new JArray()).Select(x => Str(x)).ToList();
        if (depositTags != null && !tags.SequenceEqual(depositTags)) return "depositTags are " + Short(rec["depositTags"]);
        if (rotatable.HasValue && IsTrue(rec["rotatable"]) != rotatable.Value) return "rotatable is " + Short(rec["rotatable"]);
        var ids = ((rec["acceptedEntities"] as JArray) ?? new JArray()).Select(x => Str(x)).ToList();
        var missing = accepts.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).Where(x => !ids.Contains(x)).ToList();
        var extra = rejects.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).Where(x => ids.Contains(x)).ToList();
        if (missing.Count > 0) return "does not accept " + string.Join(", ", missing);
        if (extra.Count > 0) return "accepts " + string.Join(", ", extra);
        return null;
    }

    static void SeedIs(Run r, List<JObject> seeds, string seed, string plant, string direction)
    {
        var s = seeds.FirstOrDefault(x => Str(x["name"]) == seed);
        var ps = s == null ? null : s["plantableSeed"] as JObject;
        string problem = s == null ? null
            : ps == null ? "no plantableSeed"
            : Str(ps["plantId"]) != plant ? "plantId is " + Short(ps["plantId"])
            : Str(ps["direction"]) != direction ? "direction is " + Short(ps["direction"])
            : null;
        if (s == null)
            r.Out.Add(new OniCheck { Group = "receptacles", Name = seed + " grows " + plant, Status = "SKIP", Detail = "not in items.json" });
        else
            r.Add("receptacles", seed + " grows " + plant + ", planted " + direction, problem == null, problem);
    }

    // building_facades.json and artable_stages.json: every entry names a building in this export
    // and an icon on disk.
    static void CheckFacades(Run r, string exportDir)
    {
        const string G = "facades";
        foreach (var file in new[] { new[] { "building_facades.json", "facades" }, new[] { "artable_stages.json", "stages" } })
        {
            string path = Path.Combine(exportDir, "database", file[0]);
            if (!File.Exists(path))
            {
                r.Add("invariant", file[0] + " is present", false, "absent: written by Export Game Data since 2026-12");
                continue;
            }
            var list = ((Load(path) as JObject ?? new JObject())[file[1]] as JArray ?? new JArray()).OfType<JObject>().ToList();
            var ids = list.Select(e => Str(e["id"])).ToList();
            var badPrefab = list.Where(e => !r.ByName.ContainsKey(Str(e["prefabId"]) ?? "")).Select(e => Str(e["id"]) + " -> " + Short(e["prefabId"])).ToList();
            var noIcon = list.Where(e => Str(e["sprite"]) == null || !File.Exists(Path.Combine(exportDir, Str(e["sprite"])))).Select(e => Str(e["id"])).ToList();
            r.Add("invariant", file[0] + " ids are present, distinct and sorted", list.Count > 0 && ids.All(i => i != null)
                && ids.SequenceEqual(ids.Distinct().OrderBy(i => i, StringComparer.Ordinal)), list.Count + " entries");
            r.Add("invariant", "every " + file[0] + " entry is for a building in building.json", badPrefab.Count == 0, Sample(badPrefab));
            r.Add(G, "every " + file[0] + " entry has its icon in ui_image_facade/", noIcon.Count == 0, Sample(noIcon));
            int onMods = list.Count(e => { JObject b; return r.ByName.TryGetValue(Str(e["prefabId"]) ?? "", out b) && Str(b["mod"]) != null; });
            r.Out.Add(new OniCheck { Group = "info", Name = file[0] + " entries", Status = "PASS",
                Detail = list.Count + " (" + onMods + " on mod buildings)" });
            if (file[1] == "facades")
            {
                FacadeIs(r, list, "Bed_canopy", e => Str(e["prefabId"]) == "Bed" && Str(e["animFile"]) != null ? null : "entry is " + Short(e));
            }
            else
            {
                FacadeIs(r, list, "Canvas_Bad", e => Str(e["prefabId"]) == "Canvas" && Str(e["quality"]) == "Bad" && (int)e["decor"] == 5
                    && Str(e["anim"]) == "art_a" ? null : "entry is " + Short(e));
                FacadeIs(r, list, "CanvasTall_Good10", e => Str(e["prefabId"]) == "CanvasTall" && Str(e["quality"]) == "Great" ? null : "entry is " + Short(e));
            }
        }
    }

    // The skin and artwork renders (path 2): facade_image/{id}.png with a rect in
    // facade_image_rects.json for each, and building_facades.json / artable_stages.json pointing
    // at them.
    static void CheckFacadeImages(Run r, string exportDir, bool allowPartial)
    {
        const string G = "facades";
        string rectsPath = Path.Combine(exportDir, "facade_image_rects.json");
        if (!File.Exists(rectsPath))
        {
            r.Missing("facade_image_rects.json is present", "absent: written by the building-image tool since 2026-12", allowPartial);
            return;
        }
        var rects = Load(rectsPath) as JObject ?? new JObject();
        string dir = Path.Combine(exportDir, "facade_image");
        var bad = new List<string>();
        foreach (var p in rects.Properties())
        {
            string detail;
            if (!RectMatchesPng(p.Value, Path.Combine(dir, p.Name + ".png"), out detail)) bad.Add(p.Name + " (" + detail + ")");
        }
        var orphans = Directory.Exists(dir)
            ? Directory.GetFiles(dir, "*.png").Select(f => Path.GetFileNameWithoutExtension(f)).Where(n => rects[n] == null).ToList()
            : new List<string>();
        r.Add("invariant", "every facade_image_rects.json rect has its PNG, same aspect", bad.Count == 0, Sample(bad));
        r.Add("invariant", "every facade_image PNG has a rect", orphans.Count == 0, Sample(orphans));

        string reportPath = Path.Combine(exportDir, "facade_image_report.json");
        var report = File.Exists(reportPath) ? Load(reportPath) as JObject : null;
        var clipped = report == null ? new List<string>()
            : report.Properties().Where(p => IsTrue(p.Value["clipped"])).Select(p => p.Name).ToList();
        r.Add("invariant", "no skin or artwork render is clipped", report != null && clipped.Count == 0,
            report == null ? "facade_image_report.json is absent" : Sample(clipped));

        foreach (var file in new[] { new[] { "building_facades.json", "facades" }, new[] { "artable_stages.json", "stages" } })
        {
            string path = Path.Combine(exportDir, "database", file[0]);
            if (!File.Exists(path)) continue;
            var list = ((Load(path) as JObject ?? new JObject())[file[1]] as JArray ?? new JArray()).OfType<JObject>().ToList();
            // Paired, the image named after the id, and the rect the sidecar holds for it.
            var mismatched = list.Where(e => (Str(e["image"]) != null) != (e["imageRect"] is JObject)
                || (Str(e["image"]) != null && (rects[Str(e["id"])] == null
                    || Str(e["image"]) != "facade_image/" + Str(e["id"]) + ".png"
                    || !SameRect(e["imageRect"], rects[Str(e["id"])])))).Select(e => Str(e["id"])).ToList();
            int rendered = list.Count(e => Str(e["image"]) != null);
            r.Add("invariant", file[0] + " image and imageRect come together, from facade_image_rects.json", mismatched.Count == 0, Sample(mismatched));
            r.Out.Add(new OniCheck { Group = "info", Name = file[0] + " entries without a hi-res render", Status = "PASS",
                Detail = (list.Count - rendered) + " of " + list.Count + ": "
                    + Sample(list.Where(e => Str(e["image"]) == null).Select(e => Str(e["id"])).ToList()) });
        }
        foreach (string id in new[] { "Bed_canopy", "Canvas_Bad" })
            r.Add(G, id + " has a hi-res render", rects[id] != null && File.Exists(Path.Combine(dir, id + ".png")), "no rect or PNG");
    }

    static void FacadeIs(Run r, List<JObject> list, string id, Func<JObject, string> test)
    {
        var e = list.FirstOrDefault(x => Str(x["id"]) == id);
        if (e == null) { r.Add("facades", id, false, "no such entry"); return; }
        string problem;
        try { problem = test(e); }
        catch (Exception ex) { problem = "entry is malformed: " + ex.Message; }
        r.Add("facades", id, problem == null, problem);
    }
}
'@

# The game's Newtonsoft is a .NET Standard build, so the compiler also needs the facade.
$refs = @($newtonsoft, 'System.Drawing', 'System.Core')
$netstandard = Join-Path $GameLibs 'netstandard.dll'
if (Test-Path $netstandard) { $refs += $netstandard }
Add-Type -TypeDefinition $source -ReferencedAssemblies $refs

$report = New-Object System.Collections.Generic.List[string]
$problems = 0

function Write-Section([string]$title) {
    Write-Host ''
    Write-Host "== $title" -ForegroundColor Cyan
    $report.Add('')
    $report.Add("== $title")
}

# Prints the first $MaxDetail lines; the report file always gets all of them.
function Write-Lines([string[]]$lines, [string]$indent = '   ') {
    $shown = 0
    foreach ($line in $lines) {
        $report.Add($indent + $line)
        if ($shown -lt $MaxDetail) { Write-Host ($indent + $line) }
        $shown++
    }
    if ($lines.Count -gt $MaxDetail) {
        Write-Host ("$indent... and {0} more (see the report file)" -f ($lines.Count - $MaxDetail)) -ForegroundColor DarkGray
    }
}

# --- 1. invariants and spot checks ----------------------------------------------------
Write-Section "Invariants and spot checks: $ExportDir"
$checks = [OniExportCheck]::Check($ExportDir, [bool]$AllowPartialExport)
$info = @($checks | Where-Object { $_.Group -eq 'info' })
$outliers = @($checks | Where-Object { $_.Group -eq 'outlier' })
$real = @($checks | Where-Object { $_.Group -ne 'info' -and $_.Group -ne 'outlier' })
Write-Lines @($info | ForEach-Object { '{0}: {1}' -f $_.Name, $_.Detail })
foreach ($group in ($real | ForEach-Object { $_.Group } | Select-Object -Unique)) {
    $inGroup = @($real | Where-Object { $_.Group -eq $group })
    $failed = @($inGroup | Where-Object { $_.Status -eq 'FAIL' })
    $skipped = @($inGroup | Where-Object { $_.Status -eq 'SKIP' })
    $summary = '{0}: {1} passed, {2} failed, {3} skipped' -f $group, ($inGroup.Count - $failed.Count - $skipped.Count), $failed.Count, $skipped.Count
    $report.Add("   $summary")
    if ($failed.Count) { Write-Host "   $summary" -ForegroundColor Red } else { Write-Host "   $summary" -ForegroundColor Green }
    Write-Lines @($failed | ForEach-Object { 'FAIL  {0} -- {1}' -f $_.Name, $_.Detail }) '      '
    Write-Lines @($skipped | ForEach-Object { 'skip  {0} -- {1}' -f $_.Name, $_.Detail }) '      '
    foreach ($c in ($inGroup | Where-Object { $_.Status -eq 'PASS' })) { $report.Add('      pass  ' + $c.Name) }
    $problems += $failed.Count
}

# Not failures: a short list to look at by eye. New ones first.
$newOutliers = @($outliers | Where-Object { $_.Status -eq 'NEW' })
$knownOutliers = @($outliers | Where-Object { $_.Status -eq 'KNOWN' })
Write-Section ('Outliers to look at: {0} new, {1} known' -f $newOutliers.Count, $knownOutliers.Count)
Write-Lines @($newOutliers | ForEach-Object { 'new    {0} -- {1}' -f $_.Name, $_.Detail })
Write-Lines @($knownOutliers | ForEach-Object { 'known  {0} -- {1}' -f $_.Name, $_.Detail })

# --- 2. comparison against the baseline -----------------------------------------------
if (-not (Test-Path $BaselineDir)) {
    Write-Section 'Comparison'
    Write-Lines @("No baseline at $BaselineDir -- nothing to compare against.",
        'Run with -Snapshot before the next in-game export to create one.')
} else {
    Write-Section "JSON: $BaselineDir -> $ExportDir"
    $jsonFiles = @()
    foreach ($root in @($BaselineDir, $ExportDir)) {
        $db = Join-Path $root 'database'
        if (Test-Path $db) { $jsonFiles += Get-ChildItem $db -Filter *.json | ForEach-Object { 'database\' + $_.Name } }
        foreach ($f in $exportFiles) { if (Test-Path (Join-Path $root $f)) { $jsonFiles += $f } }
    }
    foreach ($rel in ($jsonFiles | Sort-Object -Unique)) {
        $old = Join-Path $BaselineDir $rel
        $new = Join-Path $ExportDir $rel
        if (-not (Test-Path $old)) { Write-Lines @("$rel -- ADDED (not in the baseline)"); $problems++; continue }
        if (-not (Test-Path $new)) { Write-Lines @("$rel -- REMOVED (not in the export)"); $problems++; continue }
        if ((Get-FileHash $old).Hash -eq (Get-FileHash $new).Hash) { Write-Lines @("$rel -- identical"); continue }
        $diff = [OniExportCheck]::Diff([OniExportCheck]::Load($old), [OniExportCheck]::Load($new))
        if ($diff.Count -eq 0) {
            Write-Lines @("$rel -- same values (the bytes differ: formatting or key order only)")
        } else {
            Write-Host "   $rel -- $($diff.Count) differences" -ForegroundColor Yellow
            $report.Add("   $rel -- $($diff.Count) differences")
            Write-Lines @($diff) '      '
            $problems += $diff.Count
        }
    }

    if (-not $SkipImages) {
        Write-Section "Images: $BaselineDir -> $ExportDir"
        foreach ($dir in $imageDirs) {
            $oldRoot = Join-Path $BaselineDir $dir
            $newRoot = Join-Path $ExportDir $dir
            if (-not (Test-Path $oldRoot) -and -not (Test-Path $newRoot)) { continue }
            $oldSet = @{}
            $newSet = @{}
            if (Test-Path $oldRoot) { Get-ChildItem $oldRoot -Recurse -Filter *.png | ForEach-Object { $oldSet[$_.FullName.Substring($oldRoot.Length + 1)] = $_.FullName } }
            if (Test-Path $newRoot) { Get-ChildItem $newRoot -Recurse -Filter *.png | ForEach-Object { $newSet[$_.FullName.Substring($newRoot.Length + 1)] = $_.FullName } }

            $added = @($newSet.Keys | Where-Object { -not $oldSet.ContainsKey($_) } | Sort-Object)
            $removed = @($oldSet.Keys | Where-Object { -not $newSet.ContainsKey($_) } | Sort-Object)
            $identical = 0
            $equivalent = 0
            $changed = @()
            foreach ($rel in ($oldSet.Keys | Where-Object { $newSet.ContainsKey($_) } | Sort-Object)) {
                $result = [OniExportCheck]::ComparePng($oldSet[$rel], $newSet[$rel], $OutlineTolerance, $ColourTolerance)
                if ($result -eq 'identical') { $identical++ }
                elseif ($result -eq 'equivalent') { $equivalent++ }
                else { $changed += "$rel -- $result" }
            }
            $summary = '{0}: {1} identical, {2} re-rendered but equivalent, {3} changed, {4} added, {5} removed' -f `
                $dir, $identical, $equivalent, $changed.Count, $added.Count, $removed.Count
            $report.Add("   $summary")
            if ($changed.Count + $added.Count + $removed.Count) { Write-Host "   $summary" -ForegroundColor Yellow } else { Write-Host "   $summary" -ForegroundColor Green }
            Write-Lines @($changed | ForEach-Object { "changed  $_" }) '      '
            Write-Lines @($added | ForEach-Object { "added    $_" }) '      '
            Write-Lines @($removed | ForEach-Object { "removed  $_" }) '      '
            $problems += $changed.Count + $added.Count + $removed.Count
        }
    }
}

[IO.File]::WriteAllLines($ReportPath, $report)
Write-Host ''
if ($problems -eq 0 -and (Test-Path $BaselineDir)) {
    Write-Host 'RESULT: clean -- every check passed and nothing differs from the baseline.' -ForegroundColor Green
} elseif ($problems -eq 0) {
    Write-Host 'RESULT: every check passed. Nothing was compared: there is no baseline.' -ForegroundColor Green
} else {
    Write-Host "RESULT: $problems failed checks or differences." -ForegroundColor Yellow
}
Write-Host "Full report: $ReportPath"
exit ([int]($problems -gt 0))
