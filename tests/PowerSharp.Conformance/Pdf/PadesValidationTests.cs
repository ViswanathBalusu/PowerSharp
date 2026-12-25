// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics.Tracing;
using System.Formats.Asn1;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Export.Pdf;
using PowerSharp.Export.Pdf.Tests.Signing;
using PowerSharp.Testing;

namespace PowerSharp.Conformance.Pdf;

/// <summary>Signed files in readers that share no code with the writer: pdfsig of Poppler for the signatures, OpenSSL for the document time-stamp, qpdf for the structure and veraPDF for the profiles (T27.21.06).</summary>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
public sealed class PadesValidationTests
{
    private static readonly PadesLevel[] s_levels = [PadesLevel.BB, PadesLevel.BT, PadesLevel.BLT, PadesLevel.BLTA];

    public static IEnumerable<PadesLevel> Levels => s_levels;

    [TestMethod]
    [DynamicData(nameof(Levels))]
    [Requirement("TR-PDF-027")]
    [Timeout(120_000, CooperativeCancellation = true)]
    public void SignedFile_IsValidInPdfsig(PadesLevel level)
    {
        foreach (bool isEc in (bool[])[false, true])
        {
            byte[] file = Sign(level, null, isEc);

            string report = RunPdfsig(file);

            // Poppler does not know the sub-filter ETSI.RFC3161 of a document time-stamp; OpenSSL checks that one.
            Assert.AreEqual(1, Regex.Count(report, "Signature Validation: Signature is Valid\\.", RegexOptions.CultureInvariant), report);
            Assert.Contains("ETSI.CAdES.detached", report);
            Assert.Contains(isEc ? "Test Signer EC" : "Test Signer RSA", report);

            // Only what comes after the store of B-LT is outside the first signature; the document time-stamp covers all.
            Assert.AreEqual(level != PadesLevel.BLT, report.Contains("Total document signed", StringComparison.Ordinal), report);
        }
    }

    [TestMethod]
    [Requirement("TR-PDF-027")]
    [Requirement("FR-PDF-466")]
    [Timeout(120_000, CooperativeCancellation = true)]
    public void DocumentTimestamp_IsValidInOpenSsl()
    {
        byte[] file = Sign(PadesLevel.BLTA, null);
        string text = Encoding.Latin1.GetString(file);
        Match range = Regex.Matches(text, @"/SubFilter/ETSI\.RFC3161/ByteRange\[0 (\d+) (\d+) (\d+) *\]", RegexOptions.CultureInvariant)[^1];
        int first = int.Parse(range.Groups[1].Value, CultureInfo.InvariantCulture);
        int second = int.Parse(range.Groups[2].Value, CultureInfo.InvariantCulture);
        Assert.AreEqual(file.Length, second + int.Parse(range.Groups[3].Value, CultureInfo.InvariantCulture));
        byte[] covered = [.. file[..first], .. file[second..]];
        byte[] contents = Convert.FromHexString(text[(first + 1)..(second - 1)]);
        _ = AsnDecoder.ReadEncodedValue(contents, AsnEncodingRules.BER, out _, out _, out int length);

        (int exitCode, string report) = RunOpenSsl(contents[..length], covered);
        Assert.AreEqual(0, exitCode, report);
        Assert.Contains("Verification: OK", report);

        // The control: one other byte.
        covered[^1] ^= 1;
        Assert.AreNotEqual(0, RunOpenSsl(contents[..length], covered).ExitCode);
    }

    // The control: the tool sees a change of one byte.
    [TestMethod]
    [Requirement("TR-PDF-027")]
    [Timeout(120_000, CooperativeCancellation = true)]
    public void ChangedFile_IsNotValidInPdfsig()
    {
        byte[] file = Sign(PadesLevel.BB, null);
        int at = file.AsSpan().IndexOf("/Producer"u8);
        file[at + 12] ^= 1;

        Assert.DoesNotContain("Signature is Valid.", RunPdfsig(file));
    }

    [TestMethod]
    [DynamicData(nameof(Levels))]
    [Requirement("FR-PDF-465")]
    [Requirement("FR-PDF-466")]
    [Timeout(120_000, CooperativeCancellation = true)]
    public void SignedFile_HasACleanStructure(PadesLevel level)
    {
        foreach (string? compliance in (string?[])[null, "pdfa-2b", "pdfa-4"])
        {
            Assert.IsNull(Qpdf.Check(Sign(level, compliance)), compliance);
        }
    }

    [TestMethod]
    [DataRow("pdfa-2b", "2b")]
    [DataRow("pdfua-1", "ua1")]
    [DataRow("pdfa-4", "4")]
    [DataRow("pdfua-2", "ua2")]
    [Requirement("FR-PDF-469")]
    [Timeout(300_000, CooperativeCancellation = true)]
    public void SignedFile_KeepsItsProfile(string compliance, string flavour)
    {
        foreach (PadesLevel level in s_levels)
        {
            IReadOnlyList<string> failed = VeraPdf.Validate(Sign(level, compliance), flavour, "signed-" + level);
            Assert.AreEqual(0, failed.Count, level + ": " + string.Join("; ", failed));
        }
    }

    [TestMethod]
    [Requirement("FR-PDF-464")]
    [Requirement("FR-PDF-465")]
    [Timeout(120_000, CooperativeCancellation = true)]
    public void Signing_OpensNoConnection()
    {
        using var guard = new ConnectionListener();
        foreach (PadesLevel level in s_levels)
        {
            _ = Sign(level, null);
        }

        Assert.AreEqual(0, guard.Attempts.Count, string.Join("; ", guard.Attempts));

        // The control: the guard sees a connection.
        using var server = new TcpListener(IPAddress.Loopback, 0);
        server.Start();
        using var client = new TcpClient();
        client.Connect((IPEndPoint)server.LocalEndpoint);
        Assert.AreNotEqual(0, guard.Attempts.Count);
    }

    private static byte[] Sign(PadesLevel level, string? compliance, bool isEc = false)
    {
        using Presentation deck = PdfUaTests.RichDeck();
        var options = new PdfExportOptions
        {
            Compliance = compliance is null ? PdfCompliance.Pdf17 : PdfCompliance.Parse(compliance),
            Metadata = new PdfMetadataOptions { Title = "Conformance", Language = "en-US" },
            Signature = SigningParts.Options(level, isEc ? SigningParts.EcSigner : null),
        };
        using var output = new MemoryStream();
        _ = deck.SaveAsPdf(output, options);
        return output.ToArray();
    }

    private static string RunPdfsig(byte[] file)
    {
        // The certificates are of the test, so only the signatures are checked. An empty key store keeps the one of the user out.
        DirectoryInfo store = Directory.CreateTempSubdirectory("pdfsig");
        try
        {
            return PdfTool.Run("pdfsig", ["-nssdir", store.FullName, "-nocert", "-no-ocsp"], file).Text;
        }
        finally
        {
            store.Delete(recursive: true);
        }
    }

    private static (int ExitCode, string Text) RunOpenSsl(byte[] token, byte[] data)
    {
        if (!PdfTool.Run("openssl", ["version", "-a"], null).Text.StartsWith("OpenSSL ", StringComparison.Ordinal))
        {
            Assert.Inconclusive("The test needs the command line of OpenSSL.");
        }

        DirectoryInfo directory = Directory.CreateTempSubdirectory("openssl");
        try
        {
            string tokenPath = Path.Combine(directory.FullName, "token.der");
            string issuerPath = Path.Combine(directory.FullName, "issuer.pem");
            File.WriteAllBytes(tokenPath, token);
            File.WriteAllText(issuerPath, SigningParts.Issuer.ExportCertificatePem());
            string time = SigningParts.Now.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture);
            return PdfTool.Run("openssl", ["ts", "-verify", "-attime", time, "-token_in", "-in", tokenPath, "-CAfile", issuerPath, "-data"], data);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    // The sources of the runtime report each name that is resolved and each connection that is tried in the process.
    private sealed class ConnectionListener : EventListener
    {
        // Made on first use: the constructor of the base class calls the overrides before this class is initialized.
        private ConcurrentQueue<string>? _attempts;

        public ConcurrentQueue<string> Attempts => LazyQueue();

        protected override void OnEventSourceCreated(EventSource eventSource)
        {
            if (eventSource.Name is "System.Net.Sockets" or "System.Net.NameResolution" or "System.Net.Http")
            {
                EnableEvents(eventSource, EventLevel.Informational);
            }
        }

        protected override void OnEventWritten(EventWrittenEventArgs eventData)
        {
            if (eventData.EventName is "ConnectStart" or "ResolutionStart" or "RequestStart")
            {
                LazyQueue().Enqueue(eventData.EventSource.Name + " " + eventData.EventName);
            }
        }

        private ConcurrentQueue<string> LazyQueue()
        {
            return System.Threading.LazyInitializer.EnsureInitialized(ref _attempts, static () => new ConcurrentQueue<string>());
        }
    }
}
