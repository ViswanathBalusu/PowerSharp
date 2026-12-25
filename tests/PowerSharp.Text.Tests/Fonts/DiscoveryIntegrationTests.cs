// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Fonts;
using PowerSharp.Testing;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Fonts.Discovery;
using PowerSharp.Text.Tests.Fonts.OpenType;
using PowerSharp.Text.Tests.Layout;

namespace PowerSharp.Text.Tests.Fonts;

/// <summary>
/// Discovery on the file system of the machine that runs the tests (T12.23.05, TR-LYT-011): temporary folders with links to folders and files, links that lead nowhere and links that lead
/// back. <see cref="DiscoveryTests"/> has the folders of every platform from fake hosts.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-LYT-011")]
public sealed class DiscoveryIntegrationTests : IDisposable
{
    private readonly TestTempDirectory _temp = new();

    private string Fonts => Path.Combine(_temp.Path, "fonts");

    public void Dispose()
    {
        _temp.Dispose();
    }

    [TestMethod]
    [Requirement("FR-LYT-040")]
    public void LinksToAFolderAndToAFile_AreFollowed()
    {
        Directory.CreateDirectory(Fonts);
        string elsewhere = Write("elsewhere/linked.ttf", 5);
        string single = Write("single/one.ttf", 7);
        LinkFolder(Path.Combine(Fonts, "folder"), Path.GetDirectoryName(elsewhere)!);
        LinkFile(Path.Combine(Fonts, "file.ttf"), single);

        (IReadOnlyList<FontFileEntry> entries, CollectingDiagnosticsSink sink) = Scan();

        AreSequence(entries, Path.Combine(Fonts, "file.ttf"), Path.Combine(Fonts, "folder", "linked.ttf"));

        // The size and the time say whether a file of the index changed (FR-LYT-044), so they are those of the font and not those of the link.
        Assert.AreEqual(7, entries[0].Length);
        Assert.AreEqual(File.GetLastWriteTimeUtc(single), entries[0].LastWriteTimeUtc);
        Assert.AreEqual(5, entries[1].Length);
        Assert.AreEqual(0, sink.Count);
    }

    [TestMethod]
    [Requirement("FR-LYT-040")]
    public void AFontBehindALink_IsAFamilyOfTheProvider()
    {
        Directory.CreateDirectory(Fonts);
        string target = Path.Combine(_temp.Path, "store");
        Directory.CreateDirectory(target);
        File.WriteAllBytes(Path.Combine(target, "a.ttf"), LayoutTestFonts.Font("In A Folder", null, ("abc", 500)));
        File.WriteAllBytes(Path.Combine(target, "b.bin"), LayoutTestFonts.Font("In A File", null, ("abc", 500)));
        LinkFolder(Path.Combine(Fonts, "folder"), target);
        LinkFile(Path.Combine(Fonts, "file.ttf"), Path.Combine(target, "b.bin"));
        var options = new FontOptions();

        using var provider = FontProvider.Create(options with { Sources = options.Sources with { Folders = [Fonts], IncludeSystemFonts = false } });

        AreSequence(provider.GetFamilies().Select(static family => family.Name).Order(StringComparer.Ordinal), "In A File", "In A Folder");
    }

    [TestMethod]
    [Requirement("FR-LYT-044")]
    public void TheHashOfAFontBehindALink_IsThatOfItsPresentContent()
    {
        string font = Write("store/font.ttf", 4);
        string link = Path.Combine(_temp.Path, "link.ttf");
        LinkFile(link, font);
        var hash = new FontFileHash();

        byte[] before = hash.Get(link, () => File.OpenRead(link));
        File.WriteAllBytes(font, [1, 2, 3, 4]);
        File.SetLastWriteTimeUtc(font, new DateTime(2030, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        byte[] after = hash.Get(link, () => File.OpenRead(link));

        CollectionAssert.AreNotEqual(before, after);
        Assert.AreEqual(2, hash.Computations);
    }

    [TestMethod]
    [Requirement("FR-LYT-434")]
    public void AFolderThatSeveralLinksLeadTo_IsScannedOnce()
    {
        Directory.CreateDirectory(Fonts);
        string deep = Write("store/a/b/deep.ttf", 1);
        LinkFolder(Path.Combine(Fonts, "1"), Path.Combine(_temp.Path, "store"));
        LinkFolder(Path.Combine(Fonts, "2"), Path.Combine(_temp.Path, "store"));
        LinkFolder(Path.Combine(Fonts, "3"), Path.GetDirectoryName(deep)!);

        // The first two are the same folder; the third one leads into it, so that it is the folder of the file that the first one has listed.
        (IReadOnlyList<FontFileEntry> entries, _) = Scan();

        AreSequence(entries, Path.Combine(Fonts, "1", "a", "b", "deep.ttf"));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    [Requirement("FR-LYT-434")]
    public void LinksThatLeadBack_EndTheWalk(bool relative)
    {
        // Two folders that link to each other, one that links to itself and one to its parent: without the guard, the paths would double with every level.
        string left = Write("fonts/left/l.ttf", 1);
        string right = Write("fonts/right/r.ttf", 1);
        LinkFolder(Path.Combine(Fonts, "left", "other"), Target("right"));
        LinkFolder(Path.Combine(Fonts, "right", "other"), Target("left"));
        LinkFolder(Path.Combine(Fonts, "left", "again"), Target("left"));
        LinkFolder(Path.Combine(Fonts, "right", "up"), relative ? ".." : Fonts);

        (IReadOnlyList<FontFileEntry> entries, CollectingDiagnosticsSink sink) = Scan();

        // The folder of the right font is reached through the link first, because a folder is read in the order of the names.
        AreSequence(entries, left, Path.Combine(Fonts, "left", "other", Path.GetFileName(right)));
        Assert.AreEqual(0, sink.Count, "A cycle is skipped without a diagnostic.");

        string Target(string folder)
        {
            return relative ? Path.Combine("..", folder) : Path.Combine(Fonts, folder);
        }
    }

    [TestMethod]
    [Requirement("FR-LYT-434")]
    public void LinksThatLeadNowhere_AreSkipped()
    {
        string good = Write("fonts/good.ttf", 1);
        LinkFile(Path.Combine(Fonts, "gone.ttf"), Path.Combine(_temp.Path, "gone.ttf"));
        LinkFile(Path.Combine(Fonts, "itself.ttf"), Path.Combine(Fonts, "itself.ttf"));
        LinkFolder(Path.Combine(Fonts, "gone"), Path.Combine(_temp.Path, "gone"));
        LinkFolder(Path.Combine(Fonts, "itself"), Path.Combine(Fonts, "itself"));

        (IReadOnlyList<FontFileEntry> entries, CollectingDiagnosticsSink sink) = Scan();

        AreSequence(entries, good);
        Assert.AreEqual(0, sink.Count);
    }

    [TestMethod]
    [Requirement("FR-LYT-041")]
    public void TheUserFolderOfThisPlatform_IsScannedAsASystemFolder()
    {
        SystemFontEnvironment current = SystemFontEnvironment.Current;
        string home = Path.Combine(_temp.Path, "home");
        string expected = current.Platform switch
        {
            FontHostPlatform.Windows => "home/local/Microsoft/Windows/Fonts/user.ttf",
            FontHostPlatform.MacOS => "home/Library/Fonts/user.ttf",
            _ => "home/.local/share/fonts/deeper/user.ttf",
        };
        string font = Write(expected, 3);
        var host = new SystemFontEnvironment(
            current.Platform,
            static _ => null,
            folder => folder switch
            {
                Environment.SpecialFolder.UserProfile => home,
                Environment.SpecialFolder.LocalApplicationData => Path.Combine(home, "local"),
                _ => string.Empty,
            });
        (DiagnosticsReporter reporter, _) = SfntTestFonts.NewReporter();

        IReadOnlyList<FontFileEntry> entries = FontFileScanner.Scan(new FontSources(), reporter, host);

        FontFileEntry entry = Assert.ContainsSingle(entries.Where(entry => entry.Path == font));
        Assert.IsTrue(entry.IsSystem);
        Assert.AreEqual(3, entry.Length);
    }

    private static void AreSequence(IEnumerable<FontFileEntry> actual, params string[] expected)
    {
        AreSequence(actual.Select(static entry => entry.Path), expected);
    }

    private static void AreSequence(IEnumerable<string> actual, params string[] expected)
    {
        Assert.AreEqual(string.Join('\n', expected), string.Join('\n', actual));
    }

    private static void LinkFolder(string link, string target)
    {
        Link(() => Directory.CreateSymbolicLink(link, target));
    }

    private static void LinkFile(string link, string target)
    {
        Link(() => File.CreateSymbolicLink(link, target));
    }

    private static void Link(Action create)
    {
        try
        {
            create();
        }
        catch (Exception exception) when (exception is UnauthorizedAccessException or IOException or PlatformNotSupportedException)
        {
            Assert.Inconclusive("Symbolic links cannot be created here: " + exception.Message);
        }
    }

    private (IReadOnlyList<FontFileEntry> Entries, CollectingDiagnosticsSink Sink) Scan()
    {
        (DiagnosticsReporter reporter, CollectingDiagnosticsSink sink) = SfntTestFonts.NewReporter();
        return (FontFileScanner.Scan(new FontSources { Folders = [Fonts], IncludeSystemFonts = false }, reporter), sink);
    }

    private string Write(string relativePath, int length)
    {
        return Path.GetFullPath(_temp.WriteAllBytes(relativePath, new byte[length]));
    }
}
