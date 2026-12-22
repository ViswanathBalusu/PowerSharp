// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text.Json;
using PowerSharp.Rendering.Tests.Text;
using PowerSharp.SmartArt;
using PowerSharp.Tests.Diagnostics;

namespace PowerSharp.Rendering.Tests.SmartArt.Library;

/// <summary>
/// Compares what the presentation tree builder makes of a layout of the library with the shapes that PowerPoint drew for the same nodes
/// (corpus/smartart/oracle/README.md): how many shapes there are, their style labels, geometries and texts. The positions follow when the layout algorithms
/// exist (S18.12 to S18.14); that the definitions give them was checked in PowerPoint with tools/SmartArtIdentity/LayoutOracle.cs.
/// </summary>
internal static class LayoutOracle
{
    public static IEnumerable<object[]> Cases(string family, string layout)
    {
        using JsonDocument document = Read(family, layout);
        return [.. document.RootElement.GetProperty("cases").EnumerateArray().Select(static test => new object[] { test.GetProperty("name").GetString()! })];
    }

    public static void Check(string family, SmartArtLayout layout, string name)
    {
        using JsonDocument document = Read(family, layout.ToString());
        JsonElement test = document.RootElement.GetProperty("cases").EnumerateArray().Single(test => test.GetProperty("name").GetString() == name);
        Assert.IsTrue(SmartArtLibrary.BuiltIn.TryGetLayout(layout, out LayoutDefinition? definition));
        Assert.AreEqual(document.RootElement.GetProperty("uniqueId").GetString(), definition.UniqueId);

        using var deck = new FitTestDeck();
        var frame = new SmartArtFrame();
        deck.Slide.Shapes.Shapes.Add(frame);
        SmartArtDiagram diagram = frame.Diagram;
        diagram.Data.PointList.Items.AttachLastForRead(new SmartArtPoint("{00000000-0000-4000-8000-000000000001}", PointType.Document));
        diagram.Definitions = new SmartArtDefinitions(() => definition, static () => null, static () => null);
        diagram.SetNodes([.. test.GetProperty("nodes").EnumerateArray().Select(Node)]);
        Assert.IsTrue(diagram.RebuildPresentation());
        if (test.TryGetProperty("branch", out JsonElement branch))
        {
            // Two passes, as in PowerPoint: the first makes the point that keeps the branch style.
            SmartArtNode node = diagram.GetAllNodes()[branch.GetProperty("node").GetInt32() - 1];
            PointLayoutVariable variable = diagram.Data.GetPresentationPoints(node.ModelId).Select(static point => point.PropertySet?.LayoutVariables?.Find("hierBranch")).OfType<PointLayoutVariable>().First();
            variable.Value = branch.GetProperty("style").GetString();
        }

        if (test.TryGetProperty("reversed", out _) && definition.Root.Children.OfType<VariableListElement>().Any(static list => list.Variables.Direction is not null))
        {
            diagram.SetReversed(true);
        }

        PresentationBuild build = PresentationTreeBuilder.Build(diagram.Data, definition);
        Assert.AreEqual((null, 0), (build.Limit, build.StoppedCycles));
        Assert.IsNotNull(build.Root);

        // A point of the document below the root makes PowerPoint save a damaged tree (docs/smartart/engine-notes.md).
        Assert.IsFalse(build.Instances.Any(static instance => instance.Parent is not null && instance.PresentationOf.Any(static point => point.Type == PointType.Document)));
        Assert.AreSequenceEqual(Expected(test).ToArray(), Actual(build).ToArray());
    }

    private static IEnumerable<string> Expected(JsonElement test)
    {
        return test.GetProperty("shapes").EnumerateArray().Select(static shape => Describe(
            shape.GetProperty("label").GetString(),
            shape.TryGetProperty("paragraphs", out JsonElement paragraphs) ? string.Join('|', paragraphs.EnumerateArray().Select(static paragraph => paragraph.GetProperty("text").GetString())) : string.Empty)).Order(StringComparer.Ordinal);
    }

    // The shapes that show: those with a visible geometry, and those without one that have a text.
    private static IEnumerable<string> Actual(PresentationBuild build)
    {
        return build.Instances.Where(static instance => instance.HasShape && (!instance.Shape!.HideGeometry || Text(instance).Length > 0))
            .Select(static instance => Describe(instance.StyleLabel, Text(instance))).Order(StringComparer.Ordinal);
    }

    private static string Text(PresentationInstance instance)
    {
        return instance.Algorithm?.Type == AlgorithmType.Text ? string.Join('|', instance.PresentationOf.Select(static point => point.TextBody?.GetPlainText() ?? string.Empty)) : string.Empty;
    }

    private static string Describe(string? label, string text)
    {
        return label + ":" + text;
    }

    private static SmartArtNodeSpec Node(JsonElement node)
    {
        return node.ValueKind == JsonValueKind.String
            ? new SmartArtNodeSpec(node.GetString())
            : new SmartArtNodeSpec(
                node.GetProperty("text").GetString(),
                node.TryGetProperty("nodes", out JsonElement children) ? [.. children.EnumerateArray().Select(Node)] : null,
                node.TryGetProperty("assistant", out JsonElement assistant) && assistant.GetBoolean());
    }

    private static JsonDocument Read(string family, string layout)
    {
        return JsonDocument.Parse(File.ReadAllBytes(RepositoryFiles.Path(string.Create(CultureInfo.InvariantCulture, $"corpus/smartart/oracle/{family}/{layout}.json"))));
    }
}
