// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Equations;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Equations;

/// <summary>Tests of the OMML enumerations, their token tables and <see cref="MathBreak"/> (T19.01.01, FR-MTH-003, IR-MTH-001, chapter 19 section 3.3).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-MTH-003")]
[Requirement("IR-MTH-001")]
public sealed class MathEnumTests
{
    // ---- Every enumeration: members, tokens, Unknown ----

    [TestMethod]
    public void MathJustification_TokensRoundTrip()
    {
        AssertTable(
            MathTokens.Justifications,
            [(MathJustification.Left, "left"), (MathJustification.Right, "right"), (MathJustification.Center, "center"), (MathJustification.CenterGroup, "centerGroup")],
            MathJustification.Unknown);
    }

    [TestMethod]
    public void MathFractionKind_TokensRoundTrip()
    {
        AssertTable(
            MathTokens.FractionKinds,
            [(MathFractionKind.Bar, "bar"), (MathFractionKind.Skewed, "skw"), (MathFractionKind.Linear, "lin"), (MathFractionKind.NoBar, "noBar")],
            MathFractionKind.Unknown);
    }

    [TestMethod]
    public void MathDelimiterShape_TokensRoundTrip()
    {
        AssertTable(
            MathTokens.DelimiterShapes,
            [(MathDelimiterShape.Centered, "centered"), (MathDelimiterShape.Match, "match")],
            MathDelimiterShape.Unknown);
    }

    [TestMethod]
    public void MathLimitLocation_TokensRoundTrip()
    {
        AssertTable(
            MathTokens.LimitLocations,
            [(MathLimitLocation.UnderOver, "undOvr"), (MathLimitLocation.SubSuperscript, "subSup")],
            MathLimitLocation.Unknown);
    }

    [TestMethod]
    public void MathVerticalPosition_TokensRoundTrip()
    {
        AssertTable(
            MathTokens.VerticalPositions,
            [(MathVerticalPosition.Top, "top"), (MathVerticalPosition.Bottom, "bot")],
            MathVerticalPosition.Unknown);
    }

    [TestMethod]
    public void MathVerticalAlignment_TokensRoundTrip()
    {
        AssertTable(
            MathTokens.VerticalAlignments,
            [(MathVerticalAlignment.Top, "top"), (MathVerticalAlignment.Center, "center"), (MathVerticalAlignment.Bottom, "bot")],
            MathVerticalAlignment.Unknown);
    }

    [TestMethod]
    public void MathHorizontalAlignment_TokensRoundTrip()
    {
        AssertTable(
            MathTokens.HorizontalAlignments,
            [(MathHorizontalAlignment.Left, "left"), (MathHorizontalAlignment.Center, "center"), (MathHorizontalAlignment.Right, "right")],
            MathHorizontalAlignment.Unknown);
    }

    [TestMethod]
    public void MathSpacingRule_TokensAreTheSchemaIntegers()
    {
        AssertTable(
            MathTokens.SpacingRules,
            [
                (MathSpacingRule.Single, "0"),
                (MathSpacingRule.OneAndHalf, "1"),
                (MathSpacingRule.Double, "2"),
                (MathSpacingRule.Exactly, "3"),
                (MathSpacingRule.Multiple, "4"),
            ],
            MathSpacingRule.Unknown);
    }

    [TestMethod]
    public void MathScript_TokensRoundTrip()
    {
        AssertTable(
            MathTokens.Scripts,
            [
                (MathScript.Roman, "roman"),
                (MathScript.Script, "script"),
                (MathScript.Fraktur, "fraktur"),
                (MathScript.DoubleStruck, "double-struck"),
                (MathScript.SansSerif, "sans-serif"),
                (MathScript.Monospace, "monospace"),
            ],
            MathScript.Unknown);
    }

    [TestMethod]
    public void MathStyle_TokensRoundTrip()
    {
        AssertTable(
            MathTokens.Styles,
            [(MathStyle.Plain, "p"), (MathStyle.Bold, "b"), (MathStyle.Italic, "i"), (MathStyle.BoldItalic, "bi")],
            MathStyle.Unknown);
    }

    // ---- Schema defaults sit on the first member where the schema default is that member ----

    [TestMethod]
    public void SchemaDefaults_AreTheDocumentedMembers()
    {
        Assert.AreEqual(MathFractionKind.Bar, MathTokens.FractionKinds.Parse("bar"));
        Assert.AreEqual(MathDelimiterShape.Centered, MathTokens.DelimiterShapes.Parse("centered"));
        Assert.AreEqual(MathVerticalAlignment.Center, MathTokens.VerticalAlignments.Parse("center"));
        Assert.AreEqual(MathHorizontalAlignment.Center, MathTokens.HorizontalAlignments.Parse("center"));
    }

    // ---- Unknown handling ----

    [TestMethod]
    public void Parse_DifferentCaseOrWhitespaceOrEmpty_IsUnknown()
    {
        Assert.AreEqual(MathJustification.Unknown, MathTokens.Justifications.Parse("centergroup"));
        Assert.AreEqual(MathJustification.Unknown, MathTokens.Justifications.Parse("CenterGroup"));
        Assert.AreEqual(MathStyle.Unknown, MathTokens.Styles.Parse(" p"));
        Assert.AreEqual(MathStyle.Unknown, MathTokens.Styles.Parse(string.Empty));
        Assert.AreEqual(MathSpacingRule.Unknown, MathTokens.SpacingRules.Parse("5"));
        Assert.AreEqual(MathSpacingRule.Unknown, MathTokens.SpacingRules.Parse("01"));
        Assert.AreEqual(MathScript.Unknown, MathTokens.Scripts.Parse("double_struck"));
    }

    [TestMethod]
    public void TryParse_UnknownToken_ReturnsFalseAndUnknown()
    {
        Assert.IsFalse(MathTokens.FractionKinds.TryParse("diagonal", out MathFractionKind kind));
        Assert.AreEqual(MathFractionKind.Unknown, kind);
        Assert.IsTrue(MathTokens.FractionKinds.TryParse("lin", out kind));
        Assert.AreEqual(MathFractionKind.Linear, kind);
    }

    [TestMethod]
    public void Parse_NullToken_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => MathTokens.Styles.Parse(null!));
        Assert.Throws<ArgumentNullException>(() => MathTokens.Styles.TryParse(null!, out _));
    }

    [TestMethod]
    public void ToToken_UnknownOrUndefinedValue_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => MathTokens.Scripts.ToToken(MathScript.Unknown));
        Assert.Throws<ArgumentOutOfRangeException>(() => MathTokens.Scripts.ToToken((MathScript)99));
        Assert.Throws<ArgumentOutOfRangeException>(() => MathTokens.Scripts.ToToken((MathScript)(-1)));
    }

    [TestMethod]
    public void IsKnown_IsFalseForUnknownAndForUndefinedValues()
    {
        Assert.IsTrue(MathTokens.Styles.IsKnown(MathStyle.BoldItalic));
        Assert.IsFalse(MathTokens.Styles.IsKnown(MathStyle.Unknown));
        Assert.IsFalse(MathTokens.Styles.IsKnown((MathStyle)99));
        Assert.IsFalse(MathTokens.Styles.IsUnknown((MathStyle)99));
    }

    [TestMethod]
    public void EveryEnumeration_EndsWithUnknownAfterTheTokens()
    {
        Assert.AreEqual(4, MathTokens.Justifications.Count);
        Assert.AreEqual((int)MathJustification.Unknown, MathTokens.Justifications.Count);
        Assert.AreEqual((int)MathFractionKind.Unknown, MathTokens.FractionKinds.Count);
        Assert.AreEqual((int)MathDelimiterShape.Unknown, MathTokens.DelimiterShapes.Count);
        Assert.AreEqual((int)MathLimitLocation.Unknown, MathTokens.LimitLocations.Count);
        Assert.AreEqual((int)MathVerticalPosition.Unknown, MathTokens.VerticalPositions.Count);
        Assert.AreEqual((int)MathVerticalAlignment.Unknown, MathTokens.VerticalAlignments.Count);
        Assert.AreEqual((int)MathHorizontalAlignment.Unknown, MathTokens.HorizontalAlignments.Count);
        Assert.AreEqual((int)MathSpacingRule.Unknown, MathTokens.SpacingRules.Count);
        Assert.AreEqual((int)MathScript.Unknown, MathTokens.Scripts.Count);
        Assert.AreEqual((int)MathStyle.Unknown, MathTokens.Styles.Count);
    }

    // ---- MathBreak ----

    [TestMethod]
    public void MathBreak_AbsentAlignAt_IsNull()
    {
        MathBreak value = new(null);

        Assert.IsNull(value.AlignAt);
        Assert.AreEqual(new MathBreak(null), value);
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(128)]
    [DataRow(255)]
    public void MathBreak_AlignAtInRange_IsKept(int alignAt)
    {
        MathBreak value = new(alignAt);

        Assert.AreEqual(alignAt, value.AlignAt);
    }

    [TestMethod]
    [DataRow(int.MinValue)]
    [DataRow(-1)]
    [DataRow(0)]
    [DataRow(256)]
    [DataRow(int.MaxValue)]
    public void MathBreak_AlignAtOutOfRange_Throws(int alignAt)
    {
        ArgumentOutOfRangeException exception = Assert.Throws<ArgumentOutOfRangeException>(() => new MathBreak(alignAt));

        Assert.AreEqual("alignAt", exception.ParamName);
    }

    [TestMethod]
    public void MathBreak_RangeConstants_AreTheSchemaBounds()
    {
        Assert.AreEqual(1, MathBreak.MinimumAlignAt);
        Assert.AreEqual(255, MathBreak.MaximumAlignAt);
    }

    [TestMethod]
    public void MathBreak_HasValueEqualityAndDeconstructs()
    {
        MathBreak a = new(7);
        MathBreak b = new(7);

        Assert.AreEqual(a, b);
        Assert.AreEqual(a.GetHashCode(), b.GetHashCode());
        Assert.AreNotEqual(a, new MathBreak(8));
        Assert.AreNotEqual(a, new MathBreak(null));
        a.Deconstruct(out int? alignAt);
        Assert.AreEqual(7, alignAt);
    }

    [TestMethod]
    public void MathBreak_CopyWithEmptyWithExpression_KeepsTheValue()
    {
        MathBreak copy = new MathBreak(5) with { };

        Assert.AreEqual(5, copy.AlignAt);
    }

    private static void AssertTable<TEnum>(MathTokenTable<TEnum> table, (TEnum Member, string Token)[] expected, TEnum unknown)
        where TEnum : unmanaged, Enum
    {
        Assert.AreEqual(expected.Length, table.Count);
        Assert.AreEqual(unknown, table.Unknown);
        Assert.IsTrue(table.IsUnknown(unknown));
        Assert.IsFalse(table.IsKnown(unknown));
        Assert.AreEqual(expected.Length, Convert.ToInt32(unknown, CultureInfo.InvariantCulture), "Unknown follows the last token.");

        HashSet<string> tokens = [];
        for (int i = 0; i < expected.Length; i++)
        {
            (TEnum member, string token) = expected[i];
            Assert.AreEqual(i, Convert.ToInt32(member, CultureInfo.InvariantCulture), "Members are numbered in token order: " + token);
            Assert.IsTrue(table.IsKnown(member), token);
            Assert.IsFalse(table.IsUnknown(member), token);
            Assert.AreEqual(token, table.ToToken(member), token);
            Assert.AreEqual(member, table.Parse(token), token);
            Assert.IsTrue(table.TryParse(token, out TEnum parsed), token);
            Assert.AreEqual(member, parsed, token);
            Assert.IsTrue(tokens.Add(token), "Duplicate token " + token);
        }

        Assert.AreEqual(expected.Length + 1, Enum.GetValues<TEnum>().Length, "Every member has a token except Unknown.");
        Assert.AreEqual(unknown, table.Parse("not-a-token"));
    }
}
