// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Text.RegularExpressions;
using PowerSharp.Export.Svg;
using PowerSharp.Export.Web.Tests.Visual;
using PowerSharp.Formatting;
using PowerSharp.Rendering.Export;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Tables;
using PowerSharp.Testing;
using PowerSharp.Testing.Snapshots;

namespace PowerSharp.Export.Web.Tests.Snapshots;

/// <summary>
/// The markup of each layout and semantic layer for the fixture decks, against golden files (T30.27.01). The pictures of the slides and the style sheet are files beside the page, which have
/// tests of their own, so that a golden file has only what the page says.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-WEB-002")]
public sealed partial class HtmlSnapshotTests
{
    private static IEnumerable<object[]> Cases => from deck in (string[])["accessible", "difficult"]
                                                  from layout in Enum.GetValues<HtmlLayout>()
                                                  from layer in Enum.GetValues<HtmlSemanticLayer>()
                                                  select new object[] { deck, layout, layer };

    [TestMethod]
    [DynamicData(nameof(Cases))]
    public void Pages_AreThoseOfTheGoldenFiles(string name, HtmlLayout layout, HtmlSemanticLayer layer)
    {
        using Presentation deck = name == "accessible" ? AccessibleDeck.Create() : Difficult();
        var output = new MemoryExportOutput();

        _ = deck.SaveAsHtml(output, new HtmlExportOptions
        {
            Layout = layout,
            SemanticLayer = layer,
            SlideEmbedding = HtmlSlideEmbedding.External,
            Notes = new HtmlNotesOptions(HtmlSidePlacement.Below, HtmlSidePlacement.Aside, false),
            Pages = ExportPageSelection.All with { IncludeHidden = true },
            Rendering = HtmlDeck.Hermetic(),
        });

        var text = new StringBuilder();
        foreach ((string path, ReadOnlyMemory<byte> file) in output.Files.OrderBy(static file => file.Key, StringComparer.Ordinal))
        {
            _ = text.Append("==== ").Append(path).Append('\n');
            if (path.EndsWith(".html", StringComparison.Ordinal))
            {
                _ = text.Append(Encoding.UTF8.GetString(file.Span)).Append('\n');
            }
        }

        // The version of the library is in the names of its files.
        Snapshot.Match(Version().Replace(text.ToString(), "[version]"), name + "-" + layout + "-" + layer);
    }

    // What the other deck has not: characters of markup, a hidden slide, a line break, nested and numbered lists, text from right to left, and cells that are merged.
    private static Presentation Difficult()
    {
        Presentation deck = HtmlDeck.Create(["Less < more & \"quotes\"", "One\nTwo\nThree"], ["Hidden"]);
        deck.Properties.Core.Title = "</title> & more";
        TextBody list = ((AutoShape)deck.Slides[0].Shapes.Shapes[1]).TextBody!;
        for (int i = 0; i < list.Paragraphs.Count; i++)
        {
            list.Paragraphs[i].Properties.Bullet = new Bullet.AutoNumber(AutoNumberScheme.ArabicPeriod, 3);
            list.Paragraphs[i].Properties.Level = i == 1 ? 1 : 0;
        }

        _ = list.Paragraphs[2].AppendLineBreak();
        _ = list.Paragraphs[2].AppendRun("after a break");
        AutoShape arabic = deck.Slides[0].Shapes.Shapes.AddTextBox(HtmlDeck.Box(20, 300, 300, 40), "\u0645\u0631\u062D\u0628\u0627");
        arabic.TextBody!.Paragraphs[0].Properties.RightToLeft = true;
        arabic.TextBody.Paragraphs[0].Runs.First().Properties.Language = "ar-SA";
        Table table = HtmlDeck.AddTable(deck.Slides[1], [["a", "b"], ["c", "d"], ["e", "f"]]);
        _ = table.MergeCells(new TableRange(0, 0, 1, 2));
        deck.Slides[1].Hidden = true;
        deck.Slides[1].Name = "A <hidden> slide";
        return deck;
    }

    [GeneratedRegex(@"(?<=powersharp-|PowerSharp )\d+\.\d+\.\d+(-[0-9a-z]+(\.\d+)*)*")]
    private static partial Regex Version();
}
