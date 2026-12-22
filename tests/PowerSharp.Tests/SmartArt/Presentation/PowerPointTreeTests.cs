// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using PowerSharp.SmartArt;
using PowerSharp.Testing;
using PowerSharp.Testing.Corpus;

namespace PowerSharp.Tests.SmartArt;

/// <summary>
/// The presentation points that PowerPoint saved are those that a build makes (docs/smartart/engine-notes.md, T18.10.04 to T18.10.07). The points of a diagram are
/// taken away first, all or only their relations, so that none of them can hide a fault.
/// </summary>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("FR-SMA-131")]
[Requirement("FR-SMA-132")]
[Requirement("FR-SMA-133")]
[Requirement("FR-SMA-134")]
[Requirement("FR-SMA-135")]
[Requirement("FR-SMA-136")]
[Requirement("FR-SMA-137")]
[Requirement("FR-SMA-138")]
[Requirement("FR-SMA-139")]
[Requirement("FR-SMA-140")]
[Requirement("FR-SMA-141")]
public sealed class PowerPointTreeTests
{
    // Definitions of these decks whose diagrams kept layout variables that their definition does not have any more; a fresh build cannot know them.
    private static readonly string[] s_kept = ["urn:powersharp:layout/r7-rootrev", "urn:powersharp:layout/r7-itemvars", "urn:powersharp:layout/r7-newvar", "urn:powersharp:layout/r7-dropvar"];

    [TestMethod]
    [DataRow("smartart:row")]
    [DataRow("smartart:position")]
    [DataRow("smartart:pictures")]
    [DataRow("smartart:build")]
    public void Build_MakesThePointsOfPowerPoint(string tag)
    {
        var different = new List<string>();
        foreach (CorpusFile deck in Decks(tag))
        {
            using Presentation presentation = Load(deck);
            foreach (SmartArtFrame frame in presentation.Slides.SelectMany(static slide => slide.Shapes.Shapes).OfType<SmartArtFrame>())
            {
                SmartArtDiagram diagram = frame.Diagram;
                string name = diagram.Definitions!.Layout!.UniqueId;
                string expected = Describe(diagram, withIds: true);
                long version = presentation.Version;

                Assert.IsTrue(diagram.RebuildPresentation(), name);
                Compare(expected, Describe(diagram, withIds: true), name + " kept");
                if (version != presentation.Version)
                {
                    different.Add(name + ": the build made what was there, but counts as a change.");
                }

                expected = Describe(diagram, withIds: false);
                if (s_kept.Contains(name))
                {
                    continue;
                }

                RemovePresentation(diagram.Data);
                Assert.IsTrue(diagram.RebuildPresentation(), name);
                Compare(expected, Describe(diagram, withIds: false), name + " fresh");
            }
        }

        Assert.IsEmpty(different, string.Join("\n\n", different));

        void Compare(string expected, string actual, string name)
        {
            if (expected != actual)
            {
                different.Add(name + "\n PowerPoint " + expected + "\n PowerSharp " + actual);
            }
        }
    }

    [TestMethod]
    public void HiddenNodes_AreThoseOfPowerPoint()
    {
        const string Prefix = "hidden: ";
        int nodes = 0;
        foreach (CorpusFile deck in Decks("smartart:build"))
        {
            using Presentation presentation = Load(deck);
            foreach (SmartArtFrame frame in presentation.Slides.SelectMany(static slide => slide.Shapes.Shapes).OfType<SmartArtFrame>())
            {
                // PowerPoint's own answer, which the script that made the deck wrote there.
                string expected = frame.AltText!;
                Assert.StartsWith(Prefix, expected);
                IReadOnlyList<SmartArtNode> all = frame.Diagram.GetAllNodes();
                nodes += all.Count;

                Assert.AreEqual(
                    string.Join(' ', expected[Prefix.Length..].Split(' ', StringSplitOptions.RemoveEmptyEntries).Order(StringComparer.Ordinal)),
                    string.Join(' ', all.Where(static node => node.IsHidden).Select(NameOf).Order(StringComparer.Ordinal)),
                    frame.Diagram.Definitions!.Layout!.UniqueId);
            }
        }

        Assert.IsGreaterThan(100, nodes);
    }

    // PowerPoint drops the text of a node that no shape shows from the file. The IDs of the smartart:build decks end in the text, in hexadecimal ASCII.
    private static string NameOf(SmartArtNode node)
    {
        return node.ModelId.StartsWith("{00000001-", StringComparison.Ordinal) ? Encoding.ASCII.GetString(Convert.FromHexString(node.ModelId[^13..^1])).TrimStart('\0') : node.ModelId;
    }

    // The decks of a tag. The test ends inconclusive when the corpus does not hold them.
    private static CorpusFile[] Decks(string tag)
    {
        CorpusFile[] files = [.. Corpus.Query("format:pptx and " + tag).Where(static file => file.IsCached)];
        if (files.Length == 0)
        {
            Assert.Inconclusive("The corpus holds no deck tagged " + tag + " (not added to the manifests, or corpus fetch has not run).");
        }

        return files;
    }

    private static Presentation Load(CorpusFile deck)
    {
        return Presentation.Load(new MemoryStream(deck.ReadAllBytes(), writable: false), new LoadOptions { Format = DocumentFormat.Pptx });
    }

    private static void RemovePresentation(SmartArtDataModel data)
    {
        for (int i = data.Connections.Count - 1; i >= 0; i--)
        {
            if (data.Connections[i].Type is ConnectionType.PresentationOf or ConnectionType.PresentationParentOf)
            {
                _ = data.ConnectionList.Items.DetachAt(i);
            }
        }

        for (int i = data.Points.Count - 1; i >= 0; i--)
        {
            if (data.Points[i].Type == PointType.Presentation)
            {
                _ = data.PointList.Items.DetachAt(i);
            }
        }
    }

    // One line per presentation point in the order of the file, with its children, sources, style numbers and variables. A data point is named by its text or its place.
    private static string Describe(SmartArtDiagram diagram, bool withIds)
    {
        SmartArtDataModel data = diagram.Data;
        SmartArtPoint[] points = [.. data.Points.Where(static point => point.Type == PointType.Presentation)];
        var places = points.Select(static (point, place) => (point.ModelId, place)).ToDictionary(StringComparer.OrdinalIgnoreCase);
        var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { [diagram.Document.ModelId] = "0" };
        foreach (SmartArtNode node in diagram.GetAllNodes())
        {
            string name = NameOf(node);
            names[node.ModelId] = name;
            names[node.ParentTransition!.ModelId] = name + "p";
            names[node.SiblingTransition!.ModelId] = name + "s";
        }

        return string.Concat(points.Select(Line));

        string Line(SmartArtPoint point)
        {
            PointPropertySet set = point.PropertySet!;
            IReadOnlyList<SmartArtConnection> to = data.GetConnectionsTo(point.ModelId);
            string shows = string.Join(' ', to.Where(static connection => connection.Type == ConnectionType.PresentationOf)
                .OrderBy(static connection => connection.DestinationOrder)
                .Select(connection => string.Create(CultureInfo.InvariantCulture, $"{names[connection.SourceId]}:{connection.SourceOrder}/{connection.DestinationOrder}")));
            string parent = string.Join(' ', to.Where(static connection => connection.Type == ConnectionType.PresentationParentOf)
                .Select(connection => string.Create(CultureInfo.InvariantCulture, $"{places[connection.SourceId]}:{connection.SourceOrder}/{connection.DestinationOrder}")));
            string layouts = string.Join(' ', to.Select(static connection => connection.PresentationId).Distinct());
            string variables = set.LayoutVariables is null ? "-" : string.Join(',', set.LayoutVariables.Variables.Select(static variable => variable.Name + "=" + variable.Value));
            string text = string.Create(
                CultureInfo.InvariantCulture,
                $"\n  {set.PresentationName}@{names[set.PresentationAssociationId!]} in {parent} shows [{shows}] {set.StyleLabel} {set.StyleIndex}/{set.StyleCount} {variables} {layouts}");
            return withIds ? text + " " + point.ModelId + " " + string.Join(' ', to.Select(static connection => connection.ModelId).Order(StringComparer.Ordinal)) : text;
        }
    }
}
