// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.RichText;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Agent.Operations.Text;
/// <summary>The operation <c>setParagraphFormat</c> (FR-TXT-424).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TXT-424")]
public sealed class ParagraphFormatOperationTests
{
    [TestMethod]
    public void AWholeText_SavesTheBytesOfApplyParagraphFormat()
    {
        ApplyResult result = TextOps.Same(
            """
            { "ops": [ { "op": "setParagraphFormat", "target": "@B", "format": { "alignment": "justify", "marginLeft": "0.5in", "indent": "-18pt", "marginRight": 0,
              "lineSpacing": { "percent": 90 }, "spaceBefore": { "points": 6 }, "spaceAfter": { "percent": 20 }, "rtl": false, "eastAsianLineBreak": true, "latinLineBreak": false,
              "hangingPunctuation": true, "fontAlignment": "baseline", "defaultTabSize": "1in", "tabStops": [ { "position": "2in", "alignment": "decimal" }, { "position": "1in" } ] } } ] }
            """,
            static deck => TextOps.Body(deck).ApplyParagraphFormat(new ParagraphFormatPatch
            {
                Alignment = TextAlignment.Justify,
                MarginLeft = new Length(457_200),
                Indent = new Length(-228_600),
                MarginRight = Length.Zero,
                LineSpacing = TextSpacing.FromPercent(Ratio.FromPercent(90)),
                SpaceBefore = TextSpacing.FromPoints(Length.FromPoints(6)),
                SpaceAfter = TextSpacing.FromPercent(Ratio.FromPercent(20)),
                RightToLeft = false,
                EastAsianLineBreak = true,
                LatinLineBreak = false,
                HangingPunctuation = true,
                FontAlignment = FontAlignment.Baseline,
                DefaultTabSize = new Length(914_400),
                TabStops = [new TabStop(new Length(1_828_800), TabAlignment.Decimal), new TabStop(new Length(914_400), TabAlignment.Left)],
            }));

        Assert.HasCount(1, result.Operations[0].Changed);
    }

    [TestMethod]
    public void Paragraphs_AreChangedAlone()
    {
        _ = TextOps.Same(
            """{ "ops": [ { "op": "setParagraphFormat", "targets": [ "@B/text/para:0", "@B/text/para:2" ], "format": { "level": 2, "clear": [ "alignment" ] } } ] }""",
            static deck =>
            {
                foreach (int index in (int[])[0, 2])
                {
                    ParagraphProperties properties = TextOps.Body(deck).Paragraphs[index].Properties;
                    properties.Alignment = null;
                    properties.Level = 2;
                }
            });
    }

    [TestMethod]
    public void WrongRequests_SayWhatToDo()
    {
        const string Start = """{ "ops": [ { "op": "setParagraphFormat", "target": "@B", "format": """;
        _ = TextOps.Error(Start + "{ } } ] }", "PSA3805", "/format");
        _ = TextOps.Error(Start + "{ \"level\": 9 } } ] }", "PSA3806", "/format/level");
        _ = TextOps.Error(Start + "{ \"lineSpacing\": { \"percent\": 100, \"points\": 12 } } } ] }", "PSA3805", "/format/lineSpacing");
        _ = TextOps.Error(Start + "{ \"spaceAfter\": { \"points\": 1585 } } } ] }", "PSA3806", "/format/spaceAfter/points");
        _ = TextOps.Error(Start + "{ \"clear\": [ \"colour\" ] } } ] }", "PSA3806", "/format/clear/0");
        _ = TextOps.Error(Start + "{ \"marginLeft\": \"-1in\" } } ] }", "PSA3806", "/format/marginLeft");
        string stops = string.Join(", ", Enumerable.Range(1, 33).Select(static index => "{ \"position\": \"" + index + "in\" }"));
        OpError tabs = TextOps.TypedError(Start + "{ \"tabStops\": [ " + stops + " ] } } ] }", "PSA1108");
        StringAssert.Contains(tabs.Message, "33", StringComparison.Ordinal);
        _ = TextOps.Error("""{ "ops": [ { "op": "setParagraphFormat", "target": "@E", "format": { "level": 1 } } ] }""", "PSA3804", "/target");
        _ = TextOps.Error("""{ "ops": [ { "op": "setParagraphFormat", "format": { "level": 1 } } ] }""", "PSA3805", "/target");
    }
}
