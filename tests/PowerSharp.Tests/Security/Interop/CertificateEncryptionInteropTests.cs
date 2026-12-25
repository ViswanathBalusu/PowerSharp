// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics;
using System.Security.Cryptography.X509Certificates;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Security;
using PowerSharp.Security.Encryption;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Security.Interop;

/// <summary>
/// The interop job of T32.17.03 (FR-SEC-030, TR-SEC-002) for files with a certificate key encryptor, in both directions: PowerSharp opens a file of PowerPoint with the private key, and
/// the DocRecrypt tool of Microsoft opens a file of PowerSharp with it.
/// </summary>
/// <remarks>
/// Opt-in: the tests are inconclusive, and start nothing, unless a maintainer prepared the runner as <c>corpus/security/certificate-encryption/manifest.json</c> says. The certificate is a
/// throwaway one in the personal store of the user; the tests read it there and change nothing in a store, the registry or Office.
/// </remarks>
[TestClass]
[DoNotParallelize]
[TestCategory(TestCategories.ReferenceRunner)]
[Requirement("FR-SEC-030")]
[Requirement("TR-SEC-002")]
public sealed class CertificateEncryptionInteropTests
{
    private const string ThumbprintVariable = "POWERSHARP_ESCROW_THUMBPRINT";
    private const string ToolVariable = "POWERSHARP_DOCRECRYPT";
    private const string TestPassword = "PowerSharp-Test-Escrow-1";
    private const string NewTestPassword = "PowerSharp-Test-Escrow-2";
    private static readonly TimeSpan s_toolTimeout = TimeSpan.FromSeconds(60);

    private static string RequireVariable(string name)
    {
        string? value = Environment.GetEnvironmentVariable(name);
        if (string.IsNullOrWhiteSpace(value))
        {
            Assert.Inconclusive($"Certificate interop is opt-in: set {name} as corpus/security/certificate-encryption/manifest.json says. Nothing was started.");
        }

        return value!;
    }

    private static X509Certificate2 RequireCertificate()
    {
        string thumbprint = RequireVariable(ThumbprintVariable).Replace(" ", string.Empty, StringComparison.Ordinal);
        using var store = new X509Store(StoreName.My, StoreLocation.CurrentUser);
        store.Open(OpenFlags.ReadOnly | OpenFlags.OpenExistingOnly);
        X509Certificate2? certificate = store.Certificates.Find(X509FindType.FindByThumbprint, thumbprint, validOnly: false).FirstOrDefault(static found => found.HasPrivateKey);
        return certificate ?? throw new AssertFailedException($"The personal store of the user has no certificate with a private key for {ThumbprintVariable}.");
    }

    private static Presentation Load(byte[] file, string password)
    {
        using var secret = SecretValue.FromChars(password);
        return Presentation.Load(new MemoryStream(file), new LoadOptions { Password = secret });
    }

    private static byte[] Deck()
    {
        using var presentation = Presentation.Create();
        _ = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        using var stream = new MemoryStream();
        presentation.Save(stream, DocumentFormat.Pptx);
        return stream.ToArray();
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void AFileOfPowerPoint_OpensWithThePrivateKey()
    {
        _ = PowerPointInterop.RequireWrapper();
        using X509Certificate2 certificate = RequireCertificate();
        using var folder = new TestTempDirectory();
        string path = folder.GetPath("powerpoint-escrow.pptx");
        _ = PowerPointInterop.Run("save-encrypted-in-powerpoint.ps1", path, path, TestPassword);
        using var blobs = new BlobStore();
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()));

        using FileStream file = File.OpenRead(path);
        using Stream package = blobs.Get(CertificateKeyEncryptor.Decrypt(file, certificate, blobs, scope)).OpenRead();
        using var presentation = Presentation.Load(package);

        Assert.HasCount(1, presentation.Slides);
        using Presentation withPassword = Load(File.ReadAllBytes(path), TestPassword);
        Assert.HasCount(1, withPassword.Slides);
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void AFileOfPowerSharp_OpensInPowerPoint_AndForDocRecrypt()
    {
        _ = PowerPointInterop.RequireWrapper();
        string tool = RequireVariable(ToolVariable);
        using X509Certificate2 certificate = RequireCertificate();
        using var folder = new TestTempDirectory();
        string path = folder.GetPath("powersharp-escrow.pptx");
        string opened = folder.GetPath("docrecrypt.pptx");
        using var blobs = new BlobStore();
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()));
        using (FileStream output = File.Create(path))
        {
            var parameters = AgileEncryptionParameters.FromSettings(new EncryptionSettings());
            EncryptedContainerWriter.WriteAgile(blobs.Get(blobs.Add(new MemoryStream(Deck()))), parameters, TestPassword, output, scope, RandomSource.System, [certificate]);
        }

        // The second key encryptor does not disturb the password.
        PowerPointOpenResult result = PowerPointInterop.Open([new PowerPointOpenJob(path, TestPassword)], folder.Path).Single();
        Assert.IsTrue(result.Opened, result.Error);
        Assert.AreEqual(1, result.Slides);

        var start = new ProcessStartInfo { FileName = tool, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (string argument in (string[])["-p", NewTestPassword, "-i", path, "-o", opened, "-q"])
        {
            start.ArgumentList.Add(argument);
        }

        using Process process = Process.Start(start) ?? throw new AssertFailedException("DocRecrypt did not start.");
        Task<string> text = process.StandardOutput.ReadToEndAsync();
        Task<string> error = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(s_toolTimeout))
        {
            process.Kill(entireProcessTree: true);
            Assert.Fail("DocRecrypt did not end within " + s_toolTimeout + ".");
        }

        Assert.IsTrue(File.Exists(opened), "DocRecrypt wrote no file: " + text.GetAwaiter().GetResult() + error.GetAwaiter().GetResult());
        using Presentation presentation = Load(File.ReadAllBytes(opened), NewTestPassword);
        Assert.HasCount(1, presentation.Slides);
    }
}
