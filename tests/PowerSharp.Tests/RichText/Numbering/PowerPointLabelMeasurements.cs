// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.RichText;

namespace PowerSharp.Tests.RichText.Numbering;

/// <summary>
/// Labels measured in PowerPoint 16.0 build 20625 (Office Home &amp; Business 2019 retail, 32-bit), 2026-12-21, for T11.06.03 and
/// T11.06.04. Method: one paragraph per value in a text box, <c>Bullet.Type = 2</c>, <c>Bullet.Style = i</c>,
/// <c>Bullet.StartValue = value</c>, run language en-US, slide exported as EMF and the strings of its
/// <c>EMR_EXTTEXTOUTW</c> records read. Arabic letters come as glyph indices; they were identified by exporting each letter alone.
/// </summary>
/// <remarks>
/// <para>Measured for values 1..60 and more of the alphabetic schemes, and for 49 values from 1 to 32767 of the others.</para>
/// <para>
/// Where PowerPoint differs from the CSS styles it is followed, in <see cref="NumberingDeviations"/>. The recorded decks of
/// T11.06.03 and T11.06.04 are compared by the conformance tests NumberingReferenceTests and NumberingLabelReferenceTests.
/// </para>
/// </remarks>
[TestClass]
public sealed class PowerPointLabelMeasurements
{
    [TestMethod]
    [DataRow(AutoNumberScheme.AlphaLcPeriod, 27, "aa.")]
    [DataRow(AutoNumberScheme.AlphaUcParenBoth, 780, "(ZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZ)")]
    [DataRow(AutoNumberScheme.RomanLcPeriod, 4000, "mmmm.")]
    [DataRow(AutoNumberScheme.RomanUcParenR, 10001, "MMMMMMMMMMI)")]
    [DataRow(AutoNumberScheme.ArabicDbPeriod, 100, "１００．")]
    [DataRow(AutoNumberScheme.CircleNumDbPlain, 20, "⑳")]
    [DataRow(AutoNumberScheme.Ea1ChsPeriod, 21, "二十一.")]
    [DataRow(AutoNumberScheme.Ea1ChtPlain, 19, "十九")]
    [DataRow(AutoNumberScheme.Ea1JpnChsDbPeriod, 9, "九．")]
    [DataRow(AutoNumberScheme.Ea1JpnKorPeriod, 2, "二.")]
    [DataRow(AutoNumberScheme.Arabic1Minus, 10, "ر-")]
    [DataRow(AutoNumberScheme.Arabic1Minus, 28, "ي-")]
    [DataRow(AutoNumberScheme.Arabic2Minus, 10, "ي-")]
    [DataRow(AutoNumberScheme.Arabic2Minus, 26, "ض-")]
    [DataRow(AutoNumberScheme.Hebrew2Minus, 22, "ת-")]
    [DataRow(AutoNumberScheme.ThaiAlphaPeriod, 41, "ฮ.")]
    [DataRow(AutoNumberScheme.ThaiAlphaPeriod, 780, "กกกกกกกกกกกกกกกกกกกก.")]
    [DataRow(AutoNumberScheme.ThaiNumParenBoth, 32767, "(๓๒๗๖๗)")]
    [DataRow(AutoNumberScheme.HindiNumParenR, 10100, "१०१००)")]
    [DataRow(AutoNumberScheme.Ea1ChtPeriod, 20, "二○.")]
    [DataRow(AutoNumberScheme.Ea1ChsPlain, 100, "一○○")]
    [DataRow(AutoNumberScheme.Arabic2Minus, 27, "غ-")]
    [DataRow(AutoNumberScheme.Hebrew2Minus, 45, "תתא-")]
    [DataRow(AutoNumberScheme.Hebrew2Minus, 399, "ז-")]
    [DataRow(AutoNumberScheme.HindiAlphaPeriod, 29, "ऑऑ.")]
    public void Formatter_AgreesWithPowerPoint(AutoNumberScheme scheme, int value, string label)
    {
        Assert.AreEqual(label, AutoNumberFormatter.Format(scheme, value));
    }
}
