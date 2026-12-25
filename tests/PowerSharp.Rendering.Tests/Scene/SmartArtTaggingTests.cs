// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Graphics;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Tags;
using PowerSharp.Graphics.Text;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Rendering.Tests.SmartArt;
using PowerSharp.SmartArt;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Scene;

/// <summary>The structure of a diagram for assistive technology (T18.23.04).</summary>
[TestClass]
[Requirement("RR-SMA-013")]
public sealed class SmartArtTaggingTests
{
    private static readonly RenderOptions s_tagged = new() { Structure = StructureMode.Tagged };

    [TestMethod]
    public void Frame_IsAFigureWithTheTextOfItsNodes()
    {
        using var deck = new SmartArtTestDeck();
        deck.Frame.AltText = "Three steps";

        string tags = StructureDump.Of(deck.Build(s_tagged).DisplayList, text: true);

        Assert.AreEqual("Sect title=\"Slide 1\"\n  Artifact Layout\n  Figure alt=\"Three steps\"\n    P [Alpha]\n    P [Beta]\n    P [Gamma]\n", tags);
    }

    [TestMethod]
    public void Nodes_AreReadInPreOrder()
    {
        // The shapes of an organization chart are drawn level by level.
        using var deck = new SmartArtTestDeck(SmartArtLayout.OrganizationChart, new SmartArtCreateOptions { Nodes = [new("A", [new("B", [new("C")]), new("D")])] });

        StructureTag[] tags = [.. deck.Build(s_tagged).DisplayList.Resources.Tags.AsSpan().ToArray().OfType<StructureTag>().Where(static tag => tag.Role == StructureRole.P)];

        Assert.HasCount(4, tags);
        StructureTag.RequireUniqueReadingOrder(tags);
    }

    [TestMethod]
    public void TextsOfOneNodeAndOfNone_HaveIndicesOfTheirOwn()
    {
        using var deck = new SmartArtTestDeck();
        SmartArtDrawingShape[] drawn = [.. deck.Draw().Shapes.Where(static shape => shape.Text is not null)];
        string beta = drawn[1].ModelId;
        deck.Diagram.LoadLater(() => new SmartArtDrawing([Shape("{X}", "None 1"), Shape(beta, "Beta 1"), Shape("{Y}", "None 2"), Shape(beta, "Beta 2"), Shape(drawn[0].ModelId, "Alpha")]));

        (string Text, StructureTag Tag)[] texts = ReadTexts(deck.Build(s_tagged).DisplayList);

        Assert.AreEqual(
            "Alpha, Beta 1, Beta 2, None 1, None 2",
            string.Join(", ", StructureTag.OrderSiblings(texts.Select(static text => text.Tag).ToArray()).Select(position => texts[position].Text)));

        SmartArtDrawingShape Shape(string modelId, string text)
        {
            PowerSharp.RichText.TextBody body = drawn[0].Text!.Clone();
            body.SetText(text);
            return new SmartArtDrawingShape(modelId, string.Empty, drawn[0].Properties.Copy(), drawn[0].Style!.Copy(), body);
        }
    }

    // The paragraphs in drawing order, each with all its words.
    private static (string Text, StructureTag Tag)[] ReadTexts(DisplayList list)
    {
        var texts = new List<(string Text, StructureTag Tag)>();
        foreach (Command command in list.Commands.ToArray())
        {
            if (command.Opcode == Opcode.BeginTag && list.Resources[command.AsBeginTag().Tag] is StructureTag { Role: StructureRole.P } tag)
            {
                texts.Add((string.Empty, tag));
            }
            else if (command.Opcode == Opcode.DrawGlyphRun)
            {
                (string text, StructureTag owner) = texts[^1];
                string run = ((GlyphRun)list.Resources.GlyphRuns[command.AsDrawGlyphRun(list.Payloads).GlyphRun]).SourceText!;
                texts[^1] = ((text.TrimEnd() + " " + run.Trim()).Trim(), owner);
            }
        }

        return [.. texts];
    }

    [TestMethod]
    public void DecorativeFrame_IsAnArtifact()
    {
        using var deck = new SmartArtTestDeck();
        deck.Frame.DeclaredDecorative = true;

        Assert.AreEqual("Sect title=\"Slide 1\"\n  Artifact Layout\n  Artifact Layout\n", StructureDump.Of(deck.Build(s_tagged).DisplayList));
    }
}
