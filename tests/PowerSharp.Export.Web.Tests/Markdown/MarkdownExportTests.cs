// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Reflection;
using System.Text;
using PowerSharp.Rendering.Export;
using PowerSharp.Testing;

namespace PowerSharp.Export.Web.Tests;

/// <summary>
/// Tests of the Markdown entry points and the options (T30.18.01, FR-WEB-230, FR-WEB-232, FR-WEB-244, FR-WEB-253): the deck title and
/// slide headings read from a presentation, the file that <c>SaveAsMarkdown</c> writes, <c>ToMarkdown</c>, the defaults of spec 30
/// section 3.7 and the refusal of options that cannot work.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-WEB-230")]
[Requirement("FR-WEB-232")]
[Requirement("FR-WEB-244")]
[Requirement("FR-WEB-253")]
public sealed class MarkdownExportTests
{
    private static readonly string[] s_presentationFile = ["presentation.md"];
    private static readonly string[] s_docsFile = ["docs/deck.md"];
    private static readonly string[] s_exportTypes = ["Sequential", "TextOnly", "Visual"];
    private static readonly string[] s_newLines = ["CrLf", "Lf", "Cr"];
    private static readonly string[] s_repeatedSpaces = ["None", "AlternateToNbsp", "AllButFirstToNbsp"];
    private static readonly string[] s_profiles = ["Standard", "LlmFriendly", "PowerSharpRoundTrip"];

    private static Func<Slide, string?> Titles(params (int Number, string Title)[] titles)
    {
        return slide => titles.Where(t => t.Number == slide.Number).Select(t => t.Title).FirstOrDefault();
    }

    private static string Render(Presentation presentation, MarkdownExportOptions? options = null, Func<Slide, string?>? titleOf = null)
    {
        return MarkdownExport.Render(presentation, options, titleOf, CancellationToken.None, out MarkdownDeck _);
    }

    // ------------------------------------------------------------------ the document

    [TestMethod]
    public void ToMarkdown_OfAnEmptyPresentation_IsTheFallbackDeckHeading()
    {
        using var presentation = Presentation.Create();

        Assert.AreEqual("# Presentation\n", presentation.ToMarkdown());
    }

    [TestMethod]
    public void ToMarkdown_WithoutSlideTitles_WritesTheFallbackHeadingOfEachSlide()
    {
        using Presentation presentation = DeckBuilder.WithSlides(3);

        Assert.AreEqual("# Presentation\n\n## Slide 1\n\n## Slide 2\n\n## Slide 3\n", presentation.ToMarkdown());
    }

    [TestMethod]
    public void DeckTitle_IsTheTitleProperty()
    {
        using Presentation presentation = DeckBuilder.WithSlides(1);
        presentation.Properties.Core.Title = "Annual report";

        Assert.AreEqual("# Annual report\n\n## Slide 1\n", presentation.ToMarkdown());
    }

    [TestMethod]
    public void DeckTitle_WithoutTheProperty_IsTheTitleOfTheFirstSlide()
    {
        using Presentation presentation = DeckBuilder.WithSlides(2);

        string markdown = Render(presentation, titleOf: Titles((1, "Welcome"), (2, "Agenda")));

        Assert.AreEqual("# Welcome\n\n## Welcome\n\n## Agenda\n", markdown);
    }

    [TestMethod]
    public void DeckTitle_ThePropertyWinsOverTheFirstSlide_AndABlankPropertyDoesNot()
    {
        using Presentation presentation = DeckBuilder.WithSlides(1);
        Func<Slide, string?> titles = Titles((1, "Welcome"));

        presentation.Properties.Core.Title = "Annual report";
        Assert.AreEqual("# Annual report\n\n## Welcome\n", Render(presentation, titleOf: titles));

        presentation.Properties.Core.Title = " \t ";
        Assert.AreEqual("# Welcome\n\n## Welcome\n", Render(presentation, titleOf: titles));
    }

    [TestMethod]
    public void SlideHeading_FallbackUsesTheSlideNumber_NotThePosition()
    {
        using Presentation presentation = DeckBuilder.WithSlides(2);
        presentation.FirstSlideNumber = 10;

        Assert.AreEqual("# Presentation\n\n## Slide 10\n\n## Slide 11\n", presentation.ToMarkdown());
    }

    [TestMethod]
    public void HiddenSlides_AreLeftOutByDefault_AndKeepTheNumbersOfTheOthers()
    {
        using Presentation presentation = DeckBuilder.WithSlides(3, hidden: [2]);

        Assert.AreEqual("# Presentation\n\n## Slide 1\n\n## Slide 3\n", presentation.ToMarkdown());
    }

    [TestMethod]
    public void HiddenSlides_WithTheOption_AreWrittenAndMarked()
    {
        using Presentation presentation = DeckBuilder.WithSlides(3, hidden: [2]);

        string markdown = Render(presentation, new MarkdownExportOptions { IncludeHiddenSlides = true }, Titles((2, "Backup")));

        Assert.AreEqual("# Presentation\n\n## Slide 1\n\n## Backup (hidden)\n\n## Slide 3\n", markdown);
    }

    [TestMethod]
    public void DeckTitle_NeverComesFromAHiddenSlideThatIsLeftOut()
    {
        using Presentation presentation = DeckBuilder.WithSlides(2, hidden: [1]);

        string markdown = Render(presentation, titleOf: Titles((1, "Secret"), (2, "Public")));

        Assert.AreEqual("# Public\n\n## Public\n", markdown);
    }

    [TestMethod]
    public void ToMarkdown_IsDeterministic_HasOnlyLf_AndNoTrailingWhitespace()
    {
        using Presentation presentation = DeckBuilder.WithSlides(4, hidden: [3]);
        presentation.Properties.Core.Title = "Deck \r\n with \t breaks ";
        Func<Slide, string?> titles = Titles((1, "A  "), (2, "\tB\r\n"));

        string first = Render(presentation, titleOf: titles);
        string second = Render(presentation, titleOf: titles);

        Assert.AreEqual(first, second);
        Assert.AreEqual("# Deck with breaks\n\n## A\n\n## B\n\n## Slide 4\n", first);
        Assert.IsFalse(first.Contains('\r'), "Only LF is written.");
        Assert.IsTrue(first.EndsWith('\n') && !first.EndsWith("\n\n", StringComparison.Ordinal), "The text ends with exactly one LF.");
        Assert.IsFalse(first.Split('\n').Any(static line => line.EndsWith(' ') || line.EndsWith('\t')), "No line ends in white space.");
    }

    [TestMethod]
    public void Export_DoesNotChangeThePresentation()
    {
        using Presentation presentation = DeckBuilder.WithSlides(2);
        presentation.Properties.Core.Title = "Deck";
        long version = presentation.Version;

        _ = presentation.ToMarkdown();
        _ = presentation.SaveAsMarkdown(new MemoryExportOutput());

        Assert.AreEqual(version, presentation.Version);
    }

    // ------------------------------------------------------------------ SaveAsMarkdown

    [TestMethod]
    public void SaveAsMarkdown_WritesOneUtf8FileWithoutByteOrderMark_AndReportsIt()
    {
        using Presentation presentation = DeckBuilder.WithSlides(2);
        presentation.Properties.Core.Title = "Übersicht \U0001F600";
        var output = new MemoryExportOutput();

        MarkdownExportResult result = presentation.SaveAsMarkdown(output);

        string expected = "# Übersicht \U0001F600\n\n## Slide 1\n\n## Slide 2\n";
        byte[] expectedBytes = [.. "# "u8, .. "Übersicht "u8, 0xF0, 0x9F, 0x98, 0x80, .. "\n\n## Slide 1\n\n## Slide 2\n"u8];
        CollectionAssert.AreEqual(s_presentationFile, output.Files.Keys.ToArray());
        CollectionAssert.AreEqual(expectedBytes, output.Files["presentation.md"].ToArray());
        Assert.AreNotEqual(0xEF, output.Files["presentation.md"].Span[0], "No byte order mark.");
        Assert.AreEqual(expected, Encoding.UTF8.GetString(output.Files["presentation.md"].Span));

        CollectionAssert.AreEqual(s_presentationFile, result.Files.ToArray());
        Assert.AreEqual("markdown", result.Summary.Format);
        Assert.AreEqual(2, result.Summary.PageCount);
        Assert.AreEqual((long)expectedBytes.Length, result.Summary.BytesWritten);
        Assert.IsEmpty(result.Summary.Diagnostics);
        Assert.AreEqual(
            new MarkdownFeatureSet(true, true, true, HardBreakStyle.Backslash, MathSyntax.None, SuperscriptSyntax.Html, true, ImageSizeSyntax.Html),
            result.FeaturesUsed);
    }

    [TestMethod]
    public void SaveAsMarkdown_WritesTheFileNamedByTheOption_AndCountsTheSlidesThatAreWritten()
    {
        using Presentation presentation = DeckBuilder.WithSlides(3, hidden: [1, 3]);
        var output = new MemoryExportOutput();

        MarkdownExportResult result = presentation.SaveAsMarkdown(output, new MarkdownExportOptions { FileName = "docs/deck.md" });

        CollectionAssert.AreEqual(s_docsFile, output.Files.Keys.ToArray());
        CollectionAssert.AreEqual(s_docsFile, result.Files.ToArray());
        Assert.AreEqual(1, result.Summary.PageCount);
        Assert.AreEqual("# Presentation\n\n## Slide 2\n", Encoding.UTF8.GetString(output.Files["docs/deck.md"].Span));
    }

    [TestMethod]
    public void SaveAsMarkdown_ToTheSameText_AsToMarkdown()
    {
        using Presentation presentation = DeckBuilder.WithSlides(3, hidden: [2]);
        var output = new MemoryExportOutput();

        _ = presentation.SaveAsMarkdown(output);

        Assert.AreEqual(presentation.ToMarkdown(), Encoding.UTF8.GetString(output.Files["presentation.md"].Span));
    }

    [TestMethod]
    public void SaveAsMarkdown_WhenTheFileExists_ThrowsIOException()
    {
        using Presentation presentation = DeckBuilder.WithSlides(1);
        var output = new MemoryExportOutput();
        output.CreateFile("presentation.md", "text/markdown").Dispose();

        _ = Assert.ThrowsExactly<IOException>(() => presentation.SaveAsMarkdown(output));
    }

    [TestMethod]
    public void SaveAsMarkdown_WithACancelledToken_ThrowsAndCreatesNoFile()
    {
        using Presentation presentation = DeckBuilder.WithSlides(2);
        var output = new MemoryExportOutput();
        using var source = new CancellationTokenSource();
        source.Cancel();

        _ = Assert.ThrowsExactly<OperationCanceledException>(() => presentation.SaveAsMarkdown(output, ct: source.Token));

        Assert.IsFalse(output.Exists("presentation.md"));
    }

    [TestMethod]
    public void SaveAsMarkdown_ReportsEachSlideToTheProgressReceiver()
    {
        using Presentation presentation = DeckBuilder.WithSlides(2);
        var reports = new List<ExportProgress>();
        var options = new MarkdownExportOptions { Runtime = new ExportRuntimeOptions { Progress = new ListProgress(reports) } };

        _ = presentation.SaveAsMarkdown(new MemoryExportOutput(), options);

        CollectionAssert.AreEqual(new[] { new ExportProgress(1, 2, "write"), new ExportProgress(2, 2, "write") }, reports);
    }

    [TestMethod]
    public void EntryPoints_RefuseNullArguments()
    {
        using Presentation presentation = DeckBuilder.WithSlides(1);

        _ = Assert.ThrowsExactly<ArgumentNullException>(() => MarkdownExport.ToMarkdown(null!));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => MarkdownExport.SaveAsMarkdown(null!, new MemoryExportOutput()));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => presentation.SaveAsMarkdown(null!));
    }

    [TestMethod]
    public void EntryPoints_RefuseInvalidOptionsBeforeAnyFileIsCreated()
    {
        using Presentation presentation = DeckBuilder.WithSlides(1);
        var output = new MemoryExportOutput();
        var options = new MarkdownExportOptions { FileName = "../escape.md" };

        ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(() => presentation.SaveAsMarkdown(output, options));
        Assert.AreEqual("FileName", exception.ParamName);
        Assert.IsEmpty(output.Files);

        exception = Assert.ThrowsExactly<ArgumentException>(() => presentation.ToMarkdown(options));
        Assert.AreEqual("FileName", exception.ParamName);
    }

    // ------------------------------------------------------------------ the options

    [TestMethod]
    public void Options_HaveTheDefaultsOfSpecSection37()
    {
        var options = new MarkdownExportOptions();

        Assert.AreEqual(MarkdownFlavor.Default, options.Flavor);
        Assert.AreEqual(MarkdownProfile.Standard, options.Profile);
        Assert.AreEqual(MarkdownExportType.Sequential, options.ExportType);
        Assert.AreEqual("presentation.md", options.FileName);
        Assert.AreEqual("images", options.ImagesFolder);
        Assert.AreEqual(string.Empty, options.BaseUrl);
        Assert.AreEqual(MarkdownNewLine.Lf, options.NewLine);
        Assert.AreEqual(RepeatedSpaceHandling.None, options.RepeatedSpaces);
        Assert.IsFalse(options.RemoveEmptyLines);
        Assert.IsFalse(options.IncludeHiddenSlides);
        Assert.IsTrue(options.IncludeNotes);
        Assert.IsFalse(options.IncludeComments);
        Assert.IsFalse(options.ShowSlideNumbers);
        Assert.AreEqual("Slide {0}", options.SlideNumberFormat);
        Assert.IsFalse(options.IncludeRefs);
        Assert.IsNull(options.ImageSaving);
        Assert.IsNotNull(options.Runtime);
        options.Validate();
    }

    [TestMethod]
    public void Options_FlavorEnumHasTheTwentyFourFlavorsOfTheSpec()
    {
        string[] expected =
        [
            "Default", "CommonMark", "Github", "GitLab", "Gruber", "MultiMarkdown", "MarkdownExtra", "Pandoc", "Kramdown", "Markua", "Maruku",
            "Markdown2", "Remarkable", "Showdown", "Ghost", "Haroopad", "IaWriter", "Redcarpet", "ScholarlyMarkdown", "Taiga", "Trello",
            "S9ETextFormatter", "XWiki", "StackOverflow",
        ];

        CollectionAssert.AreEqual(expected, Enum.GetNames<MarkdownFlavor>());
        Assert.AreEqual(24, Enum.GetValues<MarkdownFlavor>().Length);
        CollectionAssert.AreEqual(s_exportTypes, Enum.GetNames<MarkdownExportType>());
        CollectionAssert.AreEqual(s_newLines, Enum.GetNames<MarkdownNewLine>());
        CollectionAssert.AreEqual(s_repeatedSpaces, Enum.GetNames<RepeatedSpaceHandling>());
        CollectionAssert.AreEqual(s_profiles, Enum.GetNames<MarkdownProfile>());
    }

    [TestMethod]
    public void Options_EveryFlavorIsAccepted()
    {
        foreach (MarkdownFlavor flavor in Enum.GetValues<MarkdownFlavor>())
        {
            new MarkdownExportOptions { Flavor = flavor }.Validate();
        }
    }

    [TestMethod]
    [DataRow("FileName", "../x.md")]
    [DataRow("FileName", "/abs/x.md")]
    [DataRow("FileName", "a\\b.md")]
    [DataRow("FileName", "c:x.md")]
    [DataRow("FileName", "")]
    [DataRow("FileName", null)]
    [DataRow("ImagesFolder", "../images")]
    [DataRow("ImagesFolder", "/images")]
    [DataRow("ImagesFolder", null)]
    [DataRow("SlideNumberFormat", "{2}")]
    [DataRow("SlideNumberFormat", "{0} {0}")]
    [DataRow("SlideNumberFormat", "{0")]
    [DataRow("SlideNumberFormat", null)]
    [DataRow("BaseUrl", null)]
    public void Options_ThatCannotWork_AreRefusedWithThePropertyName(string property, string? value)
    {
        MarkdownExportOptions options = property switch
        {
            "FileName" => new MarkdownExportOptions { FileName = value! },
            "ImagesFolder" => new MarkdownExportOptions { ImagesFolder = value! },
            "SlideNumberFormat" => new MarkdownExportOptions { SlideNumberFormat = value! },
            "BaseUrl" => new MarkdownExportOptions { BaseUrl = value! },
            _ => throw new InvalidOperationException("Unknown property " + property),
        };

        ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(options.Validate);

        Assert.AreEqual(property, exception.ParamName);
    }

    [TestMethod]
    public void Options_WithAnEnumerationValueThatIsNoMember_AreRefused()
    {
        var cases = new (string Property, MarkdownExportOptions Options)[]
        {
            ("Flavor", new MarkdownExportOptions { Flavor = (MarkdownFlavor)24 }),
            ("Profile", new MarkdownExportOptions { Profile = (MarkdownProfile)3 }),
            ("ExportType", new MarkdownExportOptions { ExportType = (MarkdownExportType)(-1) }),
            ("NewLine", new MarkdownExportOptions { NewLine = (MarkdownNewLine)3 }),
            ("RepeatedSpaces", new MarkdownExportOptions { RepeatedSpaces = (RepeatedSpaceHandling)9 }),
        };

        foreach ((string property, MarkdownExportOptions options) in cases)
        {
            ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(options.Validate);
            Assert.AreEqual(property, exception.ParamName);
        }
    }

    [TestMethod]
    public void Options_ARelativePathWithFoldersIsAccepted()
    {
        new MarkdownExportOptions { FileName = "out/docs/deck.md", ImagesFolder = "out/docs/images", SlideNumberFormat = "{0} of {1}", BaseUrl = "https://example.org/a/" }.Validate();
    }

    /// <summary>A progress receiver that records each report on the calling thread.</summary>
    private sealed class ListProgress(List<ExportProgress> reports) : IProgress<ExportProgress>
    {
        public void Report(ExportProgress value)
        {
            reports.Add(value);
        }
    }

    /// <summary>
    /// Builds decks for these tests. The document model has no public operation yet to add a slide (E07), and this project is not
    /// granted access to the internals of <c>PowerSharp</c>, so the builder reaches the members that the format readers use by
    /// reflection, as the export tests of the rendering layer do. When the public operations exist, only this class changes.
    /// </summary>
    internal static class DeckBuilder
    {
        private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        internal static Presentation WithSlides(int count, int[]? hidden = null)
        {
            var presentation = Presentation.Create();
            for (int position = 1; position <= count; position++)
            {
                var slide = (Slide)Activator.CreateInstance(typeof(Slide), Any, binder: null, [presentation], culture: null)!;
                object ids = typeof(Presentation).GetProperty("PageIds", Any)!.GetValue(presentation)!;
                _ = ids.GetType().GetMethod("AssignNewId", Any)!.Invoke(ids, [slide]);
                _ = presentation.Slides.GetType().GetMethod("AttachLast", Any)!.Invoke(presentation.Slides, [slide]);
                slide.Hidden = hidden is not null && Array.IndexOf(hidden, position) >= 0;
            }

            return presentation;
        }
    }
}
