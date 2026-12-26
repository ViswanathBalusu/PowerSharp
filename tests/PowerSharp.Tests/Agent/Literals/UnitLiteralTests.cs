// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Primitives;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Agent.Literals;

/// <summary>Length, angle and ratio literals (T04.10.01, FR-CORE-322 to FR-CORE-324, FR-CORE-341).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CORE-322")]
[Requirement("FR-CORE-323")]
[Requirement("FR-CORE-324")]
[Requirement("FR-CORE-341")]
public sealed class UnitLiteralTests
{
    private static readonly ReferenceDimension s_slideWidth = ReferenceDimension.Of(new Length(12_192_000));

    [TestMethod]
    [DataRow("914400", 914_400)]
    [DataRow("\"914400\"", 914_400)]
    [DataRow("\"914400emu\"", 914_400)]
    [DataRow("\"72pt\"", 914_400)]
    [DataRow("\"1in\"", 914_400)]
    [DataRow("\"2.5cm\"", 900_000)]
    [DataRow("\"10 mm\"", 360_000)]
    [DataRow("\"6pc\"", 914_400)]
    [DataRow("\"96PX\"", 914_400)]
    [DataRow("\"-1in\"", -914_400)]
    public void Length_EachForm_IsItsEmu(string json, long emu)
    {
        Assert.IsTrue(UnitLiterals.TryReadLength(Element(json), ReferenceDimension.None, out Length length, out ValueFailure? failure), failure?.Detail);
        Assert.AreEqual(emu, length.Emu);
    }

    [TestMethod]
    public void Length_Percent_NeedsAReferenceDimension()
    {
        Assert.IsTrue(UnitLiterals.TryReadLength(Element("\"50%\""), s_slideWidth, out Length half, out _));
        Assert.AreEqual(6_096_000, half.Emu);
        Assert.IsFalse(UnitLiterals.TryReadLength(Element("\"50%\""), ReferenceDimension.None, out _, out ValueFailure? failure));
        Assert.AreEqual("PSA0408", failure.Code);
    }

    [TestMethod]
    [DataRow("\"5 parsecs\"", "PSA0401", "position 2")]
    [DataRow("\"12,5pt\"", "PSA0401", "position 2")]
    [DataRow("1.5", "PSA0401", "not an integer")]
    [DataRow("true", "PSA0401", "not a boolean")]
    [DataRow("\"99999999999999999999pt\"", "PSA0407", "64 bits")]
    public void Length_Invalid_HasTheCodeAndSaysWhere(string json, string code, string part)
    {
        Assert.IsFalse(UnitLiterals.TryReadLength(Element(json), ReferenceDimension.None, out _, out ValueFailure? failure));
        Assert.AreEqual(code, failure.Code, failure.Detail);
        StringAssert.Contains(failure.Detail, part);
        Assert.IsGreaterThan(0, failure.Expected.Count);
    }

    [TestMethod]
    [DataRow("30", 1_800_000)]
    [DataRow("-45.5", -2_730_000)]
    [DataRow("\"30deg\"", 1_800_000)]
    [DataRow("\"0.25turn\"", 5_400_000)]
    [DataRow("\"3.14159265358979rad\"", 10_800_000)]
    public void Angle_EachForm_IsItsUnits(string json, int units)
    {
        Assert.IsTrue(UnitLiterals.TryReadAngle(Element(json), out Angle angle, out ValueFailure? failure), failure?.Detail);
        Assert.AreEqual(units, angle.Units);
    }

    [TestMethod]
    [DataRow("\"30 degrees\"", "PSA0402")]
    [DataRow("\"\"", "PSA0402")]
    [DataRow("[30]", "PSA0402")]
    [DataRow("1e9", "PSA0407")]
    [DataRow("\"99999999deg\"", "PSA0407")]
    public void Angle_Invalid_HasTheCode(string json, string code)
    {
        Assert.IsFalse(UnitLiterals.TryReadAngle(Element(json), out _, out ValueFailure? failure));
        Assert.AreEqual(code, failure.Code, failure.Detail);
    }

    [TestMethod]
    [DataRow("0.75", 75_000)]
    [DataRow("\"75%\"", 75_000)]
    [DataRow("1", 100_000)]
    [DataRow("\"12.5%\"", 12_500)]
    public void Ratio_NumberIsAFractionAndStringIsAPercent(string json, int units)
    {
        Assert.IsTrue(UnitLiterals.TryReadRatio(Element(json), "alpha", 0, 1, out Ratio ratio, out ValueFailure? failure), failure?.Detail);
        Assert.AreEqual(units, ratio.Units);
    }

    [TestMethod]
    [DataRow("75", "PSA0403")]
    [DataRow("\"0.75\"", "PSA0403")]
    [DataRow("\"75 %\"", "PSA0403")]
    [DataRow("-0.5", "PSA0407")]
    public void Ratio_Invalid_HasTheCode(string json, string code)
    {
        Assert.IsFalse(UnitLiterals.TryReadRatio(Element(json), "alpha", 0, 1, out _, out ValueFailure? failure));
        Assert.AreEqual(code, failure.Code, failure.Detail);
        if (json == "75")
        {
            StringAssert.Contains(failure.Hint, "\"75%\"");
        }
    }

    [TestMethod]
    public void EveryType_LongerThanTheCap_IsRejectedBeforeItIsParsed()
    {
        string text = new('1', 1025);
        Assert.IsFalse(UnitLiterals.TryParseLength(text, out _, out _, out ValueFailure? length));
        Assert.IsFalse(UnitLiterals.TryReadAngle(Element("\"" + text + "\""), out _, out ValueFailure? angle));
        Assert.IsFalse(UnitLiterals.TryReadRatio(Element("\"" + text + "\""), "alpha", 0, 1, out _, out ValueFailure? ratio));
        foreach (ValueFailure failure in new[] { length, angle, ratio })
        {
            Assert.AreEqual("PSA0410", failure.Code);
        }
    }

    [TestMethod]
    public void TextThatIsNotUnicode_IsAFailure()
    {
        JsonElement half = Element("\"\\ud8005pt\"");

        Assert.IsFalse(UnitLiterals.TryReadLength(half, ReferenceDimension.None, out _, out ValueFailure? length));
        Assert.IsFalse(UnitLiterals.TryReadAngle(half, out _, out ValueFailure? angle));
        Assert.IsFalse(UnitLiterals.TryReadRatio(half, "alpha", 0, 1, out _, out ValueFailure? ratio));
        Assert.AreEqual("PSA0401 PSA0402 PSA0403", length.Code + " " + angle.Code + " " + ratio.Code);
    }

    [TestMethod]
    public void GoodPath_AllocatesNothing()
    {
        _ = UnitLiterals.TryParseLength("2.5cm", out _, out _, out _);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++)
        {
            _ = UnitLiterals.TryParseLength("2.5cm", out _, out _, out _);
            _ = UnitLiterals.TryParseLength("50%", out _, out _, out _);
        }

        Assert.AreEqual(before, GC.GetAllocatedBytesForCurrentThread());
    }

    private static JsonElement Element(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.Clone();
    }
}
