// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Primitives;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Agent.Literals;

/// <summary>One failing input per literal code, with the pointer, what is expected and the hint (T04.10.04, FR-CORE-326).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CORE-326")]
public sealed class LiteralErrorTests
{
    [TestMethod]
    public void EachCode_IsRegisteredAndCarriesExpectedAndHint()
    {
        Check("PSA0401", Read(json => (UnitLiterals.TryReadLength(json, ReferenceDimension.None, out _, out ValueFailure? f), f), "\"wide\""));
        Check("PSA0402", Read(json => (UnitLiterals.TryReadAngle(json, out _, out ValueFailure? f), f), "\"askew\""));
        Check("PSA0403", Read(json => (UnitLiterals.TryReadRatio(json, "alpha", 0, 1, out _, out ValueFailure? f), f), "75"));
        Check("PSA0404", Color("#12"));
        Check("PSA0405", Color("cornflowerblu"));
        Check("PSA0406", LiteralErrors.MissingSlot("accent7", ["accent1", "accent2"]));
        Check("PSA0407", Read(json => (UnitLiterals.TryReadRatio(json, "alpha", 0, 1, out _, out ValueFailure? f), f), "-1"));
        Check("PSA0408", Read(json => (UnitLiterals.TryReadLength(json, ReferenceDimension.None, out _, out ValueFailure? f), f), "\"5%\""));
        Check("PSA0409", Color("accent1 lumMod(a)"));
        Check("PSA0410", Color(new string('a', 1025)));
    }

    [TestMethod]
    public void UnknownName_SuggestsTheNearestPreset()
    {
        ValueFailure failure = Color("cornflowerblu");

        CollectionAssert.Contains(failure.Expected.ToArray(), "cornflowerBlue");
        Assert.IsLessThanOrEqualTo(3, failure.Expected.Count);
        StringAssert.Contains(failure.Detail, "cornflowerBlue");
    }

    private static void Check(string code, ValueFailure failure)
    {
        Assert.AreEqual(code, failure.Code, failure.Detail);
        Assert.IsTrue(PsaCodes.TryGet(code, out _), code);
        Assert.IsGreaterThan(0, failure.Expected.Count, code);
        Assert.IsFalse(string.IsNullOrWhiteSpace(failure.Hint), code);
    }

    private static ValueFailure Color(string text)
    {
        Assert.IsFalse(ColorLiteralParser.TryParse(text, out _, out ValueFailure? failure));
        return failure;
    }

    private static ValueFailure Read(Func<JsonElement, (bool Read, ValueFailure? Failure)> read, string json)
    {
        using var document = JsonDocument.Parse(json);
        (bool succeeded, ValueFailure? failure) = read(document.RootElement);
        Assert.IsFalse(succeeded);
        Assert.IsNotNull(failure);
        return failure;
    }
}
