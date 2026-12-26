// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.Rendering.SmartArt;
using PowerSharp.Rendering.SmartArt.TextFit;
using PowerSharp.Rendering.Tests.SmartArt.Oracle;
using PowerSharp.SmartArt;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.SmartArt.TextFit;

/// <summary>What the measurer concludes from other widths is what the text layout gives (NFR-SMA-003).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("NFR-SMA-003")]
public sealed class TextMeasurerTests
{
    private const string Text = """
        <layoutNode name="item"><alg type="tx"/><shape type="rect"/><presOf axis="desOrSelf" ptType="node"/></layoutNode>
        """;

    [TestMethod]
    [DataRow("Step number 12")]
    [DataRow("A longer text with several words, some of which are extraordinarily long")]
    [DataRow("Short|Another paragraph of the same shape|Third")]
    [DataRow("\u4E00\u4E8C\u4E09\u3001\u56DB\u4E94\u3002\u516D\u4E03 mixed \u516B\u4E5D")]
    public void ManyWidths_GiveWhatOneWidthGives(string text)
    {
        string[] parts = text.Split('|');
        using var diagram = new TestDiagram(
            "<layoutNode name=\"root\"><alg type=\"lin\"/><forEach axis=\"ch\" ptType=\"node\">" + Text + "</forEach></layoutNode>",
            [new SmartArtNodeSpec(parts[0], [.. parts.Skip(1).Select(static part => new SmartArtNodeSpec(part))])]);
        LayoutItem item = LayoutItem.Create(PresentationTreeBuilder.Build(diagram.Diagram.Data, diagram.Diagram.Definitions!.Layout!).Root!).Children[0];
        TextMeasurer many = Create();
        Random random = TestRandom.Create(nameof(ManyWidths_GiveWhatOneWidthGives) + text.Length);
        for (int i = 0; i < 300; i++)
        {
            float width = (float)((random.NextDouble() * 300) + 1);
            float size = (random.Next(3) * 7) + 10;

            (float height, bool broken) = many.Measure(item, width, size, size - 2);

            (float expected, bool isBroken) = Create().Measure(item, width, size, size - 2);
            Assert.AreEqual(isBroken, broken, $"width {width}, size {size}");
            if (!broken)
            {
                Assert.AreEqual(expected, height, $"width {width}, size {size}");
            }
        }

        TextMeasurer Create()
        {
            return new TextMeasurer(() => diagram.Fonts, null!, CancellationToken.None);
        }
    }
}
