// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Formats;
using PowerSharp.Formats.Odf;
using PowerSharp.Formats.Odf.Geometry;
using PowerSharp.Formats.Odf.Manifest;
using PowerSharp.Fuzz.Odf;
using PowerSharp.Packaging.Zip;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Security;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Odf;

/// <summary>
/// Replays the regression seeds of the OpenDocument fuzz targets (T23.26.01, TR-ODP-010): each seed is read, or refused through the error model, twice with one result; no other
/// exception may escape.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-ODP-010")]
[Requirement("FR-ODP-454")]
public sealed class FuzzRegressionTests
{
    private static readonly string[] s_targets = ["odf-document", "odf-encryption", "odf-geometry", "odf-manifest", "odf-package"];

    private static string SeedRoot
    {
        get
        {
            var directory = new DirectoryInfo(AppContext.BaseDirectory);
            while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "PowerSharp.slnx")))
            {
                directory = directory.Parent;
            }

            return Path.Combine(directory?.FullName ?? throw new InvalidOperationException("The repository root was not found."), "fuzz", "Odf", "seeds");
        }
    }

    [TestMethod]
    public void EveryTargetHasSeeds()
    {
        CollectionAssert.AreEquivalent(s_targets, Directory.GetDirectories(SeedRoot).Select(Path.GetFileName).ToArray());
        Assert.IsTrue(s_targets.All(static target => Directory.GetFiles(Path.Combine(SeedRoot, target), "*.bin").Length > 0));
    }

    [TestMethod]
    [DataRow("odf-document")]
    [DataRow("odf-encryption")]
    [DataRow("odf-geometry")]
    [DataRow("odf-manifest")]
    [DataRow("odf-package")]
    public void EverySeed_IsReadOrRefusedThroughTheErrorModel(string target)
    {
        foreach (string file in Directory.GetFiles(Path.Combine(SeedRoot, target), "*.bin").Order(StringComparer.Ordinal))
        {
            byte[] input = File.ReadAllBytes(file);

            Assert.AreEqual(Replay(target, input), Replay(target, input), file);
        }
    }

    [TestMethod]
    public void EncryptedSeed_IsDecryptedWithThePassword()
    {
        string manifest = OdfFuzzDocuments.EncryptedManifest(
            "http://www.w3.org/2001/04/xmlenc#aes256-cbc",
            "manifest:key-derivation-name=\"PBKDF2\" manifest:key-size=\"32\" manifest:iteration-count=\"1\"",
            "urn:oasis:names:tc:opendocument:xmlns:manifest:1.0#sha256-1k");

        using var presentation = Presentation.Load(
            new MemoryStream(OdfFuzzDocuments.Package(Encoding.UTF8.GetBytes(manifest), isEncrypted: true)),
            new LoadOptions { Format = DocumentFormat.Odp, Password = SecretValue.FromChars(OdfFuzzDocuments.Password) });

        Assert.HasCount(1, presentation.Slides);
    }

    private static string Replay(string target, byte[] input)
    {
        try
        {
            switch (target)
            {
                case "odf-document":
                    return Load(input, DocumentFormat.Fodp, null);
                case "odf-package":
                    return Load(input, DocumentFormat.Odp, null);
                case "odf-encryption":
                    return Load(OdfFuzzDocuments.Package(input, isEncrypted: true), DocumentFormat.Odp, SecretValue.FromChars(OdfFuzzDocuments.Password));
                case "odf-manifest":
                    using (var scope = new OperationScope(ResourceLimits.Untrusted, new DiagnosticsReporter(new CollectingDiagnosticsSink())))
                    using (var zip = ZipPackageReader.Open(new MemoryStream(OdfFuzzDocuments.Package(input, isEncrypted: false)), scope, ZipRecoveryMode.OnFailure))
                    {
                        return string.Join('\n', ManifestReader.Read(zip, scope, "application/vnd.oasis.opendocument.presentation").Entries.Select(static entry => entry.FullPath));
                    }

                default:
                    string[] lines = Encoding.UTF8.GetString(input).Split('\n');
                    var reporter = new DiagnosticsReporter(new CollectingDiagnosticsSink());
                    EnhancedPath path = EnhancedPathParser.Parse(lines[0], new OdpLimits(), reporter);
                    return path.Commands.Count + "|" + string.Join('|', lines.Skip(1).Select(static line => OdfFormulaParser.TryParse(line, out _)));
            }
        }
        catch (PowerSharpException exception)
        {
            return exception.GetType().Name + " " + exception.Message;
        }
    }

    private static string Load(byte[] input, DocumentFormat format, SecretValue? password)
    {
        using var presentation = Presentation.Load(new MemoryStream(input), new LoadOptions { Format = format, Password = password, Limits = ResourceLimits.Untrusted });
        (int elements, string digest) = OdfFuzzDocuments.Describe(presentation);
        return elements + "\n" + digest;
    }
}
