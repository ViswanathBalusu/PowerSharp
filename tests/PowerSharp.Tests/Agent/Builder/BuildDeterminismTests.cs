// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Builder;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Agent.Builder;

/// <summary>The build report, and equal bytes for equal outlines (T38.08.07).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIX-070")]
public sealed class BuildDeterminismTests
{
    [TestMethod]
    [DataRow("short")]
    [DataRow("long")]
    [DataRow("table")]
    [Requirement("FR-AIX-036")]
    public void RepeatedBuilds_GiveTheSameBytesAndReport(string name)
    {
        (byte[] first, string firstReport) = Build(name);
        (byte[] second, string secondReport) = Build(name);
        Assert.IsTrue(first.AsSpan().SequenceEqual(second));
        Assert.AreEqual(firstReport, secondReport);
    }

    [TestMethod]
    [DataRow("short")]
    [DataRow("long")]
    [DataRow("table")]
    public void TheReport_LeadsFromEveryItemToItsElements(string name)
    {
        DeckBuildResult result = DeckBuilder.Build(DeckOutline.FromJson(OutlineCorpus.Get(name)));
        using Presentation deck = result.Presentation!;
        using var outline = JsonDocument.Parse(OutlineCorpus.Get(name));
        Assert.HasCount(deck.Slides.Count, result.Report.Slides.SelectMany(static slide => slide.Slides));
        foreach (SlideBuildReport slide in result.Report.Slides)
        {
            Assert.IsTrue(Has(outline.RootElement, slide.Item), slide.Item);
            foreach (BuiltSlide built in slide.Slides)
            {
                Assert.IsTrue(Exists(built.Ref, deck));
                Assert.IsNotEmpty(built.Layouts);
                foreach (BuiltElement element in built.Elements)
                {
                    Assert.IsTrue(Has(outline.RootElement, element.Item), element.Item);
                    Assert.IsTrue(Exists(element.Ref, deck), element.Item);
                }
            }
        }
    }

    [TestMethod]
    public void TheJson_HasTheMembersOfTheReport()
    {
        DeckBuildResult result = DeckBuilder.Build(DeckOutline.FromJson(OutlineCorpus.Get("long")));
        using Presentation deck = result.Presentation!;
        using var json = JsonDocument.Parse(result.Report.ToJson());
        JsonElement slide = json.RootElement.GetProperty("slides")[2];
        Assert.AreEqual("bullets", slide.GetProperty("kind").GetString());
        Assert.AreEqual("split", slide.GetProperty("slides")[0].GetProperty("overflow")[0].GetProperty("step").GetString());
        Assert.StartsWith("slide:", slide.GetProperty("slides")[0].GetProperty("ref").GetString());
        Assert.AreEqual(JsonValueKind.Object, json.RootElement.GetProperty("lint").ValueKind);
    }

    private static (byte[] Bytes, string Report) Build(string name)
    {
        DeckBuildResult result = DeckBuilder.Build(DeckOutline.FromJson(OutlineCorpus.Get(name)));
        using Presentation deck = result.Presentation!;
        using var stream = new MemoryStream();
        deck.Save(stream, DocumentFormat.Pptx, new SaveOptions { TimeProvider = new FixedClock() });
        return (stream.ToArray(), result.Report.ToJson());
    }

    private static bool Exists(ElementRef target, Presentation deck)
    {
        return target.Resolve(deck).Succeeded;
    }

    private static bool Has(JsonElement root, string pointer)
    {
        JsonElement at = root;
        foreach (string part in pointer.Split('/').Skip(1))
        {
            if (at.ValueKind == JsonValueKind.Array)
            {
                at = at[int.Parse(part, System.Globalization.CultureInfo.InvariantCulture)];
            }
            else if (!at.TryGetProperty(part, out at))
            {
                return false;
            }
        }

        return true;
    }

    private sealed class FixedClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow()
        {
            return new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero);
        }
    }
}
