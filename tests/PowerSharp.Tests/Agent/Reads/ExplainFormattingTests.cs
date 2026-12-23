// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using System.Text.Json;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Reads;
using PowerSharp.Testing;
using static PowerSharp.Tests.RichText.EditFixture;

namespace PowerSharp.Tests.Agent.Reads;

[TestClass]
public sealed class ExplainFormattingTests
{
    [TestMethod]
    [Requirement("FR-TXT-460")]
    public void RunsParagraphsAndBodiesExplainTheirValuesWithoutAChange()
    {
        using Presentation deck = LoadDeck("<a:p><a:pPr algn=\"ctr\"/><a:r><a:rPr sz=\"2400\"/><a:t>x</a:t></a:r></a:p>");
        long version = deck.Version;

        JsonElement size = Property(deck.ExplainFormatting(ElementRef.Parse("slide:256/shape:2/text/para:0/run:0")), "Size", "size");
        JsonElement alignment = Property(deck.ExplainFormatting(ElementRef.Parse("slide:256/shape:2/text/para:0")), "Alignment", "alignment");
        string body = deck.ExplainFormatting(ElementRef.Parse("slide:256/shape:2/text"));

        // The run declares 24 pt itself and the paragraph declares its alignment; the body declares nothing.
        Assert.Contains("24", size.ToString());
        Assert.AreEqual("Declared", size.GetProperty("source").GetString());
        Assert.Contains("ctr", alignment.ToString().ToLowerInvariant().Replace("center", "ctr", StringComparison.Ordinal));
        Assert.Contains("\"ref\":\"slide:256/shape:2/text\"", body);
        Assert.AreEqual(version, deck.Version);
        _ = Assert.ThrowsExactly<ArgumentException>(() => deck.ExplainFormatting(ElementRef.Parse("slide:256")));
    }

    private static JsonElement Property(string json, params string[] names)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.GetProperty("properties").EnumerateArray()
            .First(entry => names.Contains(entry.GetProperty("property").ToString(), StringComparer.Ordinal)).Clone();
    }
}
