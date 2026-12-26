// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Globalization;
using System.Text.RegularExpressions;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Charts;
using PowerSharp.Diffing;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Colors;
using PowerSharp.Shapes;
using PowerSharp.Tables;
using PowerSharp.Testing;
using PowerSharp.Testing.Snapshots;
using PowerSharp.Transitions;

namespace PowerSharp.Tests.DeckMerge;

/// <summary>Three decks for each kind of change with every policy: the merged deck and the report are snapshots, and what is saved is valid (T40.04.05, TR-ENH-001).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-ENH-001")]
public sealed partial class MergeFixtureTests
{
    // Edits that do not meet, and edits of the same thing.
    private static readonly (string Name, Action<Presentation> Ours, Action<Presentation> Theirs)[] s_fixtures =
    [
        ("slide-properties", static deck => deck.Slides[0].Name = "Ours", static deck => deck.Slides[0].Hidden = true),
        ("slide-properties-conflict", static deck => deck.Slides[0].Name = "Ours", static deck => deck.Slides[0].Name = "Theirs"),
        ("transition-conflict", static deck => deck.Slides[0].GetOrCreateTransition().Set(TransitionKind.Fade), static deck => deck.Slides[0].GetOrCreateTransition().Set(TransitionKind.Push)),
        ("comment", static deck => AddComment(deck, 0, "Ours"), static deck => AddComment(deck, 1, "Theirs")),
        ("comment-conflict", static deck => deck.Slides[2].Comments[0].Text = "Ours", static deck => deck.Slides[2].Comments[0].Text = "Theirs"),
        ("section", static deck => deck.Sections.Add("Ours", deck.Slides[0]), static deck => Text(deck, 0, "Theirs")),
        ("section-conflict", static deck => deck.Sections.Add("Ours", deck.Slides[0]), static deck => deck.Sections.Add("Theirs", deck.Slides[0])),
        ("theme", static deck => deck.Masters[0].Theme.Name = "Ours", static deck => deck.Masters[0].Theme.Colors.Accent1 = ColorSpec.FromSrgb(0, 0, 255)),
        ("theme-conflict", static deck => deck.Masters[0].Theme.Colors.Accent1 = ColorSpec.FromSrgb(255, 0, 0), static deck => deck.Masters[0].Theme.Colors.Accent1 = ColorSpec.FromSrgb(0, 0, 255)),
        ("master-layout", static deck => New(deck.Masters[0].Shapes.Shapes, "Ours"), static deck => New(deck.Masters[0].Layouts[6].Shapes.Shapes, "Theirs")),
        ("layout-conflict", static deck => deck.Masters[0].Layouts[6].Name = "Ours", static deck => deck.Masters[0].Layouts[6].Name = "Theirs"),
        ("picture-conflict", static deck => SetPicture(deck, 5), static deck => SetPicture(deck, 6)),
        ("chart", static deck => ChartOf(deck).SetTitle("Ours"), static deck => Text(deck, 0, "Theirs")),
        ("chart-conflict", static deck => ChartOf(deck).SetTitle("Ours"), static deck => ChartOf(deck).Data.GetWorkbook().Worksheets[0][1, 1].SetValue(7.0)),
        ("text", static deck => Text(deck, 0, "Ours"), static deck => Text(deck, 2, "Theirs")),
        ("text-conflict", static deck => Text(deck, 1, "Ours"), static deck => Text(deck, 1, "Theirs")),
        ("shape", static deck => MergeDecks.Move(deck, "Box", 10, 20), static deck => MergeDecks.Fill(deck, "Box", 0, 0, 255)),
        ("shape-conflict", static deck => MergeDecks.Fill(deck, "Box", 255, 0, 0), static deck => MergeDecks.Fill(deck, "Box", 0, 0, 255)),
        ("shape-added", static deck => New(deck, "Ours"), static deck => New(deck, "Theirs")),
        ("shape-removed", static deck => Remove(deck, "Box"), static deck => Remove(deck, "Left")),
        ("shape-deleted-edited", static deck => Remove(deck, "Box"), static deck => MergeDecks.Fill(deck, "Box", 0, 0, 255)),
        ("table", static deck => Cell(deck, 0, "Ours"), static deck => Cell(deck, 1, "Theirs")),
        ("table-conflict", static deck => Cell(deck, 0, "Ours"), static deck => Cell(deck, 0, "Theirs")),
        ("slide-added", static deck => Slide(deck, "Ours"), static deck => Slide(deck, "Theirs")),
        ("slide-removed", static deck => deck.Slides.RemoveAt(2), static deck => Text(deck, 0, "Theirs")),
        ("slide-deleted-edited", static deck => deck.Slides.RemoveAt(0), static deck => Text(deck, 0, "Theirs")),
        ("slide-moved", static deck => deck.Slides.Move(deck.Slides[2], 0), static deck => Text(deck, 0, "Theirs")),
        ("notes", static deck => deck.Slides[0].EnsureNotes().Text = "Ours", static deck => deck.Slides[1].EnsureNotes().Text = "Theirs"),
        ("notes-conflict", static deck => deck.Slides[0].EnsureNotes().Text = "Ours", static deck => deck.Slides[0].EnsureNotes().Text = "Theirs"),
        ("properties", static deck => deck.Properties.Core.Title = "Ours", static deck => deck.Properties.Core.Subject = "Theirs"),
        ("properties-conflict", static deck => deck.Properties.Core.Title = "Ours", static deck => deck.Properties.Core.Title = "Theirs"),
    ];

    public static IEnumerable<object[]> Cases => s_fixtures.SelectMany(static fixture => Enum.GetValues<MergePolicy>(), static (fixture, policy) => new object[] { fixture.Name, policy });

    [TestMethod]
    [DynamicData(nameof(Cases))]
    public void AMerge_IsTheOneOfTheSnapshot(string name, MergePolicy policy)
    {
        (_, Action<Presentation> ours, Action<Presentation> theirs) = s_fixtures.Single(fixture => fixture.Name == name);
        using var decks = new MergeDecks(ours, theirs, Arrange);

        using MergeResult result = decks.Merge(policy);

        Snapshot.Match(WithNamedIds(result.ToJson()), name + "-" + policy.ToString().ToLowerInvariant() + "-report", ".json");
        Assert.AreEqual(policy == MergePolicy.Fail && result.Conflicts.Count > 0, result.Merged is null);
        if (result.Merged is null)
        {
            return;
        }

        Snapshot.Match(WithNamedIds(PackageSize().Replace(result.Merged.Describe(new DescribeOptions(DetailLevel.Full, IncludeHidden: true)).ToJson(), "$1\"size\"")), name + "-" + policy.ToString().ToLowerInvariant(), ".json");
        Assert.IsEmpty(result.Merged.ValidateModel());
        using Presentation again = MergeDecks.Copy(result.Merged);
        Assert.IsTrue(Presentation.Diff(result.Merged, again).IsEmpty);
    }

    // On the last slide, which the other fixtures leave alone or remove.
    private static void Arrange(Presentation deck)
    {
        ShapeCollection shapes = deck.Slides[2].Shapes.Shapes;
        shapes.AddPicture(deck.Images.Add(Png(4)).Reference, MergeDecks.Box(500, 50, 50, 50)).Name = "Picture";
        shapes.AddChart(ChartType.ClusteredColumn, MergeDecks.Box(500, 200)).Name = "Chart";
        AddComment(deck, 2, "First");
    }

    private static void AddComment(Presentation deck, int slide, string text)
    {
        CommentAuthor author = deck.CommentAuthors.FirstOrDefault(static author => author.Name == "Reviewer") ?? deck.CommentAuthors.Add("Reviewer", "R");
        _ = deck.Slides[slide].Comments.Add(author, text, new CommentOptions { Created = new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero) });
    }

    private static Chart ChartOf(Presentation deck)
    {
        return ((ChartFrame)MergeDecks.Find(deck, "Chart")).Chart;
    }

    private static void SetPicture(Presentation deck, int width)
    {
        ((PictureFrame)MergeDecks.Find(deck, "Picture")).ReplaceImage(deck.Images.Add(Png(width)).Reference);
    }

    // The signature, an 8-bit RGBA IHDR and IEND. Pictures of another width are other files.
    private static byte[] Png(int width)
    {
        byte[] bytes = new byte[45];
        new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }.CopyTo(bytes, 0);
        BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(8), 13);
        "IHDR"u8.CopyTo(bytes.AsSpan(12));
        BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(16), width);
        BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(20), 4);
        bytes[24] = 8;
        bytes[25] = 6;
        "IEND"u8.CopyTo(bytes.AsSpan(37));
        return bytes;
    }

    // The IDs for the co-authoring of PowerPoint are new in every run. Each gets a name by the order in which they appear, so that the snapshot still tells which are the same.
    private static string WithNamedIds(string view)
    {
        var names = new Dictionary<string, string>(StringComparer.Ordinal);
        return IdLists().Replace(CreationIds().Replace(view, match => Name(match.Value)), match => Values().Replace(match.Value, id => Name(id.Value)));

        string Name(string id)
        {
            if (!names.TryGetValue(id, out string? name))
            {
                name = "\"id " + (names.Count + 1).ToString(CultureInfo.InvariantCulture) + "\"";
                names.Add(id, name);
            }

            return name;
        }
    }

    // The size of the package counts the digits of those IDs, so it differs by a few bytes between runs.
    [GeneratedRegex("(\"uncompressedBytes\":\\s*)[0-9]+")]
    private static partial Regex PackageSize();

    [GeneratedRegex("(?<=\"creationId\":\\s*)(\"[^\"]*\"|[0-9]+)")]
    private static partial Regex CreationIds();

    [GeneratedRegex("(?<=\"(column|row)Ids\":\\s*\\[)[^\\]]*")]
    private static partial Regex IdLists();

    [GeneratedRegex("[0-9]+")]
    private static partial Regex Values();

    private static void Text(Presentation deck, int paragraph, string text)
    {
        MergeDecks.TextOf(deck, "Text").Paragraphs[paragraph].Text = text;
    }

    private static void Cell(Presentation deck, int column, string text)
    {
        ((Table)MergeDecks.Find(deck, "Table"))[0, column].EnsureTextBody().SetText(text);
    }

    private static void New(Presentation deck, string name)
    {
        New(deck.Slides[0].Shapes.Shapes, name);
    }

    private static void New(ShapeCollection shapes, string name)
    {
        shapes.AddTextBox(MergeDecks.Box(300, 200), name).Name = name;
    }

    private static void Slide(Presentation deck, string name)
    {
        deck.Slides.Add(deck.Masters[0].Layouts[6]).Shapes.Shapes.AddTextBox(MergeDecks.Box(50, 50), name).Name = name;
    }

    private static void Remove(Presentation deck, string name)
    {
        Shape shape = MergeDecks.Find(deck, name);
        _ = shape.ParentCollection!.Remove(shape);
    }
}
