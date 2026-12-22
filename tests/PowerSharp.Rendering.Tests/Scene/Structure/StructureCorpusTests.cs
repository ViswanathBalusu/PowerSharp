// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Text.RegularExpressions;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Testing.Corpus;
using PowerSharp.Testing.Fonts;
using PowerSharp.Testing.Snapshots;
using PowerSharp.Tests.Diagnostics;

namespace PowerSharp.Rendering.Tests.Scene.Tagging;

/// <summary>
/// The structure of decks made in PowerPoint (FR-SCN-404 to FR-SCN-407). The snapshots were compared with the slides by hand; they hold the text of the
/// elements without white space, so that they do not depend on where lines break.
/// </summary>
[TestClass]
public sealed partial class StructureCorpusTests
{
    private const string Folder = "tests/PowerSharp.Rendering.Tests/Scene/Snapshots/structure";

    [TestMethod]
    [Timeout(60_000)]
    [DataRow("conformance-text-transitional")]
    [DataRow("conformance-drawing-transitional")]
    [DataRow("header-footer-all")]
    [DataRow("header-footer-no-title")]
    [DataRow("math-structures-3")]
    [DataRow("numbering-sequences")]
    [DataRow("placeholder-index-match")]
    [DataRow("placeholder-orphan")]
    [DataRow("placeholder-patched-type-fallback")]
    [DataRow("table-inset-borders")]
    [DataRow("text-paragraph-default-run")]
    [DataRow("variant-pptx")]
    public void Deck_HasItsStructure(string name)
    {
        CorpusFile? file = Corpus.Default.Files.FirstOrDefault(file => file.Id == "team-authored/" + name);
        if (file is not { IsCached: true })
        {
            Assert.Inconclusive("The deck is not in the corpus cache. Run: " + Corpus.FetchCommand);
        }

        using var presentation = Presentation.Load(file.CachePath);
        using var session = RenderSession.Create(presentation, new RenderOptions { Structure = StructureMode.Tagged }, TestFonts.Provider);
        var text = new StringBuilder();
        foreach (PageRef page in session.GetPages(PageSelection.AllSlides))
        {
            _ = text.Append(StructureDump.Of(session.BuildPage(page).DisplayList, text: true));
        }

        string received = RunsPattern().Replace(text.ToString(), static match => " [" + SpacePattern().Replace(match.Value.Replace("] [", string.Empty, StringComparison.Ordinal).Trim()[1..^1], string.Empty) + "]");
        string path = RepositoryFiles.Path($"{Folder}/{name}.txt");
        if (SnapshotMode.IsUpdateMode())
        {
            _ = Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, received);
        }

        Assert.AreEqual(Snapshot.Normalize(File.ReadAllText(path)), Snapshot.Normalize(received));
    }

    [GeneratedRegex(@"( \[[^\n]*\])+$", RegexOptions.Multiline | RegexOptions.CultureInvariant)]
    private static partial Regex RunsPattern();

    [GeneratedRegex(@"\s", RegexOptions.CultureInvariant)]
    private static partial Regex SpacePattern();
}
