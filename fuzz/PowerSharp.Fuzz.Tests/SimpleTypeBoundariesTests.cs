// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Fuzz.Mutators;
using PowerSharp.Testing;

namespace PowerSharp.Fuzz.Tests;

/// <summary>Tests of the boundary values of the simple types of spec 04 section 5.3 (T36.06.05, FR-TST-212).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class SimpleTypeBoundariesTests
{
    private static IReadOnlyList<string> ValuesOf(string type)
    {
        return SimpleTypeBoundaries.All.Single(candidate => candidate.TypeName == type).Values;
    }

    [TestMethod]
    [Requirement("FR-TST-212")]
    public void All_HasEverySimpleTypeOfTheTable()
    {
        string[] expected =
        [
            "ST_CoordinateUnqualified", "ST_Coordinate", "ST_Coordinate32Unqualified", "ST_Coordinate32", "ST_PositiveCoordinate", "ST_PositiveCoordinate32", "ST_LineWidth",
            "ST_UniversalMeasure", "ST_Angle", "ST_FixedAngle", "ST_PositiveFixedAngle", "ST_FOVAngle", "ST_Percentage", "ST_PositivePercentage", "ST_FixedPercentage",
            "ST_PositiveFixedPercentage", "ST_OnOff", "ST_HexColorRGB", "ST_Guid", "ST_Xstring", "xsd:boolean",
        ];

        CollectionAssert.AreEqual(expected, SimpleTypeBoundaries.All.Select(static type => type.TypeName).ToArray());
        foreach (SimpleTypeBoundary type in SimpleTypeBoundaries.All)
        {
            Assert.IsNotEmpty(type.Values, type.TypeName);
            Assert.AreEqual(type.Values.Count, type.Values.Distinct(StringComparer.Ordinal).Count(), type.TypeName + " has duplicates.");
            Assert.IsFalse(string.IsNullOrEmpty(type.Range), type.TypeName);
        }
    }

    [TestMethod]
    [Requirement("FR-TST-212")]
    public void Values_IncludeBothEdgesOfEveryRangeAndTheValuesJustOutside()
    {
        (string Type, string[] Values)[] expectations =
        [
            ("ST_CoordinateUnqualified", ["-27273042329601", "-27273042329600", "27273042316900", "27273042316901"]),
            ("ST_Coordinate", ["-27273042329600", "27273042316900", "27273042316901", "72pt"]),
            ("ST_Coordinate32Unqualified", ["-2147483649", "-2147483648", "2147483647", "2147483648"]),
            ("ST_PositiveCoordinate", ["-1", "0", "27273042316900", "27273042316901"]),
            ("ST_PositiveCoordinate32", ["-1", "0", "2147483647", "2147483648"]),
            ("ST_LineWidth", ["-1", "0", "20116800", "20116801"]),
            ("ST_Angle", ["-2147483649", "2147483647", "2147483648"]),
            ("ST_FixedAngle", ["-5400001", "-5400000", "-5399999", "5399999", "5400000", "5400001"]),
            ("ST_PositiveFixedAngle", ["-1", "0", "21599999", "21600000"]),
            ("ST_FOVAngle", ["-1", "0", "10800000", "10800001"]),
            ("ST_Percentage", ["-2147483649", "2147483648", "100%", "50.5%"]),
            ("ST_PositivePercentage", ["-1", "0", "2147483648"]),
            ("ST_FixedPercentage", ["-100001", "-100000", "100000", "100001", "101%"]),
            ("ST_PositiveFixedPercentage", ["-1", "0", "100000", "100001"]),
            ("ST_OnOff", ["true", "false", "on", "off", "1", "0"]),
            ("ST_HexColorRGB", ["000000", "FFFFFF", "FFF", "GGGGGG"]),
            ("ST_Guid", ["{00000000-0000-0000-0000-000000000000}", "{FFFFFFFF-FFFF-FFFF-FFFF-FFFFFFFFFFFF}"]),
            ("ST_Xstring", ["_x0000_", "_xFFFF_", "_x005F_x0041_"]),
            ("ST_UniversalMeasure", ["1cm", "72pt", "12pc", "12pi", "2.54cm", "1in", "1mm"]),
        ];

        foreach ((string type, string[] values) in expectations)
        {
            IReadOnlyList<string> actual = ValuesOf(type);
            foreach (string value in values)
            {
                if (value is "1in" or "1mm")
                {
                    Assert.IsTrue(actual.Any(candidate => candidate.EndsWith(value[1..], StringComparison.Ordinal)), $"{type}: no value ending in {value[1..]}.");
                    continue;
                }

                CollectionAssert.Contains(actual.ToArray(), value, $"{type} lacks {value}.");
            }
        }
    }

    [TestMethod]
    [Requirement("FR-TST-212")]
    [TestCategory(TestCategories.Determinism)]
    public void Pick_SameGeneratorState_GivesTheSameValues()
    {
        var first = new FuzzRandom(9);
        var second = new FuzzRandom(9);

        for (int i = 0; i < 200; i++)
        {
            Assert.AreEqual(SimpleTypeBoundaries.Pick(first, "cx"), SimpleTypeBoundaries.Pick(second, "cx"));
        }
    }

    [TestMethod]
    public void Pick_WithAnAttributeName_FavoursTheTypesOfThatAttribute()
    {
        var random = new FuzzRandom(1);
        string[] angleValues = [.. ValuesOf("ST_Angle"), .. ValuesOf("ST_PositiveFixedAngle")];

        int fromAngles = Enumerable.Range(0, 1_000).Count(_ => angleValues.Contains(SimpleTypeBoundaries.Pick(random, "rot")));
        var unhinted = new FuzzRandom(1);
        int fromAnglesWithoutHint = Enumerable.Range(0, 1_000).Count(_ => angleValues.Contains(SimpleTypeBoundaries.Pick(unhinted)));

        Assert.IsGreaterThan(fromAnglesWithoutHint + 200, fromAngles);
    }

    [TestMethod]
    public void Pick_ReachesEveryValueOfEveryType()
    {
        var random = new FuzzRandom(3);
        HashSet<string> seen = [];
        for (int i = 0; i < 60_000; i++)
        {
            seen.Add(SimpleTypeBoundaries.Pick(random));
        }

        foreach (SimpleTypeBoundary type in SimpleTypeBoundaries.All)
        {
            foreach (string value in type.Values)
            {
                Assert.IsTrue(seen.Contains(value), $"{type.TypeName}: '{value}' was never picked.");
            }
        }
    }
}
