// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using System.Text.Json.Serialization;
using PowerSharp.Primitives.Progress;
using PowerSharp.Testing;

namespace PowerSharp.Primitives.Tests.Progress;

/// <summary>
/// Tests of <see cref="ProgressInfo"/>, <see cref="ProgressPhase"/> and <see cref="ProgressUnit"/> (T05.03.01, FR-DIA-210,
/// FR-DIA-215): the shape of spec 05 section 3.4, value equality, and the JSON contract that agent hosts forward.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DIA-210")]
public sealed class ProgressInfoTests
{
    private static readonly JsonSerializerOptions s_web = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    private static ProgressInfo Sample()
    {
        return new ProgressInfo(ProgressPhase.Reading, 0.5, 5, 10, ProgressUnit.Parts, "/ppt/slides/slide5.xml", 4);
    }

    // ---- Shape (spec 05 section 3.4) ----

    [TestMethod]
    public void Phase_HasTheMembersOfSpec05InOrder()
    {
        string[] expected = ["Opening", "Decrypting", "Reading", "Resolving", "Writing", "Compressing", "Rendering", "Exporting", "Encrypting", "Signing", "Applying", "Importing", "Linting"];

        CollectionAssert.AreEqual(expected, Enum.GetNames<ProgressPhase>());
        CollectionAssert.AreEqual(Enumerable.Range(0, expected.Length).ToArray(), Enum.GetValues<ProgressPhase>().Select(value => (int)value).ToArray());
    }

    [TestMethod]
    public void Unit_HasTheMembersOfSpec05InOrder()
    {
        string[] expected = ["Bytes", "Parts", "Slides", "Pages", "Operations", "Items"];

        CollectionAssert.AreEqual(expected, Enum.GetNames<ProgressUnit>());
        CollectionAssert.AreEqual(Enumerable.Range(0, expected.Length).ToArray(), Enum.GetValues<ProgressUnit>().Select(value => (int)value).ToArray());
    }

    [TestMethod]
    public void Constructor_OptionalMembers_DefaultToNull()
    {
        var info = new ProgressInfo(ProgressPhase.Opening, 0, 0, null, ProgressUnit.Bytes);

        Assert.IsNull(info.CurrentItem);
        Assert.IsNull(info.SlideIndex);
        Assert.IsNull(info.Total);
    }

    [TestMethod]
    public void Constructor_AllMembers_AreExposed()
    {
        ProgressInfo info = Sample();

        Assert.AreEqual(ProgressPhase.Reading, info.Phase);
        Assert.AreEqual(0.5, info.Fraction);
        Assert.AreEqual(5L, info.Completed);
        Assert.AreEqual(10L, info.Total);
        Assert.AreEqual(ProgressUnit.Parts, info.Unit);
        Assert.AreEqual("/ppt/slides/slide5.xml", info.CurrentItem);
        Assert.AreEqual(4, info.SlideIndex);
    }

    [TestMethod]
    public void Type_IsAReadonlyRecordStructWithoutHeapState()
    {
        Assert.IsTrue(typeof(ProgressInfo).IsValueType);
        Assert.IsTrue(typeof(ProgressInfo).IsPublic);
        Assert.AreEqual("PowerSharp.Primitives.Progress", typeof(ProgressInfo).Namespace);
        Assert.AreEqual(default, default(ProgressInfo));
        Assert.AreEqual(ProgressPhase.Opening, default(ProgressInfo).Phase);
    }

    // ---- Value equality ----

    [TestMethod]
    public void Equality_SameMembers_AreEqualWithEqualHashCodes()
    {
        ProgressInfo a = Sample();
        ProgressInfo b = Sample();

        Assert.AreEqual(a, b);
        Assert.IsTrue(a == b);
        Assert.IsFalse(a != b);
        Assert.AreEqual(a.GetHashCode(), b.GetHashCode());
        Assert.IsTrue(a.Equals((object)b));
    }

    [TestMethod]
    public void Equality_EachMemberDiffering_MakesTheValuesUnequal()
    {
        ProgressInfo a = Sample();

        ProgressInfo[] others =
        [
            a with { Phase = ProgressPhase.Writing },
            a with { Fraction = 0.6 },
            a with { Completed = 6 },
            a with { Total = 11 },
            a with { Total = null },
            a with { Unit = ProgressUnit.Slides },
            a with { CurrentItem = "/ppt/slides/slide6.xml" },
            a with { CurrentItem = null },
            a with { SlideIndex = 5 },
            a with { SlideIndex = null },
        ];

        foreach (ProgressInfo other in others)
        {
            Assert.AreNotEqual(a, other, other.ToString());
            Assert.IsTrue(a != other);
        }
    }

    [TestMethod]
    public void Equality_ItemTextIsComparedOrdinally()
    {
        ProgressInfo lower = Sample() with { CurrentItem = "slide1.xml" };
        ProgressInfo upper = Sample() with { CurrentItem = "SLIDE1.XML" };

        Assert.AreNotEqual(lower, upper);
    }

    [TestMethod]
    public void With_CopiesAndChangesOneMember()
    {
        ProgressInfo a = Sample();

        ProgressInfo b = a with { Fraction = 0.75 };

        Assert.AreEqual(0.5, a.Fraction);
        Assert.AreEqual(0.75, b.Fraction);
        Assert.AreEqual(a.CurrentItem, b.CurrentItem);
    }

    [TestMethod]
    public void Deconstruct_ReturnsTheMembersInDeclarationOrder()
    {
        (ProgressPhase phase, double fraction, long completed, long? total, ProgressUnit unit, string? item, int? slide) = Sample();

        Assert.AreEqual(ProgressPhase.Reading, phase);
        Assert.AreEqual(0.5, fraction);
        Assert.AreEqual(5L, completed);
        Assert.AreEqual(10L, total);
        Assert.AreEqual(ProgressUnit.Parts, unit);
        Assert.AreEqual("/ppt/slides/slide5.xml", item);
        Assert.AreEqual(4, slide);
    }

    // ---- JSON contract ----

    [TestMethod]
    public void Json_WebDefaultsWithStringEnums_WritesTheDocumentedMembers()
    {
        string json = JsonSerializer.Serialize(Sample(), s_web);

        Assert.AreEqual(
            """{"phase":"Reading","fraction":0.5,"completed":5,"total":10,"unit":"Parts","currentItem":"/ppt/slides/slide5.xml","slideIndex":4}""",
            json);
    }

    [TestMethod]
    public void Json_RoundTrip_ReproducesTheValue()
    {
        ProgressInfo[] values =
        [
            Sample(),
            new ProgressInfo(ProgressPhase.Opening, 0, 0, null, ProgressUnit.Bytes),
            new ProgressInfo(ProgressPhase.Importing, 1, 12, 12, ProgressUnit.Items, "deck.pptx"),
            new ProgressInfo(ProgressPhase.Rendering, 0.123456789012345, long.MaxValue, long.MaxValue, ProgressUnit.Pages, null, int.MaxValue),
            default,
        ];

        foreach (ProgressInfo value in values)
        {
            string json = JsonSerializer.Serialize(value, s_web);

            ProgressInfo back = JsonSerializer.Deserialize<ProgressInfo>(json, s_web);

            Assert.AreEqual(value, back, json);
        }
    }

    [TestMethod]
    public void Json_RoundTripWithNumericEnums_ReproducesTheValue()
    {
        ProgressInfo value = Sample();

        string json = JsonSerializer.Serialize(value);
        ProgressInfo back = JsonSerializer.Deserialize<ProgressInfo>(json);

        Assert.AreEqual(value, back);
        StringAssert.Contains(json, "\"Phase\":2", StringComparison.Ordinal);
        StringAssert.Contains(json, "\"Unit\":1", StringComparison.Ordinal);
    }

    [TestMethod]
    public void Json_NullMembers_AreWrittenAsNullAndReadBack()
    {
        var value = new ProgressInfo(ProgressPhase.Reading, 0.25, 1, null, ProgressUnit.Parts);

        string json = JsonSerializer.Serialize(value, s_web);

        Assert.AreEqual("""{"phase":"Reading","fraction":0.25,"completed":1,"total":null,"unit":"Parts","currentItem":null,"slideIndex":null}""", json);
        Assert.AreEqual(value, JsonSerializer.Deserialize<ProgressInfo>(json, s_web));
    }

    [TestMethod]
    public void Json_MissingOptionalMembers_ReadAsNull()
    {
        const string json = """{"phase":"Writing","fraction":0.5,"completed":2,"unit":"Slides"}""";

        ProgressInfo value = JsonSerializer.Deserialize<ProgressInfo>(json, s_web);

        Assert.AreEqual(new ProgressInfo(ProgressPhase.Writing, 0.5, 2, null, ProgressUnit.Slides), value);
    }

    [TestMethod]
    public void Json_Fraction_KeepsFullDoublePrecision()
    {
        double fraction = 1.0 / 3.0;
        var value = new ProgressInfo(ProgressPhase.Exporting, fraction, 1, 3, ProgressUnit.Pages);

        ProgressInfo back = JsonSerializer.Deserialize<ProgressInfo>(JsonSerializer.Serialize(value, s_web), s_web);

        Assert.AreEqual(fraction, back.Fraction);
    }
}
