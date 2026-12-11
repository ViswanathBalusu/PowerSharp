// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Fonts;
using PowerSharp.Testing;
using PowerSharp.Testing.Fonts;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Fonts.Discovery;
using PowerSharp.Text.Tests.Fonts.OpenType;

namespace PowerSharp.Text.Tests.Fonts;

/// <summary>
/// System font discovery (T12.02.02, FR-LYT-041 to FR-LYT-043, FR-LYT-050, FR-LYT-052, FR-LYT-434): the folders of every platform from a
/// fake host, the fontconfig entries read as data, the recursive scan with its limits and cancellation, and PS1216. Nothing depends on
/// the fonts that the machine has (FR-TST-005): the scans run on temporary folders, and the hosts are fakes.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class DiscoveryTests
{
    private const string Home = "/home/u";

    private string _root = string.Empty;

    [TestInitialize]
    public void CreateRoot()
    {
        _root = Path.Combine(Path.GetTempPath(), "ps-discovery-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
    }

    [TestCleanup]
    public void DeleteRoot()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // A temporary folder that stays behind is harmless.
        }
    }

    // ------------------------------------------------------------------ folders per platform

    [TestMethod]
    [Requirement("FR-LYT-041")]
    [Requirement("FR-LYT-052")]
    public void GetDefaultFolders_Windows_AreTheFontsFolderAndTheUserFontsFolder()
    {
        SystemFontEnvironment host = Fake(
            FontHostPlatform.Windows,
            folders: new() { [Environment.SpecialFolder.Fonts] = @"C:\Windows\Fonts", [Environment.SpecialFolder.LocalApplicationData] = @"C:\Users\u\AppData\Local" });

        AreSequence(SystemFontFolders.GetDefaultFolders(host), @"C:\Windows\Fonts", @"C:\Users\u\AppData\Local\Microsoft\Windows\Fonts");
    }

    [TestMethod]
    [Requirement("FR-LYT-041")]
    public void GetDefaultFolders_MacOs_AreTheLibraryFolders()
    {
        SystemFontEnvironment host = Fake(FontHostPlatform.MacOS, home: "/Users/u");

        AreSequence(SystemFontFolders.GetDefaultFolders(host), "/System/Library/Fonts", "/System/Library/Fonts/Supplemental", "/Library/Fonts", "/Users/u/Library/Fonts");
    }

    [TestMethod]
    [Requirement("FR-LYT-041")]
    public void GetDefaultFolders_UnixWithoutVariables_UseTheXdgDefaults()
    {
        SystemFontEnvironment host = Fake(FontHostPlatform.Unix);

        AreSequence(SystemFontFolders.GetDefaultFolders(host), "/home/u/.local/share/fonts", "/usr/local/share/fonts", "/usr/share/fonts", "/home/u/.fonts");
    }

    [TestMethod]
    [Requirement("FR-LYT-041")]
    public void GetDefaultFolders_UnixWithVariables_UseThemAndSkipRelativeEntries()
    {
        var variables = new Dictionary<string, string>
        {
            ["XDG_DATA_HOME"] = "/data/",
            ["XDG_DATA_DIRS"] = "/opt/a:relative:/opt/b/::/usr/share:/opt/a",
        };

        AreSequence(SystemFontFolders.GetDefaultFolders(Fake(FontHostPlatform.Unix, variables)), "/data/fonts", "/opt/a/fonts", "/opt/b/fonts", "/usr/share/fonts", "/home/u/.fonts");

        // A relative XDG_DATA_HOME is ignored, like XDG says: the default under the home directory applies.
        variables["XDG_DATA_HOME"] = "data";
        AreSequence(SystemFontFolders.GetDefaultFolders(Fake(FontHostPlatform.Unix, variables)), "/home/u/.local/share/fonts", "/opt/a/fonts", "/opt/b/fonts", "/usr/share/fonts", "/home/u/.fonts");
    }

    [TestMethod]
    [Requirement("FR-LYT-041")]
    public void GetDefaultFolders_UnixWithoutAHomeDirectory_SkipsTheHomeFolders()
    {
        SystemFontEnvironment host = Fake(FontHostPlatform.Unix, home: string.Empty);

        AreSequence(SystemFontFolders.GetDefaultFolders(host), "/usr/local/share/fonts", "/usr/share/fonts");
    }

    [TestMethod]
    [Requirement("FR-LYT-041")]
    public void GetDefaultFolders_AndroidAndPlatformsWithoutFonts()
    {
        AreSequence(SystemFontFolders.GetDefaultFolders(Fake(FontHostPlatform.Android)), "/system/fonts", "/product/fonts");
        Assert.IsEmpty(SystemFontFolders.GetDefaultFolders(Fake(FontHostPlatform.None)));
    }

    [TestMethod]
    [Requirement("FR-LYT-052")]
    public void CurrentHost_NamesItsOwnPlatformAndNoEmptyFolder()
    {
        SystemFontEnvironment host = SystemFontEnvironment.Current;

        Assert.AreEqual(
            System.Runtime.InteropServices.RuntimeInformation.IsOSPlatform(System.Runtime.InteropServices.OSPlatform.Windows),
            host.Platform == FontHostPlatform.Windows);
        Assert.IsTrue(SystemFontFolders.GetDefaultFolders(host).All(static folder => folder.Length > 0));
    }

    [TestMethod]
    [Requirement("FR-LYT-042")]
    public void GetFontconfigFiles_AreTheSystemFileAndTheUserFile()
    {
        var variables = new Dictionary<string, string> { ["XDG_CONFIG_HOME"] = "/cfg" };

        AreSequence(SystemFontFolders.GetFontconfigFiles(Fake(FontHostPlatform.Unix, variables)), "/etc/fonts/fonts.conf", "/cfg/fontconfig/fonts.conf");
        AreSequence(SystemFontFolders.GetFontconfigFiles(Fake(FontHostPlatform.Unix)), "/etc/fonts/fonts.conf", "/home/u/.config/fontconfig/fonts.conf");
        Assert.IsEmpty(SystemFontFolders.GetFontconfigFiles(Fake(FontHostPlatform.MacOS)));
        Assert.IsEmpty(SystemFontFolders.GetFontconfigFiles(Fake(FontHostPlatform.Windows)));
    }

    // ------------------------------------------------------------------ fontconfig as data

    [TestMethod]
    [Requirement("FR-LYT-042")]
    public void ReadDirectories_ReadsDirAndIncludeEntriesAsData()
    {
        string confD = Directory.CreateDirectory(Path.Combine(_root, "conf.d")).FullName;
        string main = Path.Combine(_root, "fonts.conf");
        File.WriteAllText(
            main,
            """
            <?xml version="1.0"?>
            <!DOCTYPE fontconfig SYSTEM "urn:fontconfig:fonts.dtd">
            <fontconfig>
              <!-- <dir>/commented</dir> -->
              <dir>/a/fonts/</dir>
              <dir prefix="xdg">xfonts</dir>
              <dir>~/.myfonts</dir>
              <dir prefix="relative">rel</dir>
              <dir>relative-without-prefix</dir>
              <dir prefix="cwd">cwd-fonts</dir>
              <dir>/a/fonts</dir>
              <include>conf.d</include>
              <include ignore_missing="yes">missing.conf</include>
              <include>fonts.conf</include>
              <match target="pattern"><dir>/inside/match</dir></match>
              <cachedir>/var/cache/fontconfig</cachedir>
            </fontconfig>
            """);
        File.WriteAllText(Path.Combine(confD, "20-second.conf"), "<fontconfig><dir>/second</dir><include>20-second.conf</include></fontconfig>");
        File.WriteAllText(Path.Combine(confD, "10-first.conf"), "<fontconfig><dir>/first</dir></fontconfig>");
        File.WriteAllText(Path.Combine(confD, "30-broken.conf"), "<fontconfig><dir>/never");
        File.WriteAllText(Path.Combine(confD, "40-wrongroot.conf"), "<other><dir>/wrong-root</dir></other>");
        File.WriteAllText(Path.Combine(confD, "readme.txt"), "<fontconfig><dir>/not-a-conf-file</dir></fontconfig>");
        File.WriteAllText(Path.Combine(confD, ".hidden.conf"), "<fontconfig><dir>/hidden</dir></fontconfig>");
        SystemFontEnvironment host = Fake(FontHostPlatform.Unix);

        IReadOnlyList<string> directories = FontconfigDirReader.ReadDirectories([main], host);

        AreSequence(directories, "/a/fonts", "/home/u/.local/share/xfonts", "/home/u/.myfonts", Path.Combine(_root, "rel"), "/first", "/second");
    }

    [TestMethod]
    [Requirement("FR-LYT-042")]
    public void ReadDirectories_MissingOversizedAndDoctypeFilesNeverFail()
    {
        string big = Path.Combine(_root, "big.conf");
        File.WriteAllText(big, "<fontconfig><dir>/big</dir><!--" + new string('x', (int)FontconfigDirReader.MaxConfigFileSize) + "--></fontconfig>");
        string entities = Path.Combine(_root, "entities.conf");
        File.WriteAllText(
            entities,
            "<?xml version=\"1.0\"?><!DOCTYPE fontconfig [<!ENTITY dir SYSTEM \"file:///etc/passwd\">]><fontconfig><dir>/ok</dir><dir>&dir;</dir></fontconfig>");

        IReadOnlyList<string> directories = FontconfigDirReader.ReadDirectories([Path.Combine(_root, "absent.conf"), big, entities], Fake(FontHostPlatform.Unix));

        Assert.IsFalse(directories.Contains("/big"), "A file above the size bound is not read.");
        Assert.IsFalse(directories.Any(static d => d.Contains("passwd", StringComparison.Ordinal)), "External entities are never resolved.");
    }

    [TestMethod]
    [Requirement("FR-LYT-042")]
    public void ReadDirectories_IncludeChainsDeeperThanTheBoundStop()
    {
        for (int i = 0; i < 12; i++)
        {
            File.WriteAllText(
                Path.Combine(_root, $"c{i}.conf"),
                $"<fontconfig><dir>/level{i}</dir><include>c{i + 1}.conf</include></fontconfig>");
        }

        IReadOnlyList<string> directories = FontconfigDirReader.ReadDirectories([Path.Combine(_root, "c0.conf")], Fake(FontHostPlatform.Unix));

        Assert.HasCount(FontconfigDirReader.MaxIncludeDepth + 1, directories);
        Assert.AreEqual("/level0", directories[0]);
        Assert.AreEqual("/level8", directories[^1]);
    }

    [TestMethod]
    [Requirement("FR-LYT-042")]
    public void ReadDirectories_Cancelled_Throws()
    {
        string main = Path.Combine(_root, "fonts.conf");
        File.WriteAllText(main, "<fontconfig><dir>/a</dir></fontconfig>");
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        Assert.Throws<OperationCanceledException>(() => FontconfigDirReader.ReadDirectories([main], Fake(FontHostPlatform.Unix), cancellation.Token));
    }

    // ------------------------------------------------------------------ scanning

    [TestMethod]
    [Requirement("FR-LYT-040")]
    [Requirement("FR-LYT-043")]
    public void Scan_Folder_ListsFontFilesRecursivelyInAFixedOrder()
    {
        string folder = Path.Combine(_root, "fonts");
        string zeta = Directory.CreateDirectory(Path.Combine(folder, "zeta")).FullName;
        string alpha = Directory.CreateDirectory(Path.Combine(folder, "alpha", "deeper")).FullName;
        Write(Path.Combine(folder, "b.TTF"), 3);
        Write(Path.Combine(folder, "a.otf"), 5);
        Write(Path.Combine(folder, "c.ttc"), 1);
        Write(Path.Combine(folder, "d.OTC"), 1);
        Write(Path.Combine(folder, "e.woff"), 1);
        Write(Path.Combine(folder, "f.woff2"), 1);
        Write(Path.Combine(folder, "notes.txt"), 9);
        Write(Path.Combine(folder, "font.pfb"), 9);
        Write(Path.Combine(folder, "noextension"), 9);
        Write(Path.Combine(alpha, "deep.ttf"), 7);
        Write(Path.Combine(zeta, "z.ttf"), 2);
        Write(Path.Combine(folder, "alpha", "mid.ttf"), 4);
        (DiagnosticsReporter reporter, CollectingDiagnosticsSink sink) = SfntTestFonts.NewReporter();

        IReadOnlyList<FontFileEntry> entries = FontFileScanner.Scan(
            new FontSources { Folders = [folder], IncludeSystemFonts = false },
            reporter,
            environment: Fake(FontHostPlatform.None));

        string[] expectedPaths =
        [
            Path.Combine(folder, "a.otf"),
            Path.Combine(folder, "b.TTF"),
            Path.Combine(folder, "c.ttc"),
            Path.Combine(folder, "d.OTC"),
            Path.Combine(folder, "e.woff"),
            Path.Combine(folder, "f.woff2"),
            Path.Combine(folder, "alpha", "mid.ttf"),
            Path.Combine(alpha, "deep.ttf"),
            Path.Combine(zeta, "z.ttf"),
        ];
        CollectionAssert.AreEqual(expectedPaths, entries.Select(static e => e.Path).ToArray());
        AreSequence(entries.Select(static e => e.Length), 5, 3, 1, 1, 1, 1, 4, 7, 2);
        Assert.IsTrue(entries.All(static e => !e.IsSystem));
        Assert.AreEqual(File.GetLastWriteTimeUtc(Path.Combine(folder, "a.otf")), entries[0].LastWriteTimeUtc);
        Assert.AreEqual(0, sink.Count, string.Join("; ", sink.Diagnostics.Select(static d => d.Code.Value)));
    }

    [TestMethod]
    [Requirement("FR-LYT-040")]
    public void Scan_FilesAndOverlappingSources_ListEachFileOnce()
    {
        string folder = Directory.CreateDirectory(Path.Combine(_root, "fonts")).FullName;
        string inFolder = Write(Path.Combine(folder, "in.ttf"), 2);
        string other = Write(Path.Combine(_root, "elsewhere.dat"), 6);
        (DiagnosticsReporter reporter, CollectingDiagnosticsSink sink) = SfntTestFonts.NewReporter();

        IReadOnlyList<FontFileEntry> entries = FontFileScanner.Scan(
            new FontSources { Folders = [folder, folder + Path.DirectorySeparatorChar], Files = [inFolder, other, other], IncludeSystemFonts = false },
            reporter,
            environment: Fake(FontHostPlatform.None));

        AreSequence(entries.Select(static e => e.Path), inFolder, other);
        Assert.AreEqual(0, sink.Count);
    }

    [TestMethod]
    [Requirement("FR-LYT-043")]
    public void Scan_MissingNamedFolderAndFile_AreSkippedWithPs1201()
    {
        string folder = Directory.CreateDirectory(Path.Combine(_root, "fonts")).FullName;
        string good = Write(Path.Combine(folder, "good.ttf"), 2);
        (DiagnosticsReporter reporter, CollectingDiagnosticsSink sink) = SfntTestFonts.NewReporter();

        IReadOnlyList<FontFileEntry> entries = FontFileScanner.Scan(
            new FontSources { Folders = [Path.Combine(_root, "nope"), folder], Files = [Path.Combine(_root, "nope.ttf")], IncludeSystemFonts = false },
            reporter,
            environment: Fake(FontHostPlatform.None));

        AreSequence(entries.Select(static e => e.Path), good);
        IReadOnlyList<Diagnostic> unusable = SfntTestFonts.Of(sink, "PS1201");
        Assert.HasCount(2, unusable);
        Assert.AreEqual(Path.Combine(_root, "nope"), unusable[0].Location?.PartName);
        Assert.AreEqual(Path.Combine(_root, "nope.ttf"), unusable[1].Location?.PartName);
    }

    [TestMethod]
    [Requirement("FR-LYT-434")]
    public void Scan_DirectoryDeeperThanTheLimit_IsNotEntered()
    {
        // The folder given to the scan is level 0; Font.MaxDirectoryDepth is 32.
        string current = Path.Combine(_root, "fonts");
        Directory.CreateDirectory(current);
        var expected = new List<string>();
        for (int level = 0; level <= 33; level++)
        {
            string file = Write(Path.Combine(current, $"f{level}.ttf"), 1);
            if (level <= 32)
            {
                expected.Add(file);
            }

            current = Directory.CreateDirectory(Path.Combine(current, "d")).FullName;
        }

        (DiagnosticsReporter reporter, CollectingDiagnosticsSink sink) = SfntTestFonts.NewReporter();

        IReadOnlyList<FontFileEntry> entries = FontFileScanner.Scan(
            new FontSources { Folders = [Path.Combine(_root, "fonts")], IncludeSystemFonts = false },
            reporter,
            environment: Fake(FontHostPlatform.None));

        CollectionAssert.AreEqual(expected, entries.Select(static e => e.Path).ToArray());
        Assert.AreEqual(0, sink.Count, "A directory that is too deep is skipped without a diagnostic.");
    }

    [TestMethod]
    [Requirement("FR-LYT-434")]
    public void Scan_SymbolicLinkBackToAnAncestor_IsEnteredOnce()
    {
        string folder = Directory.CreateDirectory(Path.Combine(_root, "fonts", "sub")).FullName;
        string a = Write(Path.Combine(_root, "fonts", "a.ttf"), 1);
        string b = Write(Path.Combine(folder, "b.ttf"), 1);
        try
        {
            Directory.CreateSymbolicLink(Path.Combine(folder, "up"), Path.Combine(_root, "fonts"));
        }
        catch (Exception exception) when (exception is UnauthorizedAccessException or IOException or PlatformNotSupportedException)
        {
            Assert.Inconclusive("Symbolic links cannot be created here: " + exception.Message);
            return;
        }

        (DiagnosticsReporter reporter, CollectingDiagnosticsSink sink) = SfntTestFonts.NewReporter();

        IReadOnlyList<FontFileEntry> entries = FontFileScanner.Scan(
            new FontSources { Folders = [Path.Combine(_root, "fonts")], IncludeSystemFonts = false },
            reporter,
            environment: Fake(FontHostPlatform.None));

        AreSequence(entries.Select(static e => e.Path), a, b);
        Assert.AreEqual(0, sink.Count);
    }

    [TestMethod]
    [Requirement("FR-LYT-043")]
    public void Scan_FileBeyondTheFileLimit_StopsTheWholeScanWithOnePs1209()
    {
        string first = Directory.CreateDirectory(Path.Combine(_root, "first")).FullName;
        string second = Directory.CreateDirectory(Path.Combine(_root, "second")).FullName;
        string kept = Write(Path.Combine(first, "a.ttf"), 1);
        Write(Path.Combine(first, "b.ttf"), 1);
        Write(Path.Combine(first, "c.ttf"), 1);
        Write(Path.Combine(second, "d.ttf"), 1);
        (DiagnosticsReporter reporter, CollectingDiagnosticsSink sink) = SfntTestFonts.NewReporter();
        var guard = new DirectoryTraversalGuard(reporter, static path => path);
        for (int i = 0; i < 19_999; i++)
        {
            Assert.IsTrue(guard.TryAdmitFile("pre" + i, 1));
        }

        IReadOnlyList<FontFileEntry> entries = FontFileScanner.Scan(
            new FontSources { Folders = [first, second], IncludeSystemFonts = false },
            reporter,
            environment: Fake(FontHostPlatform.None),
            guard: guard);

        AreSequence(entries.Select(static e => e.Path), kept);
        Assert.IsTrue(guard.IsStopped);
        Assert.HasCount(1, SfntTestFonts.Of(sink, "PS1209"));
        Assert.AreEqual(0, SfntTestFonts.Of(sink, "PS1201").Count);
    }

    [TestMethod]
    [Requirement("FR-LYT-043")]
    public void Scan_FileAboveTheSizeLimit_IsSkippedWithPs1201AndTheScanGoesOn()
    {
        string folder = Directory.CreateDirectory(Path.Combine(_root, "fonts")).FullName;
        string small = Write(Path.Combine(folder, "a.ttf"), 1);
        string huge = Write(Path.Combine(folder, "b.ttf"), 1);
        string limit = Write(Path.Combine(folder, "c.ttf"), 1);
        (DiagnosticsReporter reporter, CollectingDiagnosticsSink sink) = SfntTestFonts.NewReporter();

        // The fake sizes: b.ttf is one byte above 512 MiB, c.ttf is exactly 512 MiB, which is allowed.
        IReadOnlyList<FontFileEntry> entries = FontFileScanner.Scan(
            new FontSources { Folders = [folder], IncludeSystemFonts = false },
            reporter,
            environment: Fake(FontHostPlatform.None),
            measure: file => file.Name switch
            {
                "b.ttf" => 536_870_913L,
                "c.ttf" => 536_870_912L,
                _ => 1L,
            });

        AreSequence(entries.Select(static e => e.Path), small, limit);
        Assert.AreEqual(536_870_912L, entries[1].Length);
        IReadOnlyList<Diagnostic> unusable = SfntTestFonts.Of(sink, "PS1201");
        Assert.HasCount(1, unusable);
        Assert.AreEqual(huge, unusable[0].Location?.PartName);
    }

    [TestMethod]
    [Requirement("FR-LYT-043")]
    public void Scan_Cancelled_ThrowsBeforeAndDuringTheScan()
    {
        string folder = Directory.CreateDirectory(Path.Combine(_root, "fonts")).FullName;
        Write(Path.Combine(folder, "a.ttf"), 1);
        Write(Path.Combine(folder, "b.ttf"), 1);
        var sources = new FontSources { Folders = [folder], IncludeSystemFonts = false };
        (DiagnosticsReporter reporter, _) = SfntTestFonts.NewReporter();

        using var already = new CancellationTokenSource();
        already.Cancel();
        Assert.Throws<OperationCanceledException>(() => FontFileScanner.Scan(sources, reporter, Fake(FontHostPlatform.None), cancellationToken: already.Token));

        using var during = new CancellationTokenSource();
        Assert.Throws<OperationCanceledException>(() => FontFileScanner.Scan(
            sources,
            reporter,
            Fake(FontHostPlatform.None),
            measure: file =>
            {
                during.Cancel();
                return 1L;
            },
            cancellationToken: during.Token));
    }

    // ------------------------------------------------------------------ system fonts

    [TestMethod]
    [Requirement("FR-LYT-041")]
    public void Scan_SystemFonts_ScansTheFoldersOfTheHostAfterTheCallersSources()
    {
        string system = Directory.CreateDirectory(Path.Combine(_root, "system")).FullName;
        string own = Directory.CreateDirectory(Path.Combine(_root, "own")).FullName;
        string systemFont = Write(Path.Combine(system, "sys.ttf"), 2);
        string ownFont = Write(Path.Combine(own, "own.ttf"), 3);
        // A Windows host works with any temporary path; the folder of the user is empty and so skipped.
        SystemFontEnvironment host = Fake(FontHostPlatform.Windows, folders: new() { [Environment.SpecialFolder.Fonts] = system });
        (DiagnosticsReporter reporter, CollectingDiagnosticsSink sink) = SfntTestFonts.NewReporter();

        IReadOnlyList<FontFileEntry> entries = FontFileScanner.Scan(new FontSources { Folders = [own] }, reporter, environment: host);

        AreSequence(entries.Select(static e => e.Path), ownFont, systemFont);
        AreSequence(entries.Select(static e => e.IsSystem), false, true);
        Assert.AreEqual(0, sink.Count, "A system folder that does not exist is no event.");

        (DiagnosticsReporter off, _) = SfntTestFonts.NewReporter();
        IReadOnlyList<FontFileEntry> withoutSystem = FontFileScanner.Scan(new FontSources { Folders = [own], IncludeSystemFonts = false }, off, environment: host);
        AreSequence(withoutSystem.Select(static e => e.Path), ownFont);
    }

    [TestMethod]
    [Requirement("FR-LYT-042")]
    public void Scan_UnixHost_AddsTheDirectoriesOfFontconfigFiles()
    {
        string etc = Directory.CreateDirectory(Path.Combine(_root, "etc-fonts")).FullName;
        string configured = Directory.CreateDirectory(Path.Combine(etc, "configured")).FullName;
        string font = Write(Path.Combine(configured, "fc.otf"), 2);
        File.WriteAllText(Path.Combine(etc, "fonts.conf"), "<fontconfig><dir prefix=\"relative\">configured</dir><dir>/definitely/not/there</dir></fontconfig>");
        var variables = new Dictionary<string, string> { ["XDG_DATA_DIRS"] = "/definitely/not/there" };
        var host = new SystemFontEnvironment(FontHostPlatform.Unix, name => variables.GetValueOrDefault(name), _ => Home) { SystemFontconfigDirectory = etc };
        (DiagnosticsReporter reporter, CollectingDiagnosticsSink sink) = SfntTestFonts.NewReporter();

        IReadOnlyList<string> folders = FontFileScanner.GetSystemFolders(host);
        IReadOnlyList<FontFileEntry> entries = FontFileScanner.Scan(new FontSources(), reporter, environment: host);

        AreSequence(folders, "/home/u/.local/share/fonts", "/definitely/not/there/fonts", "/home/u/.fonts", configured, "/definitely/not/there");
        AreSequence(entries.Select(static e => e.Path), font);
        Assert.IsTrue(entries[0].IsSystem);
        Assert.AreEqual(0, sink.Count);
    }

    [TestMethod]
    [Requirement("FR-LYT-050")]
    public void Scan_PlatformWithoutReadableFonts_FindsNoSystemFaceAndReportsPs1216Once()
    {
        string own = Directory.CreateDirectory(Path.Combine(_root, "own")).FullName;
        string ownFont = Write(Path.Combine(own, "own.ttf"), 3);
        (DiagnosticsReporter reporter, CollectingDiagnosticsSink sink) = SfntTestFonts.NewReporter();

        IReadOnlyList<FontFileEntry> entries = FontFileScanner.Scan(new FontSources { Folders = [own] }, reporter, environment: Fake(FontHostPlatform.None));

        AreSequence(entries.Select(static e => e.Path), ownFont);
        IReadOnlyList<Diagnostic> reported = SfntTestFonts.Of(sink, "PS1216");
        Assert.HasCount(1, reported);
        Assert.AreEqual(DiagnosticSeverity.Info, reported[0].Severity);

        // Without the system fonts there is nothing to report.
        (DiagnosticsReporter quiet, CollectingDiagnosticsSink quietSink) = SfntTestFonts.NewReporter();
        FontFileScanner.Scan(new FontSources { IncludeSystemFonts = false }, quiet, environment: Fake(FontHostPlatform.None));
        Assert.AreEqual(0, quietSink.Count);
    }

    // ------------------------------------------------------------------ with a bundled font

    [TestMethod]
    [Requirement("FR-LYT-040")]
    public void Scan_BundledCorpusFont_ListsAFileThatLoads()
    {
        TestFontFile noto = TestFontFiles.Get("Noto Sans");
        string folder = Directory.CreateDirectory(Path.Combine(_root, "bundled", "nested")).FullName;
        string copy = Path.Combine(folder, "NotoSans-Regular.ttf");
        File.Copy(noto.Path, copy);
        (DiagnosticsReporter reporter, CollectingDiagnosticsSink sink) = SfntTestFonts.NewReporter();

        IReadOnlyList<FontFileEntry> entries = FontFileScanner.Scan(
            new FontSources { Folders = [Path.Combine(_root, "bundled")], IncludeSystemFonts = false },
            reporter,
            environment: Fake(FontHostPlatform.None));

        FontFileEntry entry = Assert.ContainsSingle(entries);
        Assert.AreEqual(copy, entry.Path);
        Assert.AreEqual(new FileInfo(noto.Path).Length, entry.Length);
        FontFace face = FontFace.Load(File.ReadAllBytes(entry.Path), new FontLoadOptions { SourceName = entry.Path })[0];
        Assert.AreEqual("Noto Sans", face.FamilyName);
        Assert.AreEqual(0, sink.Count);
    }

    // ------------------------------------------------------------------ helpers

    private static void AreSequence<T>(IEnumerable<T> actual, params T[] expected)
    {
        T[] actualArray = actual.ToArray();
        Assert.IsTrue(
            expected.AsSpan().SequenceEqual(actualArray),
            "Expected: " + string.Join(" | ", expected) + Environment.NewLine + "Actual:   " + string.Join(" | ", actualArray));
    }

    private static string Write(string path, int length)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, new byte[length]);
        return path;
    }

    private static SystemFontEnvironment Fake(
        FontHostPlatform platform,
        Dictionary<string, string>? variables = null,
        string home = Home,
        Dictionary<Environment.SpecialFolder, string>? folders = null)
    {
        return new SystemFontEnvironment(
            platform,
            name => variables is not null && variables.TryGetValue(name, out string? value) ? value : null,
            folder => folder == Environment.SpecialFolder.UserProfile ? home : folders is not null && folders.TryGetValue(folder, out string? path) ? path : string.Empty);
    }
}
