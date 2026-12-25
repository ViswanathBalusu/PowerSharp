// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics;
using System.Text.Json;
using PowerSharp.Ai;
using PowerSharp.Bombs;
using PowerSharp.Testing;

namespace PowerSharp.Mcp.Tests;

/// <summary>
/// A client of a server with the limits of its default opens the files of the bomb corpus (T05.12.03): each gets the error that the manifest of the corpus expects, in time, and the session
/// goes on. <c>BombPresetMatrixTests</c> looks at the memory.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Integration)]
[DoNotParallelize]
[Requirement("FR-DIA-314")]
public sealed class LimitsEndToEndTests
{
    private const string Preset = "Untrusted";

    // Its end record claims 2^40 entries. The reader of packages refuses that, and the one of presentations goes by the entries that there are.
    private const string FalseCount = "zip64-absurd-counts";

    /// <summary>Gets the presentations of the corpus for which every accepted end under the preset of the server is an exception. The others open after a repair, or are no presentations.</summary>
    public static IEnumerable<object[]> Bombs => BombGenerator.Ids.Where(static id => id != FalseCount && BombGenerator.Generate(id) is { Format: "pptx" or "ppt" } bomb
        && bomb.Expected.Single(static item => item.Presets.Contains(Preset)).Accept.All(static item => item.Result == "exception")).Select(static id => new object[] { id });

    [TestMethod]
    [DynamicData(nameof(Bombs))]
    [Timeout(TestTimeouts.Slow)]
    public async Task Open_OfABomb_IsAnErrorInTime_AndTheSessionGoesOn(string id)
    {
        Bomb bomb = BombGenerator.Generate(id);
        using var folder = new TestFolder();
        await File.WriteAllBytesAsync(folder.File(bomb.FileName), bomb.Bytes);
        var options = new PowerSharpMcpServerOptions { AllowedRoots = [folder.Path] };
        await using var client = TestClient.Create(options);
        string deck = await client.BuildAsync();
        _ = await client.UseAsync("save_presentation", "{\"deck\":\"" + deck + "\",\"path\":\"normal.pptx\"}");

        var time = Stopwatch.StartNew();
        JsonElement result = await client.CallAsync("open_presentation", "{\"path\":\"" + bomb.FileName + "\"}");
        time.Stop();

        Assert.IsTrue(result.TryGetProperty("isError", out JsonElement failed) && failed.GetBoolean(), result.ToString());
        JsonElement error = JsonElement.Parse(TestClient.TextOf(result)).GetProperty("error");
        IReadOnlyList<BombAcceptance> accepted = bomb.Expected.Single(static item => item.Presets.Contains(Preset)).Accept;
        Assert.IsTrue(accepted.Any(item => Fits(item, error)), error.ToString());
        Assert.IsLessThan(options.Session.Limits.MaxDuration!.Value + TimeSpan.FromSeconds(1), time.Elapsed);
        Assert.DoesNotContain(folder.Path, result.ToString(), "No path of the server is in an error.");

        // A normal deck opens in the same session.
        JsonElement opened = await client.UseAsync("open_presentation", """{"path":"normal.pptx"}""");
        Assert.AreEqual(2, opened.GetProperty("slideCount").GetInt32());
        Assert.HasCount(2, (await client.UseAsync("list_open_presentations")).GetProperty("decks").EnumerateArray().ToArray());
    }

    [TestMethod]
    public async Task Open_OfAPackageWithAFalseCount_GivesTheSlidesThatThereAre_InTime()
    {
        Bomb bomb = BombGenerator.Generate(FalseCount);
        using var folder = new TestFolder();
        await File.WriteAllBytesAsync(folder.File(bomb.FileName), bomb.Bytes);
        await using var client = TestClient.Create(new PowerSharpMcpServerOptions { AllowedRoots = [folder.Path] });
        var time = Stopwatch.StartNew();
        Assert.AreEqual(1, (await client.UseAsync("open_presentation", "{\"path\":\"" + bomb.FileName + "\"}")).GetProperty("slideCount").GetInt32());
        Assert.IsLessThan(TimeSpan.FromSeconds(61), time.Elapsed);
    }

    [TestMethod]
    public void Bombs_AreNotNone()
    {
        Assert.IsGreaterThanOrEqualTo(5, Bombs.Count());
    }

    // A limit is an error of the operations with the name of the limit, and a damaged file has the code of the reader.
    private static bool Fits(BombAcceptance accepted, JsonElement error)
    {
        // The server takes no passwords, so it refuses an encrypted file before a single hash is made.
        if (accepted.Limit == "MaxEncryptionSpinCount")
        {
            return error.GetProperty("code").ValueEquals("PSA3103");
        }

        return accepted.Limit is { } limit
            ? error.TryGetProperty("expected", out JsonElement expected) && expected.EnumerateArray().Any(item => item.GetString()!.StartsWith(limit, StringComparison.Ordinal))
            : error.GetProperty("code").ValueEquals(accepted.Code);
    }
}
