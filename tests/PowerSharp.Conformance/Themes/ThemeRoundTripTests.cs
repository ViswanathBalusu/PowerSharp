// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using PowerSharp.Conformance.DocumentModel;
using PowerSharp.Conformance.RoundTrip;
using PowerSharp.Testing;
using PowerSharp.Testing.Corpus;

namespace PowerSharp.Conformance.Themes;

/// <summary>
/// The round trip of the theme fixtures made with PowerPoint and LibreOffice (T08.01.08; TR-THM-002, FR-THM-004, SR-THM-009). The decks come from the corpus
/// (corpus/fixtures/themes/New-ThemeRoundTripDecks.ps1).
/// </summary>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("TR-THM-002")]
[Requirement("FR-THM-004")]
[Requirement("SR-THM-009")]
public sealed class ThemeRoundTripTests
{
    private const string Tag = "feature:fixture-theme";

    // As loaded, then with every slide and theme edited and restored, so that their writers run.
    [TestMethod]
    [DataRow(false, DisplayName = "as loaded")]
    [DataRow(true, DisplayName = "touched")]
    public void ThemeFixtures_RoundTripWithoutSemanticDiff(bool touched)
    {
        foreach (CorpusFile file in FixtureRoundTrip.PowerPointFixtures(Tag))
        {
            byte[] package = file.ReadAllBytes();

            IRoundTripSubject subject = RoundTripSubject.Create("pptx", FixtureRoundTrip.Load, (presentation, output) => Save(presentation, output, touched));
            RoundTripFileResult result = new RoundTripHarness(subject).RunFile(file.Id, package);
            string[] failures = [.. result.Failures.Where(static f => !IsAddedEmptyElement(f)).Select(static f => f.ToString())];
            Assert.AreNotEqual(RoundTripOutcome.Skipped, result.Outcome, file.Id + ": " + result.SkipReason);
            Assert.IsEmpty(failures, file.Id + (touched ? " (touched): " : ": ") + string.Join("\n", failures));
            if (touched)
            {
                continue;
            }

            // Nothing that holds theme data disappears.
            using Presentation presentation = FixtureRoundTrip.Load(package);
            CollectionAssert.AreEqual(ThemeParts(package), ThemeParts(FixtureRoundTrip.Save(presentation)), file.Id);
        }
    }

    [TestMethod]
    public void PowerPointThemeFixture_HasEveryComponentInTheModel()
    {
        CorpusFile[] files = [.. FixtureRoundTrip.PowerPointFixtures(Tag).Where(static f => !f.Id.Contains("libreoffice", StringComparison.Ordinal))];
        if (files.Length == 0)
        {
            Assert.Inconclusive("The corpus holds no PowerPoint fixture tagged " + Tag + ".");
        }

        foreach (CorpusFile file in files)
        {
            using Presentation presentation = FixtureRoundTrip.Load(file.ReadAllBytes());
            PowerSharp.Themes.Theme theme = presentation.Masters[0].Theme;

            Assert.AreEqual(2, presentation.Masters.Count, file.Id);
            Assert.AreEqual("Georgia", theme.Fonts.Major.Latin.Typeface, file.Id);
            Assert.AreEqual(2, theme.CustomColors.Count, file.Id);
            Assert.AreEqual(1, theme.ExtraColorSchemes.Count, file.Id);
            Assert.IsNotNull(theme.Family, file.Id);
        }
    }

    private static void Save(Presentation presentation, Stream output, bool touched)
    {
        if (touched)
        {
            foreach (Slide slide in presentation.Slides)
            {
                string? name = slide.Name;
                slide.Name = "touched";
                slide.Name = name;
            }

            foreach (SlideMaster master in presentation.Masters)
            {
                PowerSharp.Themes.Theme theme = master.Theme;
                string name = theme.Name;
                PowerSharp.Themes.ThemeFamily? family = theme.Family;
                theme.Name = "touched";
                theme.Name = name;
                theme.Family = family; // An edit clears the family (FR-THM-005).
            }
        }

        presentation.Save(output, DocumentFormat.Pptx, new SaveOptions { Statistics = StatisticsPolicy.Preserve });
    }

    // A regenerated part may gain an empty optional element that says nothing: <a:lstStyle/> in a text body (SR-TXT-120), and <a:objectDefaults/> and
    // <a:extraClrSchemeLst/> in a theme, which PowerPoint writes and LibreOffice leaves out. No chapter 36 normalization covers these yet.
    private static bool IsAddedEmptyElement(RoundTripFinding finding)
    {
        return finding is { Kind: "UnexpectedElement", Actual: "<a:lstStyle/>" or "<a:objectDefaults/>" or "<a:extraClrSchemeLst/>" };
    }

    private static string[] ThemeParts(byte[] package)
    {
        using var zip = new ZipArchive(new MemoryStream(package), ZipArchiveMode.Read);
        return [.. zip.Entries.Select(static e => e.FullName).Where(static n => n.StartsWith("ppt/theme/", StringComparison.Ordinal) && n.EndsWith(".xml", StringComparison.Ordinal)).Order(StringComparer.Ordinal)];
    }
}
