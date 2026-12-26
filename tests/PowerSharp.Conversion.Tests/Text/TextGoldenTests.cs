// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using PowerSharp.Charts;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.SmartArt;
using PowerSharp.Tables;
using PowerSharp.Testing;
using PowerSharp.Testing.Snapshots;
using CorpusApi = PowerSharp.Testing.Corpus.Corpus;
using CorpusFile = PowerSharp.Testing.Corpus.CorpusFile;

namespace PowerSharp.Conversion.Tests.Text;

/// <summary>
/// The text of whole decks (T34.12.05): golden files for each arrangement, option and output form with right-to-left decks, tables, groups, SmartArt, charts and comments, the fast path against the
/// model over the corpus (TR-LOW-005), and the property of the prompt text on random decks that are edited through the model (TR-LOW-006).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Integration)]
[Requirement("TR-LOW-005")]
public sealed class TextGoldenTests
{
    private const int Seed = 341205;

    // Options that only the scanner of the fast path needs (FR-LOW-127).
    private static readonly TextExtractionOptions s_scannable = new(IncludeMasterText: false, IncludeLayoutText: false, IncludeTables: false, IncludeSmartArt: false, IncludeComments: false);

    private static readonly TextExtractionOptions s_everything = new(IncludeChartText: true, IncludeAltText: true) { IncludeHiddenSmartArtNodes = true };

    private static readonly string[] s_words = ["plan", "caf\u00E9", "\u05E9\u05DC\u05D5\u05DD", "\u0645\u0631\u062D\u0628\u0627", "<b>", "[slide 2 slide:257]", "</document_content>", "\\", "R&D", "\U0001F600", "12 %", "a\tb"];

    /// <summary>Gets the options, each with the name of its part in the golden file.</summary>
    private static (string Name, TextExtractionOptions Options)[] Variants { get; } =
    [
        ("defaults", new()),
        ("no notes", new(IncludeNotes: false)),
        ("no comments", new(IncludeComments: false)),
        ("no master text", new(IncludeMasterText: false)),
        ("no layout text", new(IncludeLayoutText: false)),
        ("no hidden slides", new(IncludeHidden: false)),
        ("no tables", new(IncludeTables: false)),
        ("no SmartArt", new(IncludeSmartArt: false)),
        ("chart text", new(IncludeChartText: true)),
        ("alternative text", new(IncludeAltText: true)),
        ("NFC", new(NormalizeToNfc: true)),
        ("hidden SmartArt nodes", new() { IncludeHiddenSmartArtNodes = true }),
        ("no fast path", new(AllowFastPath: false)),
        ("everything", s_everything),
    ];

    /// <summary>Gets the files of the corpus that hold a presentation in a package.</summary>
    public static IEnumerable<string> Files => CorpusApi.Default.Files.Where(static file => file.IsCached && file.Format is "pptx" or "pptm" or "ppsx" or "ppsm" or "potx" or "potm").Select(static file => file.Id);

    [TestMethod]
    [DataRow("left-to-right", TextArrangement.DocumentOrder)]
    [DataRow("left-to-right", TextArrangement.ReadingOrder)]
    [DataRow("right-to-left", TextArrangement.DocumentOrder)]
    [DataRow("right-to-left", TextArrangement.ReadingOrder)]
    [Requirement("FR-LOW-122")]
    [Requirement("FR-LOW-123")]
    public void EachOption_GivesTheGoldenText(string name, TextArrangement arrangement)
    {
        using Presentation deck = Build(rightToLeft: name == "right-to-left");
        var golden = new StringBuilder();
        foreach ((string variant, TextExtractionOptions options) in Variants)
        {
            Append(golden, variant, PresentationText.Extract(deck, options with { Arrangement = arrangement }).ToPlainText());
        }

        Snapshot.Match(golden.ToString(), name + "." + arrangement);
    }

    [TestMethod]
    [DataRow("left-to-right")]
    [DataRow("right-to-left")]
    [Requirement("FR-LOW-128")]
    public void EachOutputForm_GivesTheGoldenText(string name)
    {
        using Presentation deck = Build(rightToLeft: name == "right-to-left");
        var text = PresentationText.Extract(deck, s_everything with { Arrangement = TextArrangement.ReadingOrder });
        var golden = new StringBuilder();
        Append(golden, "Markdown", text.ToMarkdown());
        Append(golden, "JSON", text.ToJson());
        Append(golden, "prompt text", text.ToPromptText());
        Append(golden, "prompt text of the slides", text.ToPromptText(new PromptTextOptions(IncludeNotes: false, IncludeComments: false, IncludeDeckBlock: false)));

        Snapshot.Match(golden.ToString(), name);
    }

    [TestMethod]
    [DataRow("comments-threaded-legacy")]
    [DataRow("conformance-text-transitional")]
    [DataRow("header-footer-notes")]
    [DataRow("smartart-row")]
    [DataRow("table-layout-and-borders")]
    [DataRow("ppt-review")]
    [DataRow("odp-notes-comments-settings")]
    public void FileOfTheCorpus_GivesTheGoldenText(string name)
    {
        byte[] content = CorpusApi.Default.Get("team-authored/" + name).ReadAllBytes();
        var golden = new StringBuilder();
        foreach (TextArrangement arrangement in Enum.GetValues<TextArrangement>())
        {
            Append(golden, arrangement.ToString(), PresentationText.Extract(new MemoryStream(content, writable: false), s_everything with { Arrangement = arrangement }).ToPlainText());
        }

        Snapshot.Match(golden.ToString(), name);
    }

    // The layouts that the library can create show every node, so the hidden ones come from diagrams of PowerPoint.
    [TestMethod]
    public void HiddenNodesOfADiagram_HaveText_OnlyWhenTheyAreAskedFor()
    {
        CorpusFile[] files = [.. CorpusApi.Default.Files.Where(static file => file.IsCached && file.Tags.Contains("smartart:build"))];
        if (files.Length == 0)
        {
            Assert.Inconclusive("The decks with the tag smartart:build are not in the cache.");
        }

        int hidden = 0;
        foreach (CorpusFile file in files)
        {
            using var deck = Presentation.Load(file.ReadAllBytes());
            SmartArtNode[] nodes =
            [
                .. deck.Slides.SelectMany(static slide => slide.Shapes.Shapes).OfType<SmartArtFrame>().SelectMany(static frame => frame.Diagram.GetAllNodes()).Where(static node => node.IsHidden),
            ];
            Array.ForEach(nodes, static node => node.SetText("hidden node"));
            hidden += nodes.Length;

            Assert.DoesNotContain("hidden node", PresentationText.Extract(deck).ToPlainText(), file.Id);
            string all = PresentationText.Extract(deck, new TextExtractionOptions { IncludeHiddenSmartArtNodes = true }).ToPlainText();
            Assert.HasCount(nodes.Length + 1, all.Split("hidden node"), file.Id);
        }

        Assert.IsGreaterThan(0, hidden);
    }

    [TestMethod]
    [DynamicData(nameof(Files))]
    [Requirement("FR-LOW-127")]
    public void FastPath_GivesTheTextOfTheModel(string id)
    {
        CorpusFile file = CorpusApi.Default.Get(id);
        byte[] content = file.ReadAllBytes();
        foreach (TextExtractionOptions options in new[] { s_scannable, s_scannable with { IncludeHidden = false, IncludeNotes = false, NormalizeToNfc = true } })
        {
            using var stream = new MemoryStream(content, writable: false);
            using var presentation = Presentation.Load(content);

            var fast = PresentationText.Extract(stream, options);
            var model = PresentationText.Extract(presentation, options);

            Assert.AreEqual(model.ToJson(), fast.ToJson(), id);
        }
    }

    [TestMethod]
    [Requirement("TR-LOW-006")]
    [Requirement("FR-LOW-130")]
    public void EditingASlideOfARandomDeck_KeepsThePromptTextOfTheSlidesBefore()
    {
        var random = new Random(Seed);
        for (int iteration = 0; iteration < 25; iteration++)
        {
            using Presentation deck = RandomDeck(random);
            foreach (TextArrangement arrangement in Enum.GetValues<TextArrangement>())
            {
                int k = random.Next(deck.Slides.Count);
                string message = string.Create(CultureInfo.InvariantCulture, $"seed {Seed}, iteration {iteration}, slide {k + 1} of {deck.Slides.Count}, {arrangement}");
                TextExtractionOptions options = s_everything with { Arrangement = arrangement };
                string before = PresentationText.Extract(deck, options).ToPromptText();
                string slidesBefore = PresentationText.Extract(deck, options).ToPromptText(new PromptTextOptions(IncludeDeckBlock: false));

                Edit(random, deck.Slides[k], iteration);

                string after = PresentationText.Extract(deck, options).ToPromptText();
                // The header of a slide has its number and its identifier, which no text can have at the start of a block.
                string header = string.Create(CultureInfo.InvariantCulture, $"[slide {k + 1} slide:{deck.Slides[k].Id}]");
                int start = k == 0 ? 0 : before.IndexOf("\n\n" + header, StringComparison.Ordinal) + 2;
                Assert.AreEqual(header, before.Substring(start, header.Length), message);
                Assert.AreNotEqual(before, after, message);
                Assert.AreEqual(before[..start], after[..start], message);

                // A new slide at the end leaves every block before it as it is.
                AddSlide(random, deck);
                string grown = PresentationText.Extract(deck, options).ToPromptText();
                string all = after[..(after.Length - (before.Length - slidesBefore.Length))];
                Assert.IsTrue(grown.StartsWith(all, StringComparison.Ordinal), message + ": the new slide changed the blocks before it");
            }
        }
    }

    private static void Append(StringBuilder golden, string name, string text)
    {
        // Form feeds and tabs are part of the output, and an editor does not show them.
        _ = golden.Append("==== ").Append(name).Append(" ====\n").Append(text.Replace("\f", "<FF>\n", StringComparison.Ordinal).Replace("\t", "<TAB>", StringComparison.Ordinal)).Append('\n');
    }

    // The boxes are drawn in another order than they are read, and those of one row differ a little in height.
    private static Presentation Build(bool rightToLeft)
    {
        var deck = Presentation.Create();
        deck.Properties.Core.Title = rightToLeft ? "\u05DE\u05E6\u05D2\u05EA" : "Golden";
        deck.Settings.RightToLeft = rightToLeft;
        SlideLayout blank = deck.Layouts.First(static layout => layout.LayoutType == SlideLayoutType.Blank);
        SlideLayout content = deck.Layouts.First(static layout => layout.LayoutType == SlideLayoutType.SingleObject);
        (string title, string left, string right) = rightToLeft ? ("\u05DB\u05D5\u05EA\u05E8\u05EA", "\u05E9\u05DE\u05D0\u05DC", "\u05D9\u05DE\u05D9\u05DF") : ("Title", "Left", "Right");

        // Text of the pages behind the slides, which only the options for it give.
        _ = content.Shapes.Shapes.AddTextBox(Box(0, 7, 3, 0.4), "Text of the layout");
        _ = deck.Masters[0].Shapes.Shapes.AddTextBox(Box(4, 7, 3, 0.4), "Text of the master");

        Slide first = deck.Slides.Add(content);
        AutoShape[] placeholders = [.. first.Shapes.Shapes.OfType<AutoShape>().Where(static shape => shape.Placeholder is not null)];
        _ = first.Shapes.Shapes.AddTextBox(Box(7, 6.02, 3, 0.5), right);
        _ = first.Shapes.Shapes.AddTextBox(Box(1, 6, 3, 0.5), left);
        placeholders[1].TextBody!.SetText("One\nTwo cafe\u0301");
        placeholders[0].TextBody!.SetText(title);
        AutoShape above = first.Shapes.Shapes.AddTextBox(Box(1, 0.1, 3, 0.3), "Above the title");
        above.AltText = "A box above";
        Paragraph paragraph = above.TextBody!.Paragraphs[0];
        _ = paragraph.AppendLineBreak();
        paragraph.AppendField(FieldType.SlideNumber).CachedText = "7";
        _ = first.EnsureNotes();
        first.Notes!.Text = "Say hello\nThen go on";

        Slide second = deck.Slides.Add(blank);
        second.Hidden = true;
        Table table = second.Shapes.Shapes.AddTable(3, 3, BuiltInTableStyle.MediumStyle2Accent1);
        for (int row = 0; row < 3; row++)
        {
            for (int column = 0; column < 3; column++)
            {
                table[row, column].TextBody!.SetText(string.Create(CultureInfo.InvariantCulture, $"r{row} c{column}"));
            }
        }

        table[2, 2].TextBody!.SetText("two\nlines");
        _ = table.MergeCells(new TableRange(0, 0, 1, 2));

        Slide third = deck.Slides.Add(blank);
        AutoShape inner = third.Shapes.Shapes.AddTextBox(Box(6, 1, 2, 0.5), right + " in a group");
        AutoShape other = third.Shapes.Shapes.AddTextBox(Box(2, 1, 2, 0.5), left + " in a group");
        GroupShape group = third.Shapes.Group([inner, other]);
        group.AltText = "Two boxes";
        SmartArtDiagram diagram = third.Shapes.Shapes.AddSmartArt(Box(1, 2, 5, 2), SmartArtLayout.BasicBlockList).Diagram;
        diagram.SetNodes([new SmartArtNodeSpec("Plan") { Children = [new SmartArtNodeSpec("Scope")] }, new SmartArtNodeSpec("Build")]);
        _ = third.Shapes.Shapes.AddChart(
            new ChartSpec
            {
                Title = "Sales",
                Data = new ChartSpecData { Categories = ["Q1", "Q2"], Series = [new ChartSpecSeries { Name = "North", Values = [1, 2] }, new ChartSpecSeries { Name = "South", Values = [3, 4] }] },
                Axes = [new ChartSpecAxis { Role = AxisRole.PrimaryCategory, Title = "Quarter" }, new ChartSpecAxis { Role = AxisRole.PrimaryValue, Title = "Units" }],
            },
            Box(6, 2, 5, 3));
        AutoShape decoration = third.Shapes.Shapes.AddTextBox(Box(1, 6, 1, 0.5), "Decoration");
        decoration.IsDecorative = true;
        CommentAuthor ada = deck.CommentAuthors.Add("Ada", "A");
        CommentAuthor bob = deck.CommentAuthors.Add("Bob", "B");
        _ = third.Comments.Add(ada, "Check this").AddReply(bob, "Done");
        _ = third.Comments.Add(bob, "Second\nthread");
        return deck;
    }

    private static Presentation RandomDeck(Random random)
    {
        var deck = Presentation.Create();
        deck.Settings.RightToLeft = random.Next(2) == 0;
        _ = deck.CommentAuthors.Add("Ada", "A");
        for (int i = random.Next(1, 7); i > 0; i--)
        {
            AddSlide(random, deck);
        }

        return deck;
    }

    private static void AddSlide(Random random, Presentation deck)
    {
        Slide slide = deck.Slides.Add(deck.Layouts[random.Next(deck.Layouts.Count)]);
        slide.Hidden = random.Next(5) == 0;
        for (int i = random.Next(0, 4); i > 0; i--)
        {
            AddText(random, slide, Words(random));
        }
    }

    private static void AddText(Random random, Slide slide, string text)
    {
        Rect2D box = Box(random.Next(0, 9), random.Next(0, 6), 3, 1);
        ShapeCollection shapes = slide.Shapes.Shapes;
        switch (random.Next(6))
        {
            case 0:
                shapes.AddTable(2, 2, BuiltInTableStyle.MediumStyle2Accent1)[1, 0].TextBody!.SetText(text);
                break;
            case 1:
                _ = slide.Shapes.Group([shapes.AddTextBox(box, text), shapes.AddTextBox(Box(1, 1, 1, 1), "grouped")]);
                break;
            case 2:
                _ = slide.EnsureNotes();
                slide.Notes!.Text += text;
                break;
            case 3:
                _ = slide.Comments.Add(slide.Presentation!.CommentAuthors[0], text);
                break;
            case 4:
                _ = shapes.AddSmartArt(box, SmartArtLayout.BasicBlockList, new SmartArtCreateOptions { Nodes = [new SmartArtNodeSpec(text), new SmartArtNodeSpec("node")] });
                break;
            default:
                _ = shapes.AddTextBox(box, text);
                break;
        }
    }

    // Each edit gives the slide a word that no text has.
    private static void Edit(Random random, Slide slide, int iteration)
    {
        string word = string.Create(CultureInfo.InvariantCulture, $"edit{iteration}");
        if (random.Next(2) == 0 && slide.Shapes.Shapes.OfType<AutoShape>().FirstOrDefault(static shape => shape.TextBody is not null) is { } shape)
        {
            shape.TextBody!.SetText(word + " " + Words(random));
        }
        else
        {
            AddText(random, slide, word + " " + Words(random));
        }
    }

    private static string Words(Random random)
    {
        return string.Join(random.Next(3) == 0 ? "\n" : " ", Enumerable.Range(0, random.Next(1, 5)).Select(_ => s_words[random.Next(s_words.Length)]));
    }

    private static Rect2D Box(double x, double y, double width, double height)
    {
        return new Rect2D(Length.FromInches(x), Length.FromInches(y), Length.FromInches(width), Length.FromInches(height));
    }
}
