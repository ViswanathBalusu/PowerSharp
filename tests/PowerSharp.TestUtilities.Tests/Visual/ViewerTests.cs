// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Testing.Imaging;
using PowerSharp.Testing.Visual;

namespace PowerSharp.Testing.Tests.Visual;

/// <summary>Tests of <see cref="ViewerProgram"/> and <see cref="ViewerReport"/>, with which the exporters are compared in other viewers (T27.24.01, T28.12.01).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class ViewerTests
{
    public required TestContext TestContext { get; set; }

    [TestMethod]
    public void Find_TakesTheNamedProgramThenThePath()
    {
        using var folder = new TestTempDirectory();
        string program = Path.Combine(folder.Path, OperatingSystem.IsWindows() ? "viewer.exe" : "viewer");
        File.WriteAllText(program, "");
        string search = string.Join(Path.PathSeparator, Path.Combine(folder.Path, "missing"), folder.Path);

        Assert.AreEqual("named", ViewerProgram.Find("named", search, "viewer")?.Path);
        Assert.AreEqual(program, ViewerProgram.Find(" ", search, "viewer")?.Path);
        Assert.IsNull(ViewerProgram.Find(null, search, "other"));
        Assert.IsNull(ViewerProgram.Find(null, null, "viewer"));
    }

    [TestMethod]
    public void Require_WithoutTheProgram_IsInconclusive()
    {
        AssertInconclusiveException exception = Assert.ThrowsExactly<AssertInconclusiveException>(static () => ViewerProgram.Require("POWERSHARP_NO_SUCH_VIEWER", "no-such-viewer"));

        Assert.Contains("POWERSHARP_NO_SUCH_VIEWER", exception.Message);
    }

    // A named program that is not there is a mistake of the setup, which must not pass as "not installed".
    [TestMethod]
    public async Task RunAsync_OfAMissingProgram_Fails()
    {
        using var folder = new TestTempDirectory();
        var program = new ViewerProgram(Path.Combine(folder.Path, "missing"));

        _ = await Assert.ThrowsExactlyAsync<AssertFailedException>(() => program.RunAsync([], TestContext.CancellationToken));
    }

    [TestMethod]
    public void Report_JudgesTheMedianAndTheFifthPercentile()
    {
        using var folder = new TestTempDirectory();
        var good = new ViewerReport("Good", Path.Combine(folder.Path, "good"));
        for (int i = 0; i < 20; i++)
        {
            Assert.AreEqual(1d, good.Compare("page " + i, Page(40, 30, 0), Page(41, 29, 0)), 1e-9);
        }

        good.Note("other", "no reason");
        good.AssertLimits();
        string text = good.Write();
        Assert.Contains("20 pages, median 1.0000, fifth percentile 1.0000.", text);
        Assert.Contains("| other | no reason |", text);
        Assert.AreEqual(text, File.ReadAllText(Path.Combine(folder.Path, "good", "ssim.md")));
        Assert.IsEmpty(Directory.GetFiles(Path.Combine(folder.Path, "good"), "*.png"));

        // One bad page of 21 is the fifth percentile by the nearest rank only when there are two of them.
        _ = good.Compare("bad/1", Page(40, 30, 0), Page(40, 30, 255));
        good.AssertLimits();
        _ = good.Compare("bad/2", Page(40, 30, 0), Page(40, 30, 255));
        AssertFailedException failure = Assert.ThrowsExactly<AssertFailedException>(good.AssertLimits);
        Assert.Contains("fifth percentile", failure.Message);
        Assert.IsTrue(File.Exists(Path.Combine(folder.Path, "good", "bad_1.png")));
    }

    [TestMethod]
    public void Report_RefusesAnotherSizeAndNoPages()
    {
        using var folder = new TestTempDirectory();
        var report = new ViewerReport("Empty", folder.Path);

        _ = Assert.ThrowsExactly<AssertFailedException>(() => report.Compare("page", Page(40, 30, 0), Page(42, 30, 0)));
        _ = Assert.ThrowsExactly<AssertFailedException>(report.AssertLimits);
    }

    // Stripes over white, so that a changed picture has another structure.
    private static RgbaImage Page(int width, int height, byte dark)
    {
        var image = new RgbaImage(width, height);
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                byte value = x / 4 % 2 == 0 ? dark : (byte)255;
                image[x, y] = (value, value, value, 255);
            }
        }

        return image;
    }
}
