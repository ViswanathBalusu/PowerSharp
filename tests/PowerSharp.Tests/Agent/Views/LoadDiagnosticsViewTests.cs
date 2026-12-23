// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Shapes;
using static PowerSharp.Tests.Shapes.ShapeDeck;

namespace PowerSharp.Tests.Agent.Views;

/// <summary>Tests of the load diagnostics of a presentation and of <c>loadDiagnostics</c> in DeckView (T05.07.02).</summary>
[TestClass]
public sealed partial class LoadDiagnosticsViewTests
{
    [TestMethod]
    public void Full_ListsEveryRepairOfTheLoad_MostSevereFirstThenByCode()
    {
        using var presentation = Presentation.Load(new MemoryStream(DamagedDeck()), new LoadOptions { Format = DocumentFormat.Pptx });

        DiagnosticSummary summary = presentation.LoadDiagnostics;
        using var json = JsonDocument.Parse(presentation.Describe(new DescribeOptions(DetailLevel.Full)).ToJson());
        JsonElement[] entries = [.. Field(json.RootElement, "loadDiagnostics")!.Value.EnumerateArray()];
        string listed = string.Join(";", entries.Select(static entry => entry.GetProperty("code").GetString() + " " + entry.GetProperty("severity").GetString() + " " + entry.GetProperty("count").GetInt32()));

        Assert.IsGreaterThanOrEqualTo(3, entries.Length, listed);
        string expected = string.Join(";", summary.Entries
            .OrderByDescending(static entry => entry.Severity)
            .ThenBy(static entry => entry.Code.ToString(), StringComparer.Ordinal)
            .Select(static entry => $"{entry.Code} {entry.Severity.ToString().ToLowerInvariant()} {entry.Count}"));
        Assert.AreEqual(expected, listed);
        Assert.IsTrue(entries.All(static entry => entry.GetProperty("message").GetString()!.Length > 0));
    }

    [TestMethod]
    public void BelowFull_AndForANewDeck_ThereIsNoField()
    {
        using var presentation = Presentation.Load(new MemoryStream(DamagedDeck()), new LoadOptions { Format = DocumentFormat.Pptx });
        using var created = Presentation.Create();

        Assert.IsFalse(presentation.Describe(new DescribeOptions(DetailLevel.Style)).ToJson().Contains("loadDiagnostics", StringComparison.Ordinal));
        Assert.IsFalse(created.Describe(new DescribeOptions(DetailLevel.Full)).ToJson().Contains("loadDiagnostics", StringComparison.Ordinal));
        Assert.AreEqual(0, created.LoadDiagnostics.Entries.Count);
    }

    private static JsonElement? Field(JsonElement element, string name)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            foreach (JsonProperty property in element.EnumerateObject())
            {
                if (property.Name == name)
                {
                    return property.Value;
                }

                if (Field(property.Value, name) is { } nested)
                {
                    return nested;
                }
            }
        }

        return null;
    }

    // Three kinds of damage: a repeated shape id, a flag that is not a boolean and a coordinate that is not a number.
    private static byte[] DamagedDeck()
    {
        using var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Layouts[6]);
        _ = slide.Shapes.Shapes.AddTextBox(Box(0, 0, 1000000, 500000), "one");
        _ = slide.Shapes.Shapes.AddTextBox(Box(0, 600000, 1000000, 500000), "two");
        using var saved = new MemoryStream();
        presentation.Save(saved, DocumentFormat.Pptx);

        using var buffer = new MemoryStream();
        buffer.Write(saved.ToArray());
        using (var archive = new ZipArchive(buffer, ZipArchiveMode.Update, leaveOpen: true))
        {
            ZipArchiveEntry entry = archive.GetEntry("ppt/slides/slide1.xml")!;
            string xml;
            using (var reader = new StreamReader(entry.Open()))
            {
                xml = reader.ReadToEnd();
            }

            string[] ids = [.. ShapeId().Matches(xml).Select(static match => match.Value)];
            xml = xml.Replace(ids[^1], ids[^2], StringComparison.Ordinal);
            xml = xml.Replace("name=\"", "hidden=\"maybe\" name=\"", StringComparison.Ordinal);
            xml = xml.Replace("y=\"600000\"", "y=\"abc\"", StringComparison.Ordinal);
            entry.Delete();
            using var writer = new StreamWriter(archive.CreateEntry("ppt/slides/slide1.xml").Open(), new UTF8Encoding(false));
            writer.Write(xml);
        }

        return buffer.ToArray();
    }

    [GeneratedRegex("cNvPr id=\"[0-9]+\"")]
    private static partial Regex ShapeId();
}
