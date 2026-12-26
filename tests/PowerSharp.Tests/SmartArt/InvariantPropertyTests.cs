// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.Diagnostics;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.SmartArt;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx;
using PowerSharp.Tests.Formats.Pptx.SmartArt;
using PowerSharp.Tests.SmartArt.Editing;
using static PowerSharp.Tests.SmartArt.LayoutKit;

namespace PowerSharp.Tests.SmartArt;

/// <summary>
/// Random sequences of every edit kind keep the invariants I1 to I9 (T18.27.02, TR-SMA-001). A sequence has 50 edits; it is saved and loaded after the first half, so
/// that the second half edits what a reader made, and again at the end.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-SMA-001")]
public sealed class InvariantPropertyTests
{
    private const int SequencesPerRow = 100;
    private const int EditsPerSequence = 50;

    // Above this size no more nodes are added, so that the time of a sequence is bounded.
    private const int MaxNodes = 40;

    private static readonly Rect2D s_bounds = new(Length.Zero, Length.Zero, Length.FromCentimeters(20), Length.FromCentimeters(12));

    // A layout with a picture placeholder per node of the top level, which no layout of the library has yet.
    private static readonly LayoutDefinition s_pictures = new(Node(
        "root",
        Each(On("ch", "node"), Shown("caption", On("desOrSelf", "node")), Node("image", new ShapeElement { Type = "rect", PicturePlaceholder = true }, Of()))))
    {
        UniqueId = "urn:test:pictures",
    };

    private static readonly byte[] s_picture = SmartArtDeck.Png(9);

    private static readonly SmartArtLayout[] s_layouts = [.. SmartArtLibrary.BuiltIn.Layouts.Where(static info => info.IsAvailable).Select(static info => info.Layout)];

    // Each returns false when it cannot be done with the diagram as it is; it has changed nothing then.
    private static readonly Dictionary<string, Func<Random, SmartArtDiagram, bool>> s_edits = new(StringComparer.Ordinal)
    {
        ["add"] = static (random, diagram) => HasRoom(diagram) && diagram.AddNode(Text(random)) is not null,
        ["insert"] = static (random, diagram) => HasRoom(diagram) && diagram.InsertNode(random.Next(diagram.Nodes.Count + 1), Text(random)) is not null,
        ["add child"] = static (random, diagram) => HasRoom(diagram) && Pick(random, diagram) is { } node && node.AddChild(Text(random)) is not null,
        ["insert child"] = static (random, diagram) => HasRoom(diagram) && Pick(random, diagram) is { } node && node.InsertChild(random.Next(node.Children.Count + 1), Text(random)) is not null,
        ["remove subtree"] = static (random, diagram) => Try(random, diagram, static _ => true, static node => node.Remove()),
        ["remove one"] = static (random, diagram) => Try(random, diagram, static _ => true, static node => node.Remove(NodeRemoval.PromoteChildren)),
        ["move"] = Move,
        ["move up"] = static (random, diagram) => Pick(random, diagram)?.MoveUp() == true,
        ["move down"] = static (random, diagram) => Pick(random, diagram)?.MoveDown() == true,
        ["promote"] = static (random, diagram) => Try(random, diagram, static node => node.Level > 1, static node => node.Promote()),
        ["demote"] = static (random, diagram) => Try(random, diagram, static node => node.Position > 0, static node => node.Demote()),
        ["assistant"] = static (random, diagram) => Try(random, diagram, static _ => true, static node => node.SetAssistant(!node.IsAssistant)),
        ["text"] = static (random, diagram) => Try(random, diagram, static _ => true, node => node.SetText(Text(random) ?? string.Empty)),
        ["text body"] = static (random, diagram) => Try(random, diagram, static _ => true, node => node.Text.SetText(Text(random) ?? string.Empty)),
        ["font size"] = static (random, diagram) => Try(random, diagram, static _ => true, node => node.Text.Paragraphs[0].EndProperties.Size = Length.FromPoints(random.Next(8, 40))),
        ["set nodes"] = SetNodes,
        ["layout"] = static (random, diagram) =>
        {
            diagram.SetLayout(OneOf(random, s_layouts), new LayoutChangeOptions { KeepNodeFormatting = random.Next(2) == 0 });
            return true;
        },
        ["custom layout"] = static (random, diagram) =>
        {
            diagram.SetLayout(s_pictures, new LayoutChangeOptions { KeepNodeFormatting = random.Next(2) == 0 });
            return true;
        },
        ["automatic layout"] = static (_, diagram) => diagram.Nodes.Count > 0 && diagram.SetLayoutAutomatically(new LayoutRecommendationOptions(AllowHiddenNodes: true)) is not null,
        ["colors"] = static (random, diagram) =>
        {
            diagram.SetColorStyle(OneOf(random, Enum.GetValues<SmartArtColorStyle>()));
            return true;
        },
        ["quick style"] = static (random, diagram) =>
        {
            diagram.SetQuickStyle(random.Next(2) == 0 ? SmartArtQuickStyle.Polished : SmartArtQuickStyle.SimpleFill);
            return true;
        },
        ["reversal"] = static (_, diagram) =>
        {
            diagram.SetReversed(!diagram.IsReversed);
            return true;
        },
        ["background"] = static (random, diagram) =>
        {
            diagram.Background.Fill = random.Next(2) == 0 ? null : Red;
            return true;
        },
        ["branch style"] = static (random, diagram) => OnShown(random, diagram, node => node.SetBranchStyle(random.Next(5) == 0 ? null : (OrgChartBranchStyle)random.Next(4))),
        ["picture"] = static (random, diagram) => OnShown(random, diagram, node => node.SetPicture(diagram.Presentation!.Images.Add(s_picture))),
        ["shape fill"] = static (random, diagram) => OnShape(random, diagram, static shape => shape.Fill = Red),
        ["shape geometry"] = static (random, diagram) => OnShape(random, diagram, static shape => shape.SetGeometry(PresetShape.Ellipse)),
        ["shape placement"] = static (random, diagram) => OnShape(random, diagram, shape => shape.Placement = shape.Placement with { Angle = Angle.FromDegrees(random.Next(360)) }),
        ["reset"] = static (random, diagram) => Try(random, diagram, static node => node.Format.HasOverrides, static node => node.Format.Reset()),
        ["build"] = static (_, diagram) => diagram.RebuildPresentation(),
        ["refused"] = Refused,
        ["undone"] = Undone,
    };

    private static Fill Red => Fill.Solid(ColorSpec.FromSrgb(255, 0, 0));

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(3)]
    [DataRow(4)]
    [DataRow(5)]
    [DataRow(6)]
    [DataRow(7)]
    [DataRow(8)]
    [DataRow(9)]
    public void RandomEdits_KeepTheInvariants_AndSurviveSaveAndReload(int row)
    {
        Random random = TestRandom.Create(nameof(RandomEdits_KeepTheInvariants_AndSurviveSaveAndReload) + row);
        var used = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < SequencesPerRow; i++)
        {
            Run(random, used);
        }

        Assert.AreEqual(string.Empty, string.Join(", ", s_edits.Keys.Except(used)), "Edits that no sequence could do.");
    }

    private static void Run(Random random, HashSet<string> used)
    {
        var steps = new List<string>();
        Presentation presentation = Start(random);
        try
        {
            SmartArtDiagram diagram = Find(presentation);
            for (int done = 0; done < EditsPerSequence;)
            {
                (string name, Func<Random, SmartArtDiagram, bool> edit) = s_edits.ElementAt(random.Next(s_edits.Count));
                steps.Add(name);
                bool isDone = edit(random, diagram);
                Check(diagram, steps);
                if (!isDone)
                {
                    steps[^1] += " (not possible)";
                    continue;
                }

                _ = used.Add(name);
                done++;
                if (done is EditsPerSequence / 2 or EditsPerSequence)
                {
                    steps.Add("save and load");
                    Presentation reloaded = Reload(presentation, steps);
                    presentation.Dispose();
                    presentation = reloaded;
                    diagram = Find(presentation);
                }
            }
        }
        catch (Exception exception) when (exception is not AssertFailedException)
        {
            throw new AssertFailedException("The edits failed with " + exception + " after " + string.Join(", ", steps), exception);
        }
        finally
        {
            presentation.Dispose();
        }
    }

    private static Presentation Start(Random random)
    {
        var presentation = Presentation.Create();
        ShapeCollection shapes = presentation.Slides.Add(presentation.Masters[0].Layouts[0]).Shapes.Shapes;
        _ = shapes.AddSmartArt(
            s_bounds,
            OneOf(random, s_layouts),
            new SmartArtCreateOptions { Nodes = random.Next(4) == 0 ? [] : Specs(random, [], random.Next(1, 8), 1), Reversed = random.Next(4) == 0 });
        return presentation;
    }

    private static SmartArtDiagram Find(Presentation presentation)
    {
        return presentation.Slides[0].Shapes.Shapes.OfType<SmartArtFrame>().Single().Diagram;
    }

    private static void Check(SmartArtDiagram diagram, List<string> steps)
    {
        string violations = EditingDeck.Violations(diagram);
        if (violations.Length > 0)
        {
            Assert.Fail(violations + " after " + string.Join(", ", steps));
        }
    }

    private static Presentation Reload(Presentation presentation, List<string> steps)
    {
        string before = Describe(Find(presentation));
        using var output = new MemoryStream();
        presentation.Save(output, DocumentFormat.Pptx);
        Check(Find(presentation), steps);
        var sink = new CollectingDiagnosticsSink();
        Presentation reloaded = PageRoundTrip.Load(output.ToArray(), new LoadOptions { Diagnostics = new DiagnosticsOptions { Sink = sink } });
        try
        {
            string repairs = string.Join(' ', sink.Diagnostics.Select(static found => found.Code.ToString()).Where(static code => code.StartsWith("PS18", StringComparison.Ordinal)));
            Assert.AreEqual(string.Empty, repairs, "The file needs repairs after " + string.Join(", ", steps));
            Check(Find(reloaded), steps);
            Assert.AreEqual(before, Describe(Find(reloaded)), "The file has other nodes after " + string.Join(", ", steps));
            return reloaded;
        }
        catch
        {
            reloaded.Dispose();
            throw;
        }
    }

    private static string Describe(SmartArtDiagram diagram)
    {
        return diagram.Layout + " " + diagram.ColorStyle + " " + diagram.QuickStyle + " " + diagram.IsReversed + "\n"
            + string.Join('\n', diagram.GetAllNodes().Select(static node => node.Level + " " + node.Kind + " " + node.Key + " " + node.ModelId + " " + node.Text.GetPlainText().ReplaceLineEndings("|")));
    }

    private static bool Move(Random random, SmartArtDiagram diagram)
    {
        if (Pick(random, diagram) is not { } node)
        {
            return false;
        }

        // The top level, or a node that is not below the one that moves.
        SmartArtNode?[] parents = [null, .. diagram.GetAllNodes().Where(other => !IsWithin(other, node))];
        SmartArtNode? parent = OneOf(random, parents);
        SmartArtNode holder = parent ?? diagram.Document;
        int count = holder.Children.Count - (ReferenceEquals(node.ParentNode, holder) ? 1 : 0);
        node.MoveTo(parent, random.Next(count + 1));
        return true;
    }

    private static bool SetNodes(Random random, SmartArtDiagram diagram)
    {
        var keys = new List<SmartArtNodeKey>(diagram.GetAllNodes().Where(_ => random.Next(2) == 0).Select(static node => node.Key));
        diagram.SetNodes(random.Next(10) == 0 ? [] : Specs(random, keys, random.Next(1, 12), 1));
        return true;
    }

    // Calls that must change nothing.
    private static bool Refused(Random random, SmartArtDiagram diagram)
    {
        long version = diagram.Presentation!.Version;
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => diagram.InsertNode(diagram.Nodes.Count + 1));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => diagram.InsertNode(-1));
        _ = Assert.ThrowsExactly<ArgumentException>(() => diagram.AddNode("\u0001"));
        if (Pick(random, diagram) is { } node)
        {
            _ = Assert.ThrowsExactly<InvalidOperationException>(() => node.MoveTo(node.Children.Count > 0 ? node.Children[^1] : node, 0));
            _ = Assert.ThrowsExactly<ArgumentException>(() => diagram.SetNodes([new SmartArtNodeSpec("x", Key: node.Key), new SmartArtNodeSpec("y", Key: node.Key)]));
            _ = Assert.ThrowsExactly<InvalidOperationException>(() => diagram.Nodes[0].Demote());
            _ = Assert.ThrowsExactly<InvalidOperationException>(() => diagram.Nodes[0].Promote());
        }

        Assert.AreEqual(version, diagram.Presentation!.Version);
        return true;
    }

    private static bool Undone(Random random, SmartArtDiagram diagram)
    {
        string before = Describe(diagram);
        using (var transaction = DeckTransaction.Begin(diagram.Presentation!))
        {
            for (int i = random.Next(1, 5); i > 0; i--)
            {
                (string name, Func<Random, SmartArtDiagram, bool> edit) = s_edits.ElementAt(random.Next(s_edits.Count));
                if (name != "undone")
                {
                    _ = edit(random, diagram);
                    Assert.AreEqual(string.Empty, EditingDeck.Violations(diagram), name);
                }
            }

            transaction.Rollback();
        }

        Assert.AreEqual(before, Describe(diagram));
        return true;
    }

    private static List<SmartArtNodeSpec> Specs(Random random, List<SmartArtNodeKey> keys, int count, int level)
    {
        var specs = new List<SmartArtNodeSpec>();
        for (int i = 0; i < count; i++)
        {
            SmartArtNodeKey? key = null;
            if (keys.Count > 0)
            {
                int index = random.Next(keys.Count);
                key = keys[index];
                keys.RemoveAt(index);
            }

            specs.Add(new SmartArtNodeSpec(Text(random), level < 4 && random.Next(3) == 0 ? Specs(random, keys, random.Next(4), level + 1) : null, random.Next(6) == 0, key));
        }

        return specs;
    }

    private static bool HasRoom(SmartArtDiagram diagram)
    {
        return diagram.GetAllNodes().Count < MaxNodes;
    }

    private static bool Try(Random random, SmartArtDiagram diagram, Func<SmartArtNode, bool> fits, Action<SmartArtNode> edit)
    {
        SmartArtNode[] nodes = [.. diagram.GetAllNodes().Where(fits)];
        if (nodes.Length == 0)
        {
            return false;
        }

        edit(OneOf(random, nodes));
        return true;
    }

    // The layout may show nothing for the node, or have no place for the picture; then the call throws.
    private static bool OnShown(Random random, SmartArtDiagram diagram, Action<SmartArtNode> edit)
    {
        try
        {
            return Try(random, diagram, static _ => true, edit);
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }

    private static bool OnShape(Random random, SmartArtDiagram diagram, Action<SmartArtShapeFormat> edit)
    {
        return Try(random, diagram, static node => node.Format.Shapes.Count > 0, node => edit(OneOf(random, [.. node.Format.Shapes])));
    }

    private static SmartArtNode? Pick(Random random, SmartArtDiagram diagram)
    {
        IReadOnlyList<SmartArtNode> nodes = diagram.GetAllNodes();
        return nodes.Count == 0 ? null : nodes[random.Next(nodes.Count)];
    }

    private static bool IsWithin(SmartArtNode node, SmartArtNode ancestor)
    {
        for (SmartArtNode? at = node; at is not null; at = at.ParentNode)
        {
            if (ReferenceEquals(at, ancestor))
            {
                return true;
            }
        }

        return false;
    }

    private static T OneOf<T>(Random random, T[] values)
    {
        return values[random.Next(values.Length)];
    }

    private static string? Text(Random random)
    {
        return random.Next(6) switch
        {
            0 => null,
            1 => string.Empty,
            2 => "two\nlines",
            3 => " <&> \u00E9\U0001F600 ",
            _ => "Node " + random.Next(1000),
        };
    }
}
