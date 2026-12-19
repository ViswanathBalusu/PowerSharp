// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using PowerSharp.Tests.Security.Rc4;

namespace PowerSharp.Tests.Security.Interop;

/// <summary>
/// The interop job of T32.02.06 (FR-SEC-070, FR-SEC-071, FR-SEC-077): PPT files that PowerSharp encrypts open in PowerPoint with their password. The
/// plaintext is the deck that PowerPoint itself saved without a password (<c>team-authored/plain-twin.ppt of the corpus store</c>); its persist objects, its
/// <c>Pictures</c> stream and its property sets go through PowerSharp's own record, persist and encryption writers (<see cref="PptFixtureTranscoder"/>), so a
/// failure is the encryption's and not the deck's. The cases are the RC4 key sizes 40, 56, 96 and 128, and a password with non-ASCII characters; PowerPoint's own
/// encrypted files are opened first as the control that proves the way of opening works.
/// </summary>
/// <remarks>
/// Opt-in (<see cref="PowerPointInterop"/>): inconclusive, and nothing is started, unless <c>POWERSHARP_POWERPOINT_WRAPPER</c> names the PowerPoint wrapper of
/// the reference runner; in the <c>ReferenceRunner</c> category (on demand and nightly). One method, one turn of the wrapper.
/// </remarks>
[TestClass]
[DoNotParallelize]
[TestCategory(TestCategories.ReferenceRunner)]
[Requirement("FR-SEC-070")]
[Requirement("FR-SEC-071")]
[Requirement("FR-SEC-077")]
public sealed class PptEncryptionInteropTests
{
    private sealed record Case(string Name, string File, string Password, int Bits);

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void PowerSharpEncryptedPpt_OpensInPowerPointWithItsPassword()
    {
        _ = PowerPointInterop.RequireWrapper();
        IReadOnlyList<PptRc4FixtureTests.Fixture> fixtures = PptRc4FixtureTests.Manifested();
        using var folder = new TestTempDirectory();
        var controls = new List<PowerPointOpenJob>();
        string unicodePassword = string.Empty;
        foreach (PptRc4FixtureTests.Fixture fixture in fixtures.Where(static f => f.Password is not null))
        {
            string controlPath = folder.GetPath(fixture.File);
            File.WriteAllBytes(controlPath, fixture.Bytes);
            controls.Add(new PowerPointOpenJob(controlPath, fixture.Password!));
            if (fixture.File.Contains("unicode", StringComparison.Ordinal))
            {
                unicodePassword = fixture.Password!;
            }
        }

        Case[] cases =
        [
            new("rc4-128", "ps-rc4-128.ppt", controls[0].Password, 128),
            new("rc4-96", "ps-rc4-96.ppt", controls[0].Password, 96),
            new("rc4-56", "ps-rc4-56.ppt", controls[0].Password, 56),
            new("rc4-40", "ps-rc4-40.ppt", controls[0].Password, 40),
            new("rc4-128-unicode-password", "ps-rc4-128-unicode.ppt", unicodePassword, 128),
        ];

        byte[] twin = fixtures.Single(static f => f.Password is null).Bytes;
        using var blobs = new BlobStore();
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()));
        var jobs = new List<PowerPointOpenJob>(controls);
        ulong seed = 2026;
        foreach (Case c in cases)
        {
            string path = folder.GetPath(c.File);
            File.WriteAllBytes(path, PptFixtureTranscoder.Encrypt(twin, c.Password, c.Bits, seed++, scope, blobs));
            jobs.Add(new PowerPointOpenJob(path, c.Password));
        }

        IReadOnlyList<PowerPointOpenResult> results = PowerPointInterop.Open(jobs, folder.Path);

        for (int i = 0; i < results.Count; i++)
        {
            string name = i < controls.Count ? "PowerPoint's own fixture " + Path.GetFileName(jobs[i].File) : cases[i - controls.Count].Name;
            Assert.IsTrue(results[i].Opened, name + " did not open: " + results[i].Error);
            Assert.AreEqual(2, results[i].Slides, name);
            Assert.AreEqual("PowerSharp encryption fixture", results[i].Title, name);
        }
    }
}
