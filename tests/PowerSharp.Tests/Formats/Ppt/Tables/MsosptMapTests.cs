// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats.Ppt.Tables;
using PowerSharp.RichText;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Ppt.Tables;

/// <summary>Table 5.4 (T22.10.01).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class MsosptMapTests
{
    // The preset or the text warp that PowerPoint wrote into a PPTX file for each shape type from 1 to 202; "cust" for a custom geometry.
    private const string Measured =
        """
        rect roundRect ellipse diamond triangle rtTriangle parallelogram cust
        hexagon octagon plus star5 rightArrow rightArrow homePlate cube
        wedgeRoundRectCallout star16 cust line plaque can cust rect
        rect rect rect rect rect rect rect straightConnector1
        bentConnector2 bentConnector3 bentConnector4 bentConnector5 curvedConnector2 curvedConnector3 curvedConnector4 curvedConnector5
        callout1 callout2 callout3 accentCallout1 accentCallout2 accentCallout3 borderCallout1 borderCallout2
        borderCallout3 accentBorderCallout1 accentBorderCallout2 accentBorderCallout3 ribbon ribbon2 chevron pentagon
        cust star8 star16 star32 wedgeRectCallout wedgeRoundRectCallout wedgeEllipseCallout wave
        foldedCorner leftArrow downArrow upArrow leftRightArrow upDownArrow irregularSeal1 irregularSeal2
        lightningBolt cust rect cust leftArrowCallout rightArrowCallout upArrowCallout downArrowCallout
        leftRightArrowCallout upDownArrowCallout cust bevel leftBracket rightBracket leftBrace rightBrace
        cust cust cust star24 cust notchedRightArrow cust smileyFace
        verticalScroll horizontalScroll cust cust cust curvedRightArrow curvedLeftArrow curvedUpArrow
        curvedDownArrow cloudCallout ellipseRibbon ellipseRibbon2 flowChartProcess flowChartDecision flowChartInputOutput flowChartPredefinedProcess
        flowChartInternalStorage flowChartDocument flowChartMultidocument flowChartTerminator flowChartPreparation flowChartManualInput flowChartManualOperation flowChartConnector
        flowChartPunchedCard flowChartPunchedTape flowChartSummingJunction flowChartOr flowChartCollate flowChartSort flowChartExtract flowChartMerge
        flowChartOfflineStorage flowChartOnlineStorage flowChartMagneticTape flowChartMagneticDisk flowChartMagneticDrum flowChartDisplay flowChartDelay textPlain
        textStop textTriangle textTriangleInverted textChevron textChevronInverted textRingInside textRingOutside textArchUp
        textArchDown textCircle textButton textArchUpPour textArchDownPour textCirclePour textButtonPour textCurveUp
        textCurveDown textCascadeUp textCascadeDown textWave1 textWave2 textDoubleWave1 textWave4 textInflate
        textDeflate textInflateBottom textDeflateBottom textInflateTop textDeflateTop textDeflateInflate textDeflateInflateDeflate textFadeRight
        textFadeLeft textFadeUp textFadeDown textSlantUp textSlantDown textCanUp textCanDown flowChartAlternateProcess
        flowChartOffpageConnector callout1 callout1 borderCallout1 borderCallout1 cust sun moon
        bracketPair bracePair star4 doubleWave actionButtonBlank actionButtonHome actionButtonHelp actionButtonInformation
        actionButtonForwardNext actionButtonBackPrevious actionButtonEnd actionButtonBeginning actionButtonReturn actionButtonDocument actionButtonSound actionButtonMovie
        rect rect
        """;

    [TestMethod]
    [Requirement("SR-PPT-041")]
    public void EveryValue_HasARow()
    {
        Assert.AreEqual(203, MsosptMap.Count);
        Assert.AreEqual(203, MsosptMap.Entries.Length);
        for (int i = 0; i < 203; i++)
        {
            Assert.AreEqual(i, MsosptMap.Entries[i].Value);
            Assert.IsNotEmpty(MsosptMap.Entries[i].Name);
        }

        Assert.AreEqual(PresetShape.Rectangle, MsosptMap.Get(203).Preset);
        Assert.IsFalse(MsosptMap.Get(0x0FFF).IsExact);
    }

    [TestMethod]
    [Requirement("SR-PPT-041")]
    public void Rows_AreTheOnesOfPowerPoint()
    {
        string[] tokens = Measured.Split((char[])[' ', '\n', '\r'], StringSplitOptions.RemoveEmptyEntries);
        Assert.HasCount(202, tokens);
        for (ushort value = 1; value <= 202; value++)
        {
            MsosptEntry entry = MsosptMap.Get(value);
            string token = tokens[value - 1];
            string actual = entry switch
            {
                { Kind: MsosptKind.Legacy } => "cust",
                { Warp: TextWarpPreset warp } => char.ToLowerInvariant(warp.ToString()[0]) + warp.ToString()[1..],
                _ => PresetShapeTokens.ToToken(entry.Preset!.Value),
            };
            Assert.AreEqual(token, actual.StartsWith("text", StringComparison.Ordinal) || !token.StartsWith("text", StringComparison.Ordinal) ? actual : "text" + char.ToUpperInvariant(actual[0]) + actual[1..], $"MSOSPT {value}");
        }
    }

    [TestMethod]
    [Requirement("SR-PPT-041")]
    public void ReverseLookup_InvertsTheExactRowsOnly()
    {
        int exact = 0;
        foreach (MsosptEntry entry in MsosptMap.Entries)
        {
            if (entry.Warp is TextWarpPreset warp)
            {
                Assert.AreEqual(entry.IsExact, MsosptMap.TryGetValue(warp, out ushort value) && value == entry.Value, entry.Name);
            }
            else if (entry.Preset is PresetShape preset && entry.Kind != MsosptKind.TextBox)
            {
                Assert.AreEqual(entry.IsExact, MsosptMap.TryGetValue(preset, out ushort value) && value == entry.Value, entry.Name);
            }

            exact += entry.IsExact ? 1 : 0;
        }

        Assert.IsGreaterThan(140, exact);
        Assert.IsFalse(MsosptMap.TryGetValue(PresetShape.Trapezoid, out _), "The trapezoid of the binary format is wide at the top.");
    }

    [TestMethod]
    [Requirement("SR-PPT-041")]
    public void EvidenceDeck_IsNamed()
    {
        Assert.AreEqual("ppt-shape-types.ppt", MsosptMap.EvidenceDeck);
    }
}
