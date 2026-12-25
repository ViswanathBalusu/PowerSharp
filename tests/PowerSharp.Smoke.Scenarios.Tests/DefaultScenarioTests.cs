// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Security.Cryptography;
using System.Text.Json;
using PowerSharp.Testing;
using PowerSharp.Testing.Suites;

namespace PowerSharp.Smoke.Scenarios.Tests;

/// <summary>Runs the scenario of the NativeAOT smoke app under JIT, with the steps that draw a slide and export a PDF (T02.04.05, T02.04.06, FR-PLT-060).</summary>
[TestClass]
[TestCategory(TestCategories.Integration)]
[Requirement("FR-PLT-060")]
public sealed class DefaultScenarioTests
{
    [TestMethod]
    public void Scenario_EveryStepPasses_AndRendersAndExports()
    {
        using var directory = new TestTempDirectory();
        var host = new RecordingHost(directory.Path);

        bool passed = SmokeScenario.CreateDefault().Run(host);

        Assert.IsTrue(passed, string.Join('\n', host.Lines));
        Assert.IsTrue(host.Lines.Exists(static line => line.StartsWith("SMOKE render PASS ", StringComparison.Ordinal)));
        Assert.IsTrue(host.Lines.Exists(static line => line.StartsWith("SMOKE pdf PASS ", StringComparison.Ordinal)));
    }

    [TestMethod]
    public void Font_IsTheUnchangedFileOfTheFontCorpus()
    {
        using var manifest = JsonDocument.Parse(File.ReadAllText(Path.Combine(ExternalSuites.FindRepositoryRoot(AppContext.BaseDirectory), "corpus", "fonts", "manifest.json")));
        string? expected = manifest.RootElement.GetProperty("fonts").EnumerateArray()
            .Single(static font => font.GetProperty("id").GetString() == "public-web/noto-sans-regular.ttf").GetProperty("sha256").GetString();

        using Stream font = new RecordingHost(string.Empty).OpenAsset("NotoSans-Regular.ttf");

        Assert.AreEqual(expected, Convert.ToHexStringLower(SHA256.HashData(font)));
    }
}
