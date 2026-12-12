using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Xunit;

namespace OniExtract2024.Core.Tests
{
    public class ShapeProjectorFixturesTests
    {
        static readonly string[] Shapes = { "shapeproject_circle", "shapeproject_triangle_equilateral" };
        static readonly string[] Origins = { "shape_origin_center", "shape_origin_bl", "shape_origin_tr" };

        [Fact]
        public void Matrix_CoversEveryCombinationOnce()
        {
            var cases = ShapeProjectorFixtures.Matrix(Shapes, Origins);

            Assert.Equal(Shapes.Length * Origins.Length * 6 * 4 * 2, cases.Count);
            var keys = cases.Select(c => c.ShapeId + c.OriginId + c.Width + "x" + c.Height + c.RotationState + c.IsThicc);
            Assert.Equal(cases.Count, keys.Distinct().Count());
            Assert.All(cases, c => Assert.False(c.LinkedDimensions));
        }

        [Fact]
        public void Matrix_UsesTheBriefsSizes()
        {
            var sizes = ShapeProjectorFixtures.Matrix(Shapes, Origins)
                .Select(c => c.Width + "x" + c.Height).Distinct().ToList();

            Assert.Equal(new[] { "1x1", "2x3", "5x5", "7x7", "8x5", "12x12" }, sizes);
        }

        [Fact]
        public void FullMatrix_HasTheExpectedCount()
        {
            // 8 shapes and 9 origins in the mod today.
            var shapes = Enumerable.Range(0, 8).Select(i => "s" + i);
            var origins = Enumerable.Range(0, 9).Select(i => "o" + i);

            Assert.Equal(3456, ShapeProjectorFixtures.Matrix(shapes, origins).Count);
            Assert.Equal(8 * 7 * 4, ShapeProjectorFixtures.LinkedCases(shapes, "c").Count);
        }

        [Fact]
        public void LinkedCases_AreCentredThinAndLeaveHeightToTheMod()
        {
            var cases = ShapeProjectorFixtures.LinkedCases(Shapes, "shape_origin_center");

            Assert.All(cases, c =>
            {
                Assert.True(c.LinkedDimensions);
                Assert.False(c.IsThicc);
                Assert.Equal("shape_origin_center", c.OriginId);
                Assert.Equal(0, c.Height);
            });
            Assert.Equal(9, cases[0].WithHeight(9).Height);
            Assert.True(cases[0].WithHeight(9).LinkedDimensions);
        }

        [Fact]
        public void OffsetsJson_SortsByDxThenDyAndDropsDuplicates()
        {
            var json = ShapeProjectorFixtures.OffsetsJson(new[]
            {
                new[] { 1, 0 }, new[] { -1, 2 }, new[] { 0, -3 }, new[] { -1, -1 }, new[] { 1, 0 },
            });

            Assert.Equal("[[-1,-1],[-1,2],[0,-3],[1,0]]", json);
            Assert.Equal("[]", ShapeProjectorFixtures.OffsetsJson(new int[0][]));
        }

        [Fact]
        public void FileJson_ParsesAndKeepsOneCasePerLine()
        {
            var c = new ShapeFixtureCase("shapeproject_rect", "shape_origin_bl", 2, 3, 1, true, false);
            string line = ShapeProjectorFixtures.CaseJson(c, "[[0,0],[1,2]]");
            string file = ShapeProjectorFixtures.FileJson(
                new[] { "\"modVersion\": " + ShapeProjectorFixtures.Quote("1.0.0") }, new[] { line, line });

            var root = JsonDocument.Parse(file).RootElement;
            Assert.Equal("1.0.0", root.GetProperty("modVersion").GetString());
            Assert.Equal(2, root.GetProperty("count").GetInt32());
            var first = root.GetProperty("cases")[0];
            Assert.Equal("shapeproject_rect", first.GetProperty("shapeId").GetString());
            Assert.Equal(3, first.GetProperty("height").GetInt32());
            Assert.Equal(1, first.GetProperty("rotationState").GetInt32());
            Assert.True(first.GetProperty("isThicc").GetBoolean());
            Assert.False(first.GetProperty("linkedDimensions").GetBoolean());
            Assert.Equal(2, first.GetProperty("cells")[1][1].GetInt32());
            Assert.Equal(2, file.Split('\n').Count(l => l.Contains("\"shapeId\"")));
        }

        [Fact]
        public void RotationMatters_ComparesRotationsOfTheSameShapeSizeAndOrigin()
        {
            var results = new List<KeyValuePair<ShapeFixtureCase, string>>();
            for (int r = 0; r < 4; r++)
            {
                results.Add(Pair(new ShapeFixtureCase("round", "o", 5, 5, r, false, false), "[[0,0]]"));
                results.Add(Pair(new ShapeFixtureCase("tri", "o", 5, 5, r, false, false), r == 2 ? "[[1,1]]" : "[[0,0]]"));
            }
            // Different sizes giving different cells is not rotation.
            results.Add(Pair(new ShapeFixtureCase("round", "o", 7, 7, 0, false, false), "[[9,9]]"));
            // Linked cases differ in height by rotation; they do not count either.
            results.Add(Pair(new ShapeFixtureCase("round", "o", 5, 4, 1, false, true), "[[3,3]]"));

            Assert.False(ShapeProjectorFixtures.RotationMatters("round", results));
            Assert.True(ShapeProjectorFixtures.RotationMatters("tri", results));
        }

        [Fact]
        public void Quote_EscapesJson()
        {
            Assert.Equal("\"a\\\"b\\\\c\\u000a\"", ShapeProjectorFixtures.Quote("a\"b\\c\n"));
            Assert.Equal("null", ShapeProjectorFixtures.Quote(null));
        }

        static KeyValuePair<ShapeFixtureCase, string> Pair(ShapeFixtureCase c, string cells) =>
            new KeyValuePair<ShapeFixtureCase, string>(c, cells);
    }
}
