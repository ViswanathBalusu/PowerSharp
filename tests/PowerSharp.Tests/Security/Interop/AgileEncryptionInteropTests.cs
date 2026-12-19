// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Security.Cryptography;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Security;
using PowerSharp.Security.Encryption;
using PowerSharp.Testing;
using PowerSharp.Tests.Security.Encryption;

namespace PowerSharp.Tests.Security.Interop;

/// <summary>
/// The interop job of T32.01.09 (FR-SEC-050, FR-SEC-055, SR-SEC-002, story criterion 3 of S32.01): PPTX files that PowerSharp encrypts open in PowerPoint with
/// their password. The plaintext is the package that PowerPoint itself wrote and PowerSharp decrypted from the corpus fixture, so a failure is the encryption's
/// and not the package's. The cases are the default (SHA-512/AES-256), SHA-384/AES-192, SHA-256/AES-128 and SHA-1/AES-128 (the parameter set that no
/// PowerPoint-written fixture covers), and a password with non-ASCII characters; the two PowerPoint fixtures are opened first as the control that proves the
/// way of opening works.
/// </summary>
/// <remarks>
/// Opt-in (<see cref="PowerPointInterop"/>): the tests are inconclusive, and start nothing, unless <c>POWERSHARP_POWERPOINT_WRAPPER</c> names the PowerPoint
/// wrapper of the reference runner. They are in the <c>ReferenceRunner</c> category (on demand and nightly). The test of this class opens all files in one turn
/// of the wrapper, which is slow and serialized with other users of PowerPoint, so it is one test method.
/// </remarks>
[TestClass]
[DoNotParallelize]
[TestCategory(TestCategories.ReferenceRunner)]
[Requirement("FR-SEC-050")]
[Requirement("FR-SEC-055")]
[Requirement("SR-SEC-002")]
public sealed class AgileEncryptionInteropTests
{
    private const string AsciiFixture = "agile-sha512-aes256-ascii-password.pptx";
    private const string UnicodeFixture = "agile-sha512-aes256-unicode-password.pptx";

    private sealed record Case(string Name, string File, string Password, EncryptionSettings Settings);

    private static string CopyInto(TestTempDirectory folder, string source)
    {
        string target = folder.GetPath("powerpoint-" + Path.GetFileName(source));
        File.Copy(source, target);
        return target;
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void PowerSharpEncryptedPptx_OpensInPowerPointWithItsPassword()
    {
        _ = PowerPointInterop.RequireWrapper();
        (string asciiPath, string asciiPassword, byte[] package) = AgileFixtureTests.DecryptFixture(AsciiFixture);
        (string unicodePath, string unicodePassword, _) = AgileFixtureTests.DecryptFixture(UnicodeFixture);
        Case[] cases =
        [
            new("default-sha512-aes256", "ps-sha512-aes256.pptx", asciiPassword, new EncryptionSettings()),
            new("sha384-aes192", "ps-sha384-aes192.pptx", asciiPassword, new EncryptionSettings { Hash = HashAlgorithmName.SHA384, KeyBits = 192 }),
            new("sha256-aes128", "ps-sha256-aes128.pptx", asciiPassword, new EncryptionSettings { Hash = HashAlgorithmName.SHA256, KeyBits = 128 }),
            new("sha1-aes128", "ps-sha1-aes128.pptx", asciiPassword, new EncryptionSettings { Hash = HashAlgorithmName.SHA1, KeyBits = 128 }),
            new("unicode-password", "ps-unicode-password.pptx", unicodePassword, new EncryptionSettings()),
        ];

        using var folder = new TestTempDirectory();
        asciiPath = CopyInto(folder, asciiPath);
        unicodePath = CopyInto(folder, unicodePath);
        using var blobs = new BlobStore();
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()));
        var jobs = new List<PowerPointOpenJob> { new(asciiPath, asciiPassword), new(unicodePath, unicodePassword) };
        foreach (Case c in cases)
        {
            string path = folder.GetPath(c.File);
            using FileStream output = File.Create(path);
            EncryptedContainerWriter.WriteAgile(
                blobs.Get(blobs.Add(package)),
                AgileEncryptionParameters.FromSettings(c.Settings),
                c.Password,
                output,
                scope,
                RandomSource.CreateDeterministic(2026));
            jobs.Add(new PowerPointOpenJob(path, c.Password));
        }

        IReadOnlyList<PowerPointOpenResult> results = PowerPointInterop.Open(jobs, folder.Path);

        for (int i = 0; i < results.Count; i++)
        {
            string name = i < 2 ? "PowerPoint's own fixture " + Path.GetFileName(jobs[i].File) : cases[i - 2].Name;
            Assert.IsTrue(results[i].Opened, name + " did not open: " + results[i].Error);
            Assert.AreEqual(2, results[i].Slides, name);
            Assert.AreEqual("PowerSharp encryption fixture", results[i].Title, name);
        }
    }
}
