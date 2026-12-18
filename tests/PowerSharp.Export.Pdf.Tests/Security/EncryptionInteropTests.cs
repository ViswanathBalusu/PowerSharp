// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using PowerSharp.Export.Pdf.Metadata;
using PowerSharp.Export.Pdf.Security;
using PowerSharp.Export.Pdf.Tests.EndToEnd;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Testing;
using PowerSharp.Testing;

namespace PowerSharp.Export.Pdf.Tests.Security;

/// <summary>
/// The encryption interoperability suite (T27.18.06, TR-PDF-022): exports with each algorithm (RC4 40-bit, RC4 128-bit, AES-128, AES-256)
/// and many permission sets are opened with an independent implementation, qpdf, with the user password and with the owner password, and
/// the permissions are read back from what qpdf reports and from the <c>/P</c> entry of the file. The expected values come from the
/// permission semantics of ISO 32000-2 table 22 as this class writes them, not from <see cref="PermissionPolicy"/>.
/// </summary>
/// <remarks>
/// <para>
/// The qpdf checks run where qpdf is on <c>PATH</c> and are inconclusive elsewhere, like the other external-tool checks. The CI test job
/// installs qpdf on every Tier 1 leg. The tests live in this project and not in <c>tests/PowerSharp.Conformance</c>, because the writer and
/// its encryption settings are internal until the public options of S27.03 exist, and the conformance project has no access to internals
/// (FR-TST-010).
/// </para>
/// <para>
/// The chapter 31 parser (<c>PowerSharp.Import.Pdf</c>, milestone M6) does not exist yet, so the second half of TR-PDF-022 is recorded as
/// inconclusive by <see cref="ChapterThirtyOneParser_OpensEveryAlgorithmWithBothPasswords"/> until it does.
/// </para>
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed partial class EncryptionInteropTests
{
    private const string UserPassword = "user-Pw-7";
    private const string OwnerPassword = "owner-Pw-9";
    private const string Title = "Secret board deck";
    private const int QpdfTimeoutMilliseconds = 30_000;

    private static readonly PdfEncryptionAlgorithm[] s_algorithms =
    [
        PdfEncryptionAlgorithm.Rc4With40BitKey,
        PdfEncryptionAlgorithm.Rc4With128BitKey,
        PdfEncryptionAlgorithm.Aes128,
        PdfEncryptionAlgorithm.Aes256,
    ];

    private static readonly (string Name, PdfPermissions Permissions)[] s_permissionSets =
    [
        ("All", PdfPermissions.All),
        ("None", PdfPermissions.None),
        ("PrintOnly", PdfPermissions.Print),
        ("ModifyOnly", PdfPermissions.Modify),
        ("CopyOnly", PdfPermissions.Copy),
        ("AnnotateOnly", PdfPermissions.Annotate),
        ("FillFormsOnly", PdfPermissions.FillForms),
        ("AccessibilityOnly", PdfPermissions.ExtractForAccessibility),
        ("AssembleOnly", PdfPermissions.Assemble),
        ("PrintHighQualityOnly", PdfPermissions.PrintHighQuality),
        ("PrintAndCopy", PdfPermissions.Print | PdfPermissions.Copy),
        ("AllButPrint", PdfPermissions.All & ~PdfPermissions.Print),
    ];

    public static IEnumerable<object[]> Algorithms => s_algorithms.Select(static a => new object[] { a });

    public static IEnumerable<object[]> AlgorithmsAndLayouts =>
        s_algorithms.SelectMany(static a => new[] { new object[] { a, false }, new object[] { a, true } });

    public static IEnumerable<object[]> AlgorithmsAndPermissions =>
        s_algorithms.SelectMany(static a => s_permissionSets.Select(p => new object[] { a, p.Name, p.Permissions }));

    public static IEnumerable<object[]> PreRevisionSixAlgorithms =>
        s_algorithms.Where(static a => a is not PdfEncryptionAlgorithm.Aes256).Select(static a => new object[] { a });

    public static IEnumerable<object[]> AesAlgorithms =>
        s_algorithms.Where(static a => a is PdfEncryptionAlgorithm.Aes128 or PdfEncryptionAlgorithm.Aes256).Select(static a => new object[] { a });

    // ---- qpdf ------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [TestCategory(TestCategories.External)]
    [Requirement("TR-PDF-022")]
    [DynamicData(nameof(AlgorithmsAndLayouts))]
    public void Qpdf_DecryptsEveryAlgorithmWithUserAndOwnerPassword(PdfEncryptionAlgorithm algorithm, bool packed)
    {
        string? qpdf = RequireQpdf();
        if (qpdf is null)
        {
            return;
        }

        PdfPermissions permissions = PdfPermissions.Print | PdfPermissions.Copy;
        byte[] plain = ExportedPdf.Export([Scene()], Settings(null, packed: packed));
        string expectedContent = ExportedPdf.ContentStreams(plain).Single();
        byte[] file = ExportedPdf.Export([Scene()], Settings(Encryption(algorithm, UserPassword, OwnerPassword, permissions), packed: packed));
        Assert.DoesNotContain(expectedContent, ExportedPdf.Latin1(file), "The content stream must not be readable in the encrypted file.");

        using TempFolder folder = new();
        string input = folder.Write("input.pdf", file);

        // Without a password and with a wrong one, the file does not open: it is encrypted.
        Assert.AreEqual(2, Run(qpdf, "--check", input).ExitCode, "No password must be refused.");
        Assert.AreEqual(2, Run(qpdf, "--password=wrong-password", "--check", input).ExitCode, "A wrong password must be refused.");

        foreach ((string role, string password) in new[] { ("user", UserPassword), ("owner", OwnerPassword) })
        {
            string label = algorithm + "/" + (packed ? "packed" : "classic") + "/" + role + " password";

            QpdfResult check = Run(qpdf, "--password=" + password, "--check", input);
            Assert.AreEqual(0, check.ExitCode, label + ": " + check.Text);
            Assert.Contains("No syntax or stream encoding errors found", check.Text, label + ": " + check.Text);

            // QDF mode decrypts, unpacks object streams and uncompresses streams, and --normalize-content=n keeps the content bytes.
            string output = Path.Combine(folder.Path, role + ".qdf");
            QpdfResult decrypt = Run(qpdf, "--password=" + password, "--qdf", "--normalize-content=n", "--object-streams=disable", input, output);
            Assert.AreEqual(0, decrypt.ExitCode, label + ": " + decrypt.Text);
            string decrypted = ExportedPdf.Latin1(File.ReadAllBytes(output));
            Assert.Contains(expectedContent, decrypted, label + ": the decrypted page content differs from the unencrypted export.");
            Assert.Contains("(" + Title + ")", decrypted, label + ": the decrypted document information has no title.");
            Assert.DoesNotContain("/Encrypt", decrypted, label + ": qpdf kept the encryption dictionary.");
        }
    }

    [TestMethod]
    [TestCategory(TestCategories.External)]
    [Requirement("TR-PDF-022")]
    [DynamicData(nameof(AlgorithmsAndPermissions))]
    public void Qpdf_ReadsBackEveryPermissionBit(PdfEncryptionAlgorithm algorithm, string name, PdfPermissions permissions)
    {
        string? qpdf = RequireQpdf();
        if (qpdf is null)
        {
            return;
        }

        int revision = RevisionOf(algorithm);
        byte[] file = ExportedPdf.Export([Scene()], Settings(Encryption(algorithm, UserPassword, OwnerPassword, permissions)));
        string label = algorithm + "/" + name;

        // The /P entry as the file has it, from the encryption dictionary and not from the writer: ISO 32000-2 table 22.
        string encrypt = ExportedPdf.ObjectBody(file, EncryptObjectNumber(file));
        Match entry = PermissionEntry().Match(encrypt);
        Assert.IsTrue(entry.Success, label + ": /P is missing from " + encrypt);
        int storedBits = int.Parse(entry.Groups[1].Value, CultureInfo.InvariantCulture);
        Assert.AreEqual(ExpectedBits(revision, permissions), storedBits, label + ": /P");
        Assert.AreEqual(revision, int.Parse(RevisionEntry().Match(encrypt).Groups[1].Value, CultureInfo.InvariantCulture), label + ": /R");

        using TempFolder folder = new();
        string input = folder.Write("input.pdf", file);
        Dictionary<string, bool> expected = ExpectedCapabilities(revision, permissions);

        foreach ((string role, string password) in new[] { ("user", UserPassword), ("owner", OwnerPassword) })
        {
            QpdfResult shown = Run(qpdf, "--password=" + password, "--show-encryption", input);
            Assert.AreEqual(0, shown.ExitCode, label + "/" + role + ": " + shown.Text);
            Assert.Contains("R = " + revision.ToString(CultureInfo.InvariantCulture), shown.Text, label + "/" + role + ": " + shown.Text);
            Assert.Contains("P = " + storedBits.ToString(CultureInfo.InvariantCulture), shown.Text, label + "/" + role + ": " + shown.Text);
            Assert.Contains("Supplied password is " + role + " password", shown.Text, label + "/" + role + ": " + shown.Text);

            Dictionary<string, bool> reported = Capabilities(shown.Text);
            foreach ((string capability, bool allowed) in expected)
            {
                Assert.IsTrue(reported.TryGetValue(capability, out bool actual), label + "/" + role + ": qpdf did not report '" + capability + "': " + shown.Text);
                Assert.AreEqual(allowed, actual, label + "/" + role + ": '" + capability + "' with permissions " + permissions);
            }
        }
    }

    [TestMethod]
    [TestCategory(TestCategories.External)]
    [Requirement("TR-PDF-022")]
    [DynamicData(nameof(PreRevisionSixAlgorithms))]
    public void Qpdf_RecoversTheUserPasswordFromTheOwnerEntryOfRevisionsTwoToFour(PdfEncryptionAlgorithm algorithm)
    {
        string? qpdf = RequireQpdf();
        if (qpdf is null)
        {
            return;
        }

        // Revisions 2 to 4 only: revision 6 stores the file key encrypted for each password, so /O holds no user password to recover.
        byte[] file = ExportedPdf.Export([Scene()], Settings(Encryption(algorithm, UserPassword, OwnerPassword, PdfPermissions.Print)));
        using TempFolder folder = new();
        QpdfResult shown = Run(qpdf, "--password=" + OwnerPassword, "--show-encryption", folder.Write("input.pdf", file));
        Assert.AreEqual(0, shown.ExitCode, shown.Text);

        // Algorithm 7 (the owner password opens /O to the user password) is the check that /O was built with Algorithm 3 and the owner password.
        Assert.Contains("User password = " + UserPassword, shown.Text, shown.Text);
    }

    [TestMethod]
    [TestCategory(TestCategories.External)]
    [Requirement("TR-PDF-022")]
    [DynamicData(nameof(Algorithms))]
    public void Qpdf_OpensAFileWithAnEmptyUserPasswordWithoutAskingAndWithTheOwnerPassword(PdfEncryptionAlgorithm algorithm)
    {
        string? qpdf = RequireQpdf();
        if (qpdf is null)
        {
            return;
        }

        int revision = RevisionOf(algorithm);
        PdfPermissions permissions = PdfPermissions.Print | PdfPermissions.ExtractForAccessibility;
        byte[] plain = ExportedPdf.Export([Scene()], Settings(null));
        string expectedContent = ExportedPdf.ContentStreams(plain).Single();
        byte[] file = ExportedPdf.Export([Scene()], Settings(Encryption(algorithm, null, OwnerPassword, permissions)));
        using TempFolder folder = new();
        string input = folder.Write("input.pdf", file);

        // The reader that supplies no password gets the user rights (the empty user password), the reader with the owner password the owner role.
        foreach ((string? password, string role) in new[] { ((string?)null, "user"), (OwnerPassword, "owner") })
        {
            string[] prefix = password is null ? [] : ["--password=" + password];
            string label = algorithm + "/" + (password is null ? "no password" : "owner password");

            QpdfResult check = Run(qpdf, [.. prefix, "--check", input]);
            Assert.AreEqual(0, check.ExitCode, label + ": " + check.Text);

            QpdfResult shown = Run(qpdf, [.. prefix, "--show-encryption", input]);
            Assert.AreEqual(0, shown.ExitCode, label + ": " + shown.Text);
            Assert.Contains("Supplied password is " + role + " password", shown.Text, label + ": " + shown.Text);
            Dictionary<string, bool> reported = Capabilities(shown.Text);
            foreach ((string capability, bool allowed) in ExpectedCapabilities(revision, permissions))
            {
                Assert.IsTrue(reported.TryGetValue(capability, out bool actual), label + ": qpdf did not report '" + capability + "': " + shown.Text);
                Assert.AreEqual(allowed, actual, label + ": '" + capability + "'");
            }

            string output = Path.Combine(folder.Path, role + ".qdf");
            QpdfResult decrypt = Run(qpdf, [.. prefix, "--qdf", "--normalize-content=n", "--object-streams=disable", input, output]);
            Assert.AreEqual(0, decrypt.ExitCode, label + ": " + decrypt.Text);
            Assert.Contains(expectedContent, ExportedPdf.Latin1(File.ReadAllBytes(output)), label + ": the decrypted page content differs from the unencrypted export.");
        }
    }

    [TestMethod]
    [TestCategory(TestCategories.External)]
    [Requirement("TR-PDF-022")]
    [DynamicData(nameof(AesAlgorithms))]
    public void Qpdf_DecryptsAnAesFileWhoseMetadataIsNotEncrypted(PdfEncryptionAlgorithm algorithm)
    {
        string? qpdf = RequireQpdf();
        if (qpdf is null)
        {
            return;
        }

        byte[] plain = ExportedPdf.Export([Scene()], Settings(null));
        string expectedContent = ExportedPdf.ContentStreams(plain).Single();
        PdfEncryptionSettings encryption = Encryption(algorithm, UserPassword, OwnerPassword, PdfPermissions.All) with { EncryptMetadata = false };
        byte[] file = ExportedPdf.Export([Scene()], Settings(encryption));
        Assert.Contains("<?xpacket", ExportedPdf.Latin1(file), "With EncryptMetadata false the XMP packet is stored in the clear.");

        using TempFolder folder = new();
        string input = folder.Write("input.pdf", file);
        foreach ((string role, string password) in new[] { ("user", UserPassword), ("owner", OwnerPassword) })
        {
            string label = algorithm + "/" + role + " password";
            QpdfResult check = Run(qpdf, "--password=" + password, "--check", input);
            Assert.AreEqual(0, check.ExitCode, label + ": " + check.Text);

            string output = Path.Combine(folder.Path, role + ".qdf");
            QpdfResult decrypt = Run(qpdf, "--password=" + password, "--qdf", "--normalize-content=n", "--object-streams=disable", input, output);
            Assert.AreEqual(0, decrypt.ExitCode, label + ": " + decrypt.Text);
            string decrypted = ExportedPdf.Latin1(File.ReadAllBytes(output));
            Assert.Contains(expectedContent, decrypted, label + ": the decrypted page content differs from the unencrypted export.");
            Assert.Contains("<?xpacket", decrypted, label + ": the metadata stream is missing after decryption.");
        }
    }

    // Chapter 31 parser ----------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [TestCategory(TestCategories.External)]
    [Requirement("TR-PDF-022")]
    public void ChapterThirtyOneParser_OpensEveryAlgorithmWithBothPasswords()
    {
        // TR-PDF-022 asks for the parser of chapter 31 (PowerSharp.Import.Pdf, milestone M6) as the second reader. That project has only
        // PdfImportLimits so far: there is no document type that opens a file, authenticates a password or reports permissions (FR-IMP-081
        // to FR-IMP-085). When it exists, this test exports with each algorithm and the permission sets above, opens each file with the
        // empty password, the user password and the owner password, and compares the permissions it reports with ExpectedCapabilities.
        Assert.Inconclusive("The chapter 31 PDF parser (PowerSharp.Import.Pdf, milestone M6) cannot open or decrypt a file yet; this check cannot run until it can.");
    }

    // Helpers ---------------------------------------------------------------------------------------------------------------------------

    private static DisplayList Scene()
    {
        return ConformanceScenes.Load("fill-star-evenodd").List;
    }

    private static PdfEncryptionSettings Encryption(PdfEncryptionAlgorithm algorithm, string? user, string? owner, PdfPermissions permissions)
    {
        return new PdfEncryptionSettings { Algorithm = algorithm, UserPassword = user, OwnerPassword = owner, Permissions = permissions };
    }

    private static PdfDocumentWriterSettings Settings(PdfEncryptionSettings? encryption, bool packed = false)
    {
        return new PdfDocumentWriterSettings
        {
            ObjectStreams = packed,
            Language = "en-US",
            Information = new PdfInformation { Title = Title },
            Xmp = new XmpMetadata(),
            Encryption = encryption,
        };
    }

    private static int RevisionOf(PdfEncryptionAlgorithm algorithm)
    {
        return algorithm switch
        {
            PdfEncryptionAlgorithm.Rc4With40BitKey => 2,
            PdfEncryptionAlgorithm.Rc4With128BitKey => 3,
            PdfEncryptionAlgorithm.Aes128 => 4,
            PdfEncryptionAlgorithm.Aes256 => 6,
            _ => throw new ArgumentOutOfRangeException(nameof(algorithm)),
        };
    }

    // ISO 32000-2 table 22: bit n (1-based) of /P. Bits 1 and 2 are 0, bits 7 and 8 and 13 to 32 are 1. Revision 2 has no bits 9 to 12
    // (they are written as 1).
    private static int ExpectedBits(int revision, PdfPermissions permissions)
    {
        int flags = (int)permissions;
        return revision == 2
            ? unchecked((int)0xFFFFFFC0) | (flags & 0b0011_1100)
            : unchecked((int)0xFFFFF0C0) | flags;
    }

    // What qpdf reports for a file whose reader holds the given permissions, with the meaning of table 22 for each revision.
    private static Dictionary<string, bool> ExpectedCapabilities(int revision, PdfPermissions p)
    {
        bool Has(PdfPermissions flag)
        {
            return (p & flag) != 0;
        }

        bool modern = revision >= 3;
        return new Dictionary<string, bool>(StringComparer.Ordinal)
        {
            ["print low resolution"] = Has(PdfPermissions.Print),
            ["print high resolution"] = Has(PdfPermissions.Print) && (!modern || Has(PdfPermissions.PrintHighQuality)),
            ["modify document assembly"] = modern ? Has(PdfPermissions.Assemble) : Has(PdfPermissions.Modify),
            ["modify forms"] = modern ? Has(PdfPermissions.FillForms) : Has(PdfPermissions.Annotate),
            ["modify annotations"] = Has(PdfPermissions.Annotate),
            ["modify other"] = Has(PdfPermissions.Modify),
            ["modify anything"] = Has(PdfPermissions.Modify) && Has(PdfPermissions.Annotate) && (!modern || (Has(PdfPermissions.FillForms) && Has(PdfPermissions.Assemble))),
            ["extract for any purpose"] = Has(PdfPermissions.Copy),
            ["extract for accessibility"] = modern ? Has(PdfPermissions.ExtractForAccessibility) : Has(PdfPermissions.Copy),
        };
    }

    private static Dictionary<string, bool> Capabilities(string showEncryption)
    {
        Dictionary<string, bool> result = new(StringComparer.Ordinal);
        foreach (Match match in CapabilityLine().Matches(showEncryption))
        {
            result[match.Groups[1].Value] = match.Groups[2].Value == "allowed";
        }

        return result;
    }

    private static int EncryptObjectNumber(byte[] file)
    {
        MatchCollection matches = EncryptReference().Matches(ExportedPdf.Latin1(file));
        Assert.IsNotEmpty(matches, "The trailer has no /Encrypt.");
        return int.Parse(matches[^1].Groups[1].Value, CultureInfo.InvariantCulture);
    }

    // Same pattern as the other external-tool checks: PATH only, inconclusive when the tool is absent.
    private static string? RequireQpdf()
    {
        string? qpdf = FindOnPath("qpdf");
        if (qpdf is null)
        {
            Assert.Inconclusive("qpdf is not installed; the CI legs install it and run this check.");
        }

        return qpdf;
    }

    private static string? FindOnPath(string tool)
    {
        string name = OperatingSystem.IsWindows() ? tool + ".exe" : tool;
        foreach (string directory in (Environment.GetEnvironmentVariable("PATH") ?? string.Empty).Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            string candidate = Path.Combine(directory.Trim(), name);
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        return null;
    }

    private static QpdfResult Run(string qpdf, params string[] arguments)
    {
        using Process process = new() { StartInfo = new ProcessStartInfo(qpdf, arguments) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false } };
        _ = process.Start();
        Task<string> output = process.StandardOutput.ReadToEndAsync();
        Task<string> error = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(QpdfTimeoutMilliseconds))
        {
            process.Kill(entireProcessTree: true);
            Assert.Fail("qpdf did not finish within " + QpdfTimeoutMilliseconds.ToString(CultureInfo.InvariantCulture) + " ms.");
        }

        process.WaitForExit();
        return new QpdfResult(process.ExitCode, output.GetAwaiter().GetResult() + error.GetAwaiter().GetResult());
    }

    private sealed record QpdfResult(int ExitCode, string Text);

    private sealed class TempFolder : IDisposable
    {
        public TempFolder()
        {
            Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "powersharp-pdf-enc-" + Guid.NewGuid().ToString("N"));
            _ = Directory.CreateDirectory(Path);
        }

        public string Path { get; }

        public string Write(string name, byte[] data)
        {
            string path = System.IO.Path.Combine(Path, name);
            File.WriteAllBytes(path, data);
            return path;
        }

        public void Dispose()
        {
            Directory.Delete(Path, recursive: true);
        }
    }

    [GeneratedRegex("/P (-?\\d+)", RegexOptions.CultureInvariant)]
    private static partial Regex PermissionEntry();

    [GeneratedRegex("/R (\\d+)", RegexOptions.CultureInvariant)]
    private static partial Regex RevisionEntry();

    [GeneratedRegex("/Encrypt (\\d+) 0 R", RegexOptions.CultureInvariant)]
    private static partial Regex EncryptReference();

    [GeneratedRegex("^([a-z ]+): (allowed|not allowed)\\s*$", RegexOptions.CultureInvariant | RegexOptions.Multiline)]
    private static partial Regex CapabilityLine();
}
