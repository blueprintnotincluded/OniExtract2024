using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace OniExtract2024
{
    /// <summary>
    /// One call of the Shape Projector mod's <c>ModAssets.CalculateShape</c>: the fields of its
    /// <c>ShapeData</c> that the cells depend on, named as the mod's <c>SaveloadShapeData</c>
    /// names them, so a blueprint's stored shape and a fixture read the same way.
    /// </summary>
    public sealed class ShapeFixtureCase
    {
        public string ShapeId { get; }
        public string OriginId { get; }
        public int Width { get; }
        public int Height { get; }
        public int RotationState { get; }
        public bool IsThicc { get; }
        public bool LinkedDimensions { get; }

        public ShapeFixtureCase(string shapeId, string originId, int width, int height,
            int rotationState, bool isThicc, bool linkedDimensions)
        {
            ShapeId = shapeId;
            OriginId = originId;
            Width = width;
            Height = height;
            RotationState = rotationState;
            IsThicc = isThicc;
            LinkedDimensions = linkedDimensions;
        }

        public ShapeFixtureCase WithHeight(int height) =>
            new ShapeFixtureCase(ShapeId, OriginId, Width, height, RotationState, IsThicc, LinkedDimensions);
    }

    /// <summary>
    /// The Shape Projector golden fixtures: which calls of the mod's own cell calculation the
    /// export makes, and how their results are written, so the website can prove its port of
    /// <c>CalculateShape</c> against the real mod. The calls themselves need the game (they
    /// read the grid); everything else is here, where CI can test it.
    /// </summary>
    public static class ShapeProjectorFixtures
    {
        /// <summary>The (width, height) pairs of the plain matrix.</summary>
        public static readonly IReadOnlyList<int[]> Sizes = new[]
        {
            new[] { 1, 1 }, new[] { 2, 3 }, new[] { 5, 5 }, new[] { 7, 7 }, new[] { 8, 5 }, new[] { 12, 12 },
        };

        /// <summary>Widths of the linked-dimensions cases, whose height the mod derives.</summary>
        public static readonly IReadOnlyList<int> LinkedWidths = new[] { 1, 2, 5, 7, 8, 12, 25 };

        /// <summary>Quarter turns, as the mod's side-screen knob stores them.</summary>
        public const int RotationStates = 4;

        /// <summary>
        /// Every shape × every origin × <see cref="Sizes"/> × rotation 0-3 × thick lines off/on,
        /// with linked dimensions off. Ordered shape, origin, size, rotation, thickness, so the
        /// file diffs line by line between exports.
        /// </summary>
        public static List<ShapeFixtureCase> Matrix(IEnumerable<string> shapeIds, IEnumerable<string> originIds)
        {
            var origins = originIds.ToList();
            var cases = new List<ShapeFixtureCase>();
            foreach (string shape in shapeIds)
                foreach (string origin in origins)
                    foreach (int[] size in Sizes)
                        for (int rotation = 0; rotation < RotationStates; rotation++)
                        {
                            cases.Add(new ShapeFixtureCase(shape, origin, size[0], size[1], rotation, false, false));
                            cases.Add(new ShapeFixtureCase(shape, origin, size[0], size[1], rotation, true, false));
                        }
            return cases;
        }

        /// <summary>
        /// Linked-dimensions cases: each shape × <see cref="LinkedWidths"/> × rotation 0-3, centred,
        /// thin lines. The height is left at 0 for the caller to fill in with the mod's own
        /// <c>GetLinkedHeight</c>, which is what the side screen does when the link is on;
        /// <c>CalculateShape</c> itself never reads <c>linkedDimensions</c>.
        /// </summary>
        public static List<ShapeFixtureCase> LinkedCases(IEnumerable<string> shapeIds, string centreOriginId)
        {
            var cases = new List<ShapeFixtureCase>();
            foreach (string shape in shapeIds)
                foreach (int width in LinkedWidths)
                    for (int rotation = 0; rotation < RotationStates; rotation++)
                        cases.Add(new ShapeFixtureCase(shape, centreOriginId, width, 0, rotation, false, true));
            return cases;
        }

        /// <summary>
        /// Cell offsets from the projector's cell as a compact JSON array of <c>[dx, dy]</c> pairs,
        /// sorted by dx then dy, y up as the game's grid has it. Duplicates are dropped (the mod
        /// collects cells in a set).
        /// </summary>
        public static string OffsetsJson(IEnumerable<int[]> offsets)
        {
            var sorted = offsets
                .Select(o => Tuple.Create(o[0], o[1]))
                .Distinct()
                .OrderBy(o => o.Item1).ThenBy(o => o.Item2);
            var sb = new StringBuilder("[");
            bool first = true;
            foreach (var o in sorted)
            {
                if (!first) sb.Append(',');
                first = false;
                sb.Append('[').Append(o.Item1.ToString(CultureInfo.InvariantCulture))
                  .Append(',').Append(o.Item2.ToString(CultureInfo.InvariantCulture)).Append(']');
            }
            return sb.Append(']').ToString();
        }

        /// <summary>One case as a single line of JSON, its offsets already formatted.</summary>
        public static string CaseJson(ShapeFixtureCase c, string offsetsJson)
        {
            return "{\"shapeId\":" + Quote(c.ShapeId)
                + ",\"originId\":" + Quote(c.OriginId)
                + ",\"width\":" + c.Width.ToString(CultureInfo.InvariantCulture)
                + ",\"height\":" + c.Height.ToString(CultureInfo.InvariantCulture)
                + ",\"rotationState\":" + c.RotationState.ToString(CultureInfo.InvariantCulture)
                + ",\"isThicc\":" + (c.IsThicc ? "true" : "false")
                + ",\"linkedDimensions\":" + (c.LinkedDimensions ? "true" : "false")
                + ",\"cells\":" + offsetsJson + "}";
        }

        /// <summary>
        /// The whole fixture file: a small header, then one case per line. The header's values are
        /// written as given: <paramref name="headerJsonFields"/> are complete <c>"name": value</c>
        /// members, already JSON.
        /// </summary>
        public static string FileJson(IEnumerable<string> headerJsonFields, IList<string> caseLines)
        {
            var sb = new StringBuilder("{\n");
            foreach (string field in headerJsonFields)
                sb.Append("  ").Append(field).Append(",\n");
            sb.Append("  \"count\": ").Append(caseLines.Count.ToString(CultureInfo.InvariantCulture)).Append(",\n");
            sb.Append("  \"cases\": [\n");
            for (int i = 0; i < caseLines.Count; i++)
            {
                sb.Append("    ").Append(caseLines[i]);
                sb.Append(i < caseLines.Count - 1 ? ",\n" : "\n");
            }
            sb.Append("  ]\n}\n");
            return sb.ToString();
        }

        /// <summary>
        /// Whether turning a shape changes its cells: true when, for some origin, size and line
        /// thickness of the plain matrix, two rotation states gave different cells. Measured from
        /// the mod's own results rather than read off its source.
        /// </summary>
        public static bool RotationMatters(string shapeId, IEnumerable<KeyValuePair<ShapeFixtureCase, string>> results)
        {
            return results
                .Where(r => r.Key.ShapeId == shapeId && !r.Key.LinkedDimensions)
                .GroupBy(r => r.Key.OriginId + "|" + r.Key.Width + "|" + r.Key.Height + "|" + r.Key.IsThicc)
                .Any(g => g.Select(r => r.Value).Distinct().Count() > 1);
        }

        /// <summary>A JSON string literal.</summary>
        public static string Quote(string s)
        {
            if (s == null)
                return "null";
            var sb = new StringBuilder("\"");
            foreach (char ch in s)
            {
                switch (ch)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    default:
                        if (ch < 0x20)
                            sb.Append("\\u").Append(((int)ch).ToString("x4", CultureInfo.InvariantCulture));
                        else
                            sb.Append(ch);
                        break;
                }
            }
            return sb.Append('"').ToString();
        }
    }

    /// <summary>
    /// Shape Projector facts that live in method bodies, where reflection cannot read them.
    /// Copied from the mod's source (Sgt-Imalas/Sgt_Imalas-Oni-Mods, ShapeProjector/, master at
    /// 2026-12-11): <c>ShapeProjectorLogic.AddNewShape</c> and the side screen's width/height
    /// inputs (<c>ProjectionShapeUIEntry</c>), which turn anything below 1 into 1 and set no
    /// maximum.
    /// </summary>
    public static class ShapeProjectorDefaults
    {
        public const string PrefabId = "SP_PlanShapeProjector";
        public const string AssemblyName = "ShapeProjector";
        public const string ModAssetsType = "ShapeProjector.ModAssets";
        public const string LogicType = "ShapeProjector.Content.Scripts.ShapeProjectorLogic";
        public const string CentreOriginId = "shape_origin_center";

        public const string NewShapeId = "shapeproject_circle";
        public const string NewShapeOriginId = CentreOriginId;
        public const int NewShapeWidth = 7;
        public const int NewShapeHeight = 7;
        public const bool NewShapeIsActive = true;
        public const bool NewShapeIsThicc = false;
        public const bool NewShapeLinkedDimensions = true;

        public const int MinDimension = 1;
    }
}
