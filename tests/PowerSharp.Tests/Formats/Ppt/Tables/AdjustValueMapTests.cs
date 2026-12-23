// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Formats.Ppt.Tables;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Ppt.Tables;

/// <summary>The adjust values of the shape types (T22.10.02, docs/research/ppt-adjust-values.md).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed partial class AdjustValueMapTests
{
    private const long FullTurn = 21600000;

    [TestMethod]
    [Requirement("SR-PPT-040")]
    public void MeasuredValues_AreRepeatedWithinOneUnit()
    {
        string[] lines = Measured.Split('\n');
        Assert.HasCount(1197, lines);
        var failures = new List<string>();
        foreach (string line in lines)
        {
            string[] sides = line.TrimEnd('\r').Split(": ");
            int[] input = [.. sides[0].Split(' ').Select(static n => int.Parse(n, CultureInfo.InvariantCulture))];
            long[] expected = [.. sides[1].Split(' ').Select(static n => long.Parse(n, CultureInfo.InvariantCulture))];
            long[] actual = AdjustValueMap.Convert((ushort)input[0], number => number - 1 == input[1] ? input[2] : null, input[3], input[4]);
            if (actual.Length != expected.Length || expected.Zip(actual).Any(static p => Math.Abs(p.First - p.Second) is > 1 and < FullTurn - 1))
            {
                failures.Add($"{line} but {string.Join(' ', actual)}");
            }
        }

        Assert.IsEmpty(failures, string.Join('\n', failures.Take(10)));
    }

    [TestMethod]
    [Requirement("SR-PPT-040")]
    public void EveryRow_WasMeasuredAtItsDefaults_AndAtThreeOtherValues()
    {
        ILookup<string, string> cases = Measured.Split('\n').ToLookup(static l => l.Split(' ')[0]);
        foreach (ushort type in AdjustValueMap.ShapeTypes)
        {
            Assert.IsGreaterThanOrEqualTo(3, cases[type.ToString(CultureInfo.InvariantCulture)].Count(static l => l.Split(' ')[1] != "-1"), $"MSOSPT {type}");
        }
    }

    [TestMethod]
    [Requirement("SR-PPT-040")]
    public void Guides_AreNamedAsThePresetNamesThem()
    {
        Assert.AreEqual("adj", AdjustValueMap.ToGuides(2, [25000]).Single().Name);
        Assert.AreEqual("adj1 adj2", string.Join(' ', AdjustValueMap.ToGuides(13, [1, 2]).Select(static (GeometryGuide g) => g.Name)));
        Assert.IsFalse(AdjustValueMap.TryGet(1, out _));
        Assert.IsEmpty(AdjustValueMap.Convert(1, static _ => null, 100, 100));
    }
}
