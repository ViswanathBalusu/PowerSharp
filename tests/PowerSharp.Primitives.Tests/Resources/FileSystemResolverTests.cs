// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics;
using PowerSharp.Primitives.Resources;
using PowerSharp.Testing;

namespace PowerSharp.Primitives.Tests.Resources;

/// <summary>
/// Tests of the sandboxed file-system resolver (T05.04.05, spec 05 section 6.9, FR-DIA-261 to FR-DIA-265, TR-DIA-010): traversal,
/// absolute paths outside the roots, UNC, device and extended paths, alternate data streams, control characters, symbolic links and
/// junctions that leave the roots, letter case, and the root-prefix confusion of <c>/data</c> and <c>/data2</c>. Every test works in a
/// fresh temporary directory. Link cases are inconclusive where the user of the process may not create links.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class FileSystemResolverTests
{
    private static readonly string[] s_anyMediaType = [];

    private static readonly byte[] s_content = [1, 2, 3, 4, 5];

    // ------------------------------------------------------------------ helpers

    private static ResourceRequest Request(Uri? resolved, string? target = null, long maxBytes = 1 << 20)
    {
        return new ResourceRequest(
            ResourceKind.Image,
            ResourcePurpose.Render,
            target ?? resolved?.OriginalString ?? string.Empty,
            resolved,
            null,
            "/ppt/slides/slide1.xml",
            "rId1",
            null,
            s_anyMediaType,
            maxBytes);
    }

    private static Uri FileUri(string path)
    {
        return new Uri(path);
    }

    private static Uri FileUri(string path, string suffix)
    {
        return new Uri(new Uri(path).AbsoluteUri + suffix);
    }

    private static IResourceResolver Resolver(params string[] roots)
    {
        return ResourceResolvers.FileSystem(new FileSystemResolverOptions(roots));
    }

    private static async Task<ResourceResolution> ResolveAsync(IResourceResolver resolver, ResourceRequest request)
    {
        return await resolver.ResolveAsync(request, CancellationToken.None);
    }

    private static async Task<byte[]> ReadAsync(ResourceResolution resolution)
    {
        ResourceResolution.Provided provided = AssertProvided(resolution);
        await using Stream stream = await provided.Content.OpenAsync(CancellationToken.None);
        using var copy = new MemoryStream();
        await stream.CopyToAsync(copy);
        return copy.ToArray();
    }

    private static ResourceResolution.Provided AssertProvided(ResourceResolution resolution)
    {
        Assert.IsInstanceOfType<ResourceResolution.Provided>(resolution, $"Expected content, got {resolution}.");
        return (ResourceResolution.Provided)resolution;
    }

    private static void AssertDenied(ResourceResolution resolution)
    {
        Assert.IsInstanceOfType<ResourceResolution.Denied>(resolution, $"Expected a denial, got {resolution}.");
    }

    private static void RequireLink(bool created)
    {
        if (!created)
        {
            Assert.Inconclusive("The user of this process may not create symbolic links on this system; the link case was skipped.");
        }
    }

    private static bool TryCreateFileLink(string link, string target)
    {
        try
        {
            File.CreateSymbolicLink(link, target);
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or PlatformNotSupportedException)
        {
            return false;
        }
    }

    private static bool TryCreateDirectoryLink(string link, string target)
    {
        try
        {
            Directory.CreateSymbolicLink(link, target);
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or PlatformNotSupportedException)
        {
            return false;
        }
    }

    // A junction (a mount-point reparse point) needs no privilege on Windows; mklink is the only way to make one without P/Invoke.
    private static bool TryCreateJunction(string link, string target)
    {
        if (!OperatingSystem.IsWindows())
        {
            return false;
        }

        var start = new ProcessStartInfo("cmd.exe")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        start.ArgumentList.Add("/c");
        start.ArgumentList.Add("mklink");
        start.ArgumentList.Add("/J");
        start.ArgumentList.Add(link);
        start.ArgumentList.Add(target);
        using var process = Process.Start(start);
        if (process is null)
        {
            return false;
        }

        _ = process.StandardOutput.ReadToEnd();
        _ = process.StandardError.ReadToEnd();
        process.WaitForExit();
        return process.ExitCode == 0 && Directory.Exists(link);
    }

    // ------------------------------------------------------------------ files inside the root

    [TestMethod]
    [Requirement("FR-DIA-261")]
    [Requirement("FR-DIA-265")]
    public async Task FileUriInsideRoot_IsServedReadOnly()
    {
        using var temp = new TestTempDirectory();
        string file = temp.WriteAllBytes(Path.Combine("deck", "media", "logo.png"), s_content);
        IResourceResolver resolver = Resolver(temp.GetPath("deck"));

        ResourceResolution result = await ResolveAsync(resolver, Request(FileUri(file)));

        ResourceResolution.Provided provided = AssertProvided(result);
        Assert.AreEqual(s_content.Length, provided.Content.Length);
        Assert.IsNull(provided.Content.MediaType);
        await using Stream stream = await provided.Content.OpenAsync(CancellationToken.None);
        Assert.IsFalse(stream.CanWrite);

        // FileShare.Read: another reader may open the file meanwhile, a writer may not. Unix has advisory locks, a shared one for every
        // FileShare but None, so there only a writer that wants the file for itself notices the reader.
        using (FileStream other = File.OpenRead(file))
        {
            Assert.AreEqual(s_content.Length, other.Length);
        }

        Assert.ThrowsExactly<IOException>(() => new FileStream(file, FileMode.Open, FileAccess.Write, OperatingSystem.IsWindows() ? FileShare.ReadWrite : FileShare.None).Dispose());
        using var copy = new MemoryStream();
        await stream.CopyToAsync(copy);
        CollectionAssert.AreEqual(s_content, copy.ToArray());
    }

    [TestMethod]
    [Requirement("FR-DIA-261")]
    public async Task RelativeTargetWithoutBase_IsReadBelowTheFirstRoot()
    {
        using var temp = new TestTempDirectory();
        _ = temp.WriteAllBytes(Path.Combine("deck", "images", "a b.png"), s_content);
        IResourceResolver resolver = Resolver(temp.GetPath("deck"), temp.GetPath("other"));

        byte[] read = await ReadAsync(await ResolveAsync(resolver, Request(null, "images/a%20b.png?x=1#frag")));

        CollectionAssert.AreEqual(s_content, read);
    }

    [TestMethod]
    [Requirement("FR-DIA-261")]
    public async Task FileInSecondRoot_IsServed()
    {
        using var temp = new TestTempDirectory();
        string file = temp.WriteAllBytes(Path.Combine("b", "x.bin"), s_content);
        _ = Directory.CreateDirectory(temp.GetPath("a"));
        IResourceResolver resolver = Resolver(temp.GetPath("a"), temp.GetPath("b"));

        CollectionAssert.AreEqual(s_content, await ReadAsync(await ResolveAsync(resolver, Request(FileUri(file)))));
    }

    [TestMethod]
    [Requirement("FR-DIA-265")]
    public async Task EmptyFile_IsServedWithoutOpeningIt()
    {
        using var temp = new TestTempDirectory();
        string file = temp.WriteAllBytes(Path.Combine("deck", "empty.css"), []);

        ResourceResolution.Provided provided = AssertProvided(await ResolveAsync(Resolver(temp.GetPath("deck")), Request(FileUri(file))));

        Assert.AreEqual(0L, provided.Content.Length);
        CollectionAssert.AreEqual(Array.Empty<byte>(), await ReadAsync(provided));
    }

    [TestMethod]
    public async Task OtherSchemes_AreLeftToTheNextResolver()
    {
        using var temp = new TestTempDirectory();
        IResourceResolver resolver = Resolver(temp.Path);

        Assert.IsInstanceOfType<ResourceResolution.UseDefault>(await ResolveAsync(resolver, Request(new Uri("https://example.com/a.png"))));
        Assert.IsInstanceOfType<ResourceResolution.UseDefault>(await ResolveAsync(resolver, Request(null, "mailto:someone")));
    }

    [TestMethod]
    [Requirement("FR-DIA-261")]
    public async Task MissingFile_IsNotFound()
    {
        using var temp = new TestTempDirectory();

        ResourceResolution result = await ResolveAsync(Resolver(temp.Path), Request(FileUri(temp.GetPath("missing.png"))));

        Assert.IsInstanceOfType<ResourceResolution.NotFound>(result);
    }

    // ------------------------------------------------------------------ escapes by text

    [TestMethod]
    [Requirement("FR-DIA-261")]
    [Requirement("TR-DIA-010")]
    public async Task DotDotTraversal_IsDenied()
    {
        using var temp = new TestTempDirectory();
        _ = temp.WriteAllBytes("secret.txt", s_content);
        _ = Directory.CreateDirectory(temp.GetPath("deck", "sub"));
        IResourceResolver resolver = Resolver(temp.GetPath("deck"));

        AssertDenied(await ResolveAsync(resolver, Request(null, "../secret.txt")));
        AssertDenied(await ResolveAsync(resolver, Request(null, "sub/../../secret.txt")));
        AssertDenied(await ResolveAsync(resolver, Request(null, "sub%2F..%2F..%2Fsecret.txt")));
        ResourceResolution backslashes = await ResolveAsync(resolver, Request(null, "sub\\..\\..\\secret.txt"));
        if (Path.DirectorySeparatorChar == '\\')
        {
            AssertDenied(backslashes);
        }
        else
        {
            // A backslash is no separator here: this is the name of a file below the root, and there is none.
            Assert.IsInstanceOfType<ResourceResolution.NotFound>(backslashes);
        }

        AssertDenied(await ResolveAsync(resolver, Request(FileUri(temp.GetPath("deck", "sub"), "/%2E%2E/%2E%2E/secret.txt"))));
    }

    [TestMethod]
    [Requirement("FR-DIA-261")]
    [Requirement("TR-DIA-010")]
    public async Task AbsolutePathOutsideRoots_IsDenied()
    {
        using var temp = new TestTempDirectory();
        string outside = temp.WriteAllBytes("outside.png", s_content);
        _ = Directory.CreateDirectory(temp.GetPath("deck"));

        AssertDenied(await ResolveAsync(Resolver(temp.GetPath("deck")), Request(FileUri(outside))));
    }

    [TestMethod]
    [Requirement("FR-DIA-261")]
    [Requirement("TR-DIA-010")]
    public async Task RootPrefixConfusion_IsDenied()
    {
        using var temp = new TestTempDirectory();
        string sibling = temp.WriteAllBytes(Path.Combine("data2", "a.png"), s_content);
        _ = Directory.CreateDirectory(temp.GetPath("data"));
        IResourceResolver resolver = Resolver(temp.GetPath("data"));

        AssertDenied(await ResolveAsync(resolver, Request(FileUri(sibling))));
        AssertDenied(await ResolveAsync(resolver, Request(FileUri(temp.GetPath("data")))));
    }

    [TestMethod]
    [Requirement("FR-DIA-262")]
    [Requirement("TR-DIA-010")]
    public async Task UncPaths_AreDenied()
    {
        using var temp = new TestTempDirectory();
        IResourceResolver resolver = Resolver(temp.Path);

        AssertDenied(await ResolveAsync(resolver, Request(new Uri("file://server/share/a.png"))));
        AssertDenied(await ResolveAsync(resolver, Request(null, "//server/share/a.png")));
        AssertDenied(await ResolveAsync(resolver, Request(null, "\\\\server\\share\\a.png")));

        // Backslashes are separators in a file URI, so a network path can be hidden in its path.
        foreach (string hidden in (string[])["file:///\\\\server\\share\\a.png", "file:\\\\server\\share\\a.png", "file:/\\server\\share\\a.png"])
        {
            ResourceTargetCheck check = ResourceUris.Evaluate(hidden, null, new HashSet<string>(StringComparer.Ordinal) { "file" });
            if (check.Outcome == ResourceTargetOutcome.Accepted)
            {
                AssertDenied(await ResolveAsync(resolver, Request(check.ResolvedUri, hidden)));
            }
        }
    }

    [TestMethod]
    [Requirement("FR-DIA-262")]
    public async Task UncPathsAllowed_AreStillConfinedToTheRoots()
    {
        using var temp = new TestTempDirectory();
        IResourceResolver resolver = ResourceResolvers.FileSystem(new FileSystemResolverOptions([temp.Path]) { AllowUncPaths = true });

        // Outside every root, so the resolver denies it before any file-system call reaches the host.
        AssertDenied(await ResolveAsync(resolver, Request(new Uri("file://server.invalid/share/a.png"))));
    }

    [TestMethod]
    [Requirement("FR-DIA-263")]
    [Requirement("TR-DIA-010")]
    public async Task DevicePathsAndNames_AreDenied()
    {
        using var temp = new TestTempDirectory();
        _ = temp.WriteAllBytes("nul.txt.bak", s_content);
        IResourceResolver resolver = Resolver(temp.Path);

        AssertDenied(await ResolveAsync(resolver, Request(null, "CON")));
        AssertDenied(await ResolveAsync(resolver, Request(null, "sub/nul.txt")));
        AssertDenied(await ResolveAsync(resolver, Request(null, "COM1.png")));
        AssertDenied(await ResolveAsync(resolver, Request(null, "lpt%C2%B9")));
        AssertDenied(await ResolveAsync(resolver, Request(FileUri(temp.Path, "/aux"))));
        AssertDenied(await ResolveAsync(resolver, Request(null, "%5C%5C.%5Cpipe%5Cname")));
        AssertDenied(await ResolveAsync(resolver, Request(null, "%5C%5C%3F%5CC:%5Cx.png")));
    }

    [TestMethod]
    [Requirement("FR-DIA-263")]
    [Requirement("TR-DIA-010")]
    public async Task AlternateDataStreams_AreDenied()
    {
        using var temp = new TestTempDirectory();
        string file = temp.WriteAllBytes("a.png", s_content);
        IResourceResolver resolver = Resolver(temp.Path);

        AssertDenied(await ResolveAsync(resolver, Request(FileUri(file, ":secret"))));
        AssertDenied(await ResolveAsync(resolver, Request(FileUri(file, "::$DATA"))));
        AssertDenied(await ResolveAsync(resolver, Request(null, "./a.png:secret")));
    }

    [TestMethod]
    [Requirement("FR-DIA-263")]
    public async Task ControlCharacters_AreDenied()
    {
        using var temp = new TestTempDirectory();
        _ = temp.WriteAllBytes("a.png", s_content);
        IResourceResolver resolver = Resolver(temp.Path);

        AssertDenied(await ResolveAsync(resolver, Request(null, "a.png%00.txt")));
        AssertDenied(await ResolveAsync(resolver, Request(null, "a%0D%0A.png")));
        AssertDenied(await ResolveAsync(resolver, Request(FileUri(temp.Path, "/a.png%00"))));
    }

    [TestMethod]
    [Requirement("FR-DIA-265")]
    public async Task Directory_IsDeniedAndLargeFile_IsDeniedBeforeItIsOpened()
    {
        using var temp = new TestTempDirectory();
        _ = Directory.CreateDirectory(temp.GetPath("deck", "folder"));
        string large = temp.WriteAllBytes(Path.Combine("deck", "large.bin"), new byte[100]);
        IResourceResolver resolver = ResourceResolvers.FileSystem(new FileSystemResolverOptions([temp.GetPath("deck")]) { MaxBytes = 99 });

        AssertDenied(await ResolveAsync(resolver, Request(FileUri(temp.GetPath("deck", "folder")))));
        AssertDenied(await ResolveAsync(resolver, Request(FileUri(large))));
    }

    [TestMethod]
    [Requirement("FR-DIA-265")]
    public async Task FileLargerThanTheRequest_IsProvidedWithItsLengthForTheServiceToRefuse()
    {
        using var temp = new TestTempDirectory();
        string file = temp.WriteAllBytes("a.bin", new byte[100]);

        ResourceResolution.Provided provided = AssertProvided(await ResolveAsync(Resolver(temp.Path), Request(FileUri(file), maxBytes: 10)));

        Assert.AreEqual(100L, provided.Content.Length);
    }

    // ------------------------------------------------------------------ letter case

    [TestMethod]
    [Requirement("FR-DIA-261")]
    [Requirement("TR-DIA-010")]
    public async Task CaseVariantOfTheRoot_FollowsTheCaseRulesOfTheFileSystem()
    {
        using var temp = new TestTempDirectory();
        string file = temp.WriteAllBytes(Path.Combine("Deck", "a.png"), s_content);
        IResourceResolver resolver = Resolver(temp.GetPath("Deck"));
        string variant = Path.Combine(temp.GetPath("dECK"), "a.png");

        ResourceResolution result = await ResolveAsync(resolver, Request(FileUri(variant)));

        if (File.Exists(variant))
        {
            // A file system that ignores case (Windows, macOS by default): the variant names the same file inside the root.
            CollectionAssert.AreEqual(s_content, await ReadAsync(result));
        }
        else
        {
            // A file system that respects case: "dECK" is another directory, outside the root.
            AssertDenied(result);
        }

        Assert.IsTrue(File.Exists(file));
    }

    [TestMethod]
    public void CaseProbe_AgreesWithTheFileSystem()
    {
        using var temp = new TestTempDirectory();
        string directory = Directory.CreateDirectory(temp.GetPath("Probe")).FullName;
        bool ignoresCase = Directory.Exists(temp.GetPath("pROBE"));

        Assert.AreEqual(ignoresCase, PathSafety.ProbeIgnoresCase(directory));
    }

    // ------------------------------------------------------------------ links

    [TestMethod]
    [Requirement("FR-DIA-264")]
    [Requirement("TR-DIA-010")]
    public async Task FileSymlinkOutsideRoot_IsDenied()
    {
        using var temp = new TestTempDirectory();
        string secret = temp.WriteAllBytes("secret.txt", s_content);
        _ = Directory.CreateDirectory(temp.GetPath("deck"));
        RequireLink(TryCreateFileLink(temp.GetPath("deck", "a.png"), secret));

        AssertDenied(await ResolveAsync(Resolver(temp.GetPath("deck")), Request(null, "a.png")));
    }

    [TestMethod]
    [Requirement("FR-DIA-264")]
    [Requirement("TR-DIA-010")]
    public async Task RelativeFileSymlinkOutsideRoot_IsDenied()
    {
        using var temp = new TestTempDirectory();
        _ = temp.WriteAllBytes("secret.txt", s_content);
        _ = Directory.CreateDirectory(temp.GetPath("deck"));
        RequireLink(TryCreateFileLink(temp.GetPath("deck", "a.png"), Path.Combine("..", "secret.txt")));

        AssertDenied(await ResolveAsync(Resolver(temp.GetPath("deck")), Request(null, "a.png")));
    }

    [TestMethod]
    [Requirement("FR-DIA-264")]
    [Requirement("TR-DIA-010")]
    public async Task DirectorySymlinkOutsideRoot_IsDenied()
    {
        using var temp = new TestTempDirectory();
        _ = temp.WriteAllBytes(Path.Combine("outside", "secret.txt"), s_content);
        _ = Directory.CreateDirectory(temp.GetPath("deck"));
        RequireLink(TryCreateDirectoryLink(temp.GetPath("deck", "media"), temp.GetPath("outside")));

        AssertDenied(await ResolveAsync(Resolver(temp.GetPath("deck")), Request(null, "media/secret.txt")));
    }

    [TestMethod]
    [Requirement("FR-DIA-264")]
    [Requirement("TR-DIA-010")]
    public async Task JunctionOutsideRoot_IsDenied()
    {
        using var temp = new TestTempDirectory();
        _ = temp.WriteAllBytes(Path.Combine("outside", "secret.txt"), s_content);
        _ = Directory.CreateDirectory(temp.GetPath("deck"));
        if (!TryCreateJunction(temp.GetPath("deck", "media"), temp.GetPath("outside")))
        {
            Assert.Inconclusive("Junctions exist only on Windows (NTFS); the junction case was skipped.");
        }

        AssertDenied(await ResolveAsync(Resolver(temp.GetPath("deck")), Request(null, "media/secret.txt")));
    }

    [TestMethod]
    [Requirement("FR-DIA-264")]
    public async Task JunctionInsideRoot_IsFollowedOrDeniedByTheOption()
    {
        using var temp = new TestTempDirectory();
        _ = temp.WriteAllBytes(Path.Combine("deck", "real", "a.png"), s_content);
        if (!TryCreateJunction(temp.GetPath("deck", "alias"), temp.GetPath("deck", "real")))
        {
            Assert.Inconclusive("Junctions exist only on Windows (NTFS); the junction case was skipped.");
        }

        CollectionAssert.AreEqual(s_content, await ReadAsync(await ResolveAsync(Resolver(temp.GetPath("deck")), Request(null, "alias/a.png"))));
        IResourceResolver strict = ResourceResolvers.FileSystem(new FileSystemResolverOptions([temp.GetPath("deck")]) { AllowLinksInsideRoots = false });
        AssertDenied(await ResolveAsync(strict, Request(null, "alias/a.png")));
    }

    [TestMethod]
    [Requirement("FR-DIA-264")]
    public async Task SymlinkInsideRoot_IsFollowedOrDeniedByTheOption()
    {
        using var temp = new TestTempDirectory();
        string real = temp.WriteAllBytes(Path.Combine("deck", "real.png"), s_content);
        RequireLink(TryCreateFileLink(temp.GetPath("deck", "alias.png"), "real.png"));

        CollectionAssert.AreEqual(s_content, await ReadAsync(await ResolveAsync(Resolver(temp.GetPath("deck")), Request(null, "alias.png"))));
        IResourceResolver strict = ResourceResolvers.FileSystem(new FileSystemResolverOptions([temp.GetPath("deck")]) { AllowLinksInsideRoots = false });
        AssertDenied(await ResolveAsync(strict, Request(null, "alias.png")));
        CollectionAssert.AreEqual(s_content, await ReadAsync(await ResolveAsync(strict, Request(FileUri(real)))));
    }

    [TestMethod]
    [Requirement("FR-DIA-264")]
    public async Task LinkLoop_IsDenied()
    {
        using var temp = new TestTempDirectory();
        _ = Directory.CreateDirectory(temp.GetPath("deck"));
        RequireLink(TryCreateFileLink(temp.GetPath("deck", "a.png"), "b.png") && TryCreateFileLink(temp.GetPath("deck", "b.png"), "a.png"));

        AssertDenied(await ResolveAsync(Resolver(temp.GetPath("deck")), Request(null, "a.png")));
    }

    [TestMethod]
    [Requirement("FR-DIA-264")]
    public async Task RootThatIsALink_ServesTheFilesOfItsTarget()
    {
        using var temp = new TestTempDirectory();
        _ = temp.WriteAllBytes(Path.Combine("real", "a.png"), s_content);
        RequireLink(TryCreateDirectoryLink(temp.GetPath("root"), temp.GetPath("real")));

        IResourceResolver resolver = ResourceResolvers.FileSystem(new FileSystemResolverOptions([temp.GetPath("root")]) { AllowLinksInsideRoots = false });

        CollectionAssert.AreEqual(s_content, await ReadAsync(await ResolveAsync(resolver, Request(FileUri(temp.GetPath("root", "a.png"))))));
        CollectionAssert.AreEqual(s_content, await ReadAsync(await ResolveAsync(resolver, Request(FileUri(temp.GetPath("real", "a.png"))))));
    }

    // ------------------------------------------------------------------ options

    [TestMethod]
    public void Options_HaveSafeDefaultsAndAreValidated()
    {
        using var temp = new TestTempDirectory();
        var options = new FileSystemResolverOptions([temp.Path]);

        Assert.IsFalse(options.AllowUncPaths);
        Assert.IsTrue(options.AllowLinksInsideRoots);
        Assert.AreEqual(256L * 1024 * 1024, options.MaxBytes);
        Assert.ThrowsExactly<ArgumentNullException>(() => new FileSystemResolverOptions(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => ResourceResolvers.FileSystem(null!));
        Assert.ThrowsExactly<ArgumentException>(() => ResourceResolvers.FileSystem(new FileSystemResolverOptions([])));
        Assert.ThrowsExactly<ArgumentException>(() => ResourceResolvers.FileSystem(new FileSystemResolverOptions(["relative/dir"])));
        Assert.ThrowsExactly<ArgumentException>(() => ResourceResolvers.FileSystem(new FileSystemResolverOptions(["//server/share"])));
        Assert.ThrowsExactly<ArgumentException>(() => ResourceResolvers.FileSystem(new FileSystemResolverOptions([temp.Path + "\0x"])));
        Assert.ThrowsExactly<ArgumentException>(() => ResourceResolvers.FileSystem(options with { MaxBytes = 0 }));
    }

    // ------------------------------------------------------------------ the text checks

    [TestMethod]
    [Requirement("FR-DIA-262")]
    [Requirement("FR-DIA-263")]
    [DataRow("C:/deck/a.png", "None")]
    [DataRow("/home/user/deck/a.png", "None")]
    [DataRow("images/console.png", "None")]
    [DataRow("images/com10.png", "None")]
    [DataRow("", "Empty")]
    [DataRow("a\u0000b", "ControlCharacter")]
    [DataRow("a\u007Fb", "ControlCharacter")]
    [DataRow("a\u0085b", "ControlCharacter")]
    [DataRow("\\\\?\\C:\\a.png", "Device")]
    [DataRow("\\\\.\\PhysicalDrive0", "Device")]
    [DataRow("//./pipe/x", "Device")]
    [DataRow("\\??\\C:\\a.png", "Device")]
    [DataRow("C:/deck/CON", "Device")]
    [DataRow("deck/aux.png", "Device")]
    [DataRow("deck/Nul .txt", "Device")]
    [DataRow("deck/COM0", "Device")]
    [DataRow("deck/lpt\u00B3", "Device")]
    [DataRow("deck/CONOUT$", "Device")]
    [DataRow("//server/share/a.png", "Unc")]
    [DataRow("\\\\server\\share\\a.png", "Unc")]
    [DataRow("/\\server/share", "Unc")]
    [DataRow("C:/deck/a.png:stream", "AlternateDataStream")]
    [DataRow("a.png::$DATA", "AlternateDataStream")]
    [DataRow("1:/deck", "AlternateDataStream")]
    public void Check_FindsTheProblemOfAPath(string path, string expected)
    {
        Assert.AreEqual(expected, PathSafety.Check(path).ToString());
    }

    [TestMethod]
    [DataRow("/data/a.png", "/data/", false, true)]
    [DataRow("/data2/a.png", "/data/", false, false)]
    [DataRow("/data", "/data/", false, false)]
    [DataRow("/DATA/a.png", "/data/", false, false)]
    [DataRow("/DATA/a.png", "/data/", true, true)]
    public void TryRebase_ChecksOnASeparatorBoundary(string path, string root, bool ignoreCase, bool expected)
    {
        bool inside = PathSafety.TryRebase(path, root, ignoreCase, out string? rebased);

        Assert.AreEqual(expected, inside);
        if (inside)
        {
            Assert.StartsWith(root, rebased!, StringComparison.Ordinal);
        }
    }
}
