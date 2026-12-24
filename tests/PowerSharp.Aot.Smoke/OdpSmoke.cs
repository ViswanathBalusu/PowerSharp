// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics;
using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using PowerSharp.Charts;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Security;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Smoke.Scenarios;

namespace PowerSharp.Aot.Smoke;

/// <summary>Saves a presentation as each OpenDocument format and loads it again, with a chart, a macro library and a signature (T23.26.03, NFR-ODP-005).</summary>
internal static class OdpSmoke
{
    private const string MacroFile = "Basic/Standard/Module1.xml";

    private const string Libraries = "<library:libraries xmlns:library=\"http://openoffice.org/2000/library\"><library:library library:name=\"Standard\" library:link=\"false\"/></library:libraries>";

    private const string Module = "<script:module xmlns:script=\"http://openoffice.org/2000/script\" script:name=\"Module1\" script:language=\"StarBasic\">Sub Main&#10;End Sub</script:module>";

    public static bool Run(ISmokeHost host)
    {
        long start = Stopwatch.GetTimestamp();
        try
        {
            RoundTrip();
            ChartMacrosAndSignature();
            host.WriteLine(string.Create(CultureInfo.InvariantCulture, $"SMOKE odp PASS {Stopwatch.GetElapsedTime(start).TotalMilliseconds:0}"));
            return true;
        }
#pragma warning disable CA1031 // The smoke app reports any failure of a step.
        catch (Exception exception)
#pragma warning restore CA1031
        {
            host.WriteLine("SMOKE odp FAIL " + exception);
            return false;
        }
    }

    private static void RoundTrip()
    {
        using var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        AutoShape box = slide.Shapes.Shapes.AddAutoShape(
            PresetShape.RoundRectangle,
            new Rect2D(Length.FromCentimeters(2), Length.FromCentimeters(3), Length.FromCentimeters(6), Length.FromCentimeters(4)),
            "Hello");
        box.Name = "Box";
        foreach (DocumentFormat format in (ReadOnlySpan<DocumentFormat>)[DocumentFormat.Odp, DocumentFormat.Otp, DocumentFormat.Fodp])
        {
            using var stream = new MemoryStream();
            presentation.Save(stream, format);
            stream.Position = 0;
            using var loaded = Presentation.Load(stream);
            if (loaded.SourceFormat != format || loaded.Slides.Count != 1 || loaded.Slides[0].Shapes.FindByName("Box") is not [AutoShape { TextBody: { } body }] || body.GetPlainText() != "Hello")
            {
                throw new InvalidOperationException("The presentation did not come back from " + format + ".");
            }
        }
    }

    private static void ChartMacrosAndSignature()
    {
        using var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        ChartFrame chart = slide.Shapes.Shapes.AddChart(
            ChartType.ClusteredColumn,
            new Rect2D(Length.FromCentimeters(2), Length.FromCentimeters(3), Length.FromCentimeters(12), Length.FromCentimeters(8)));
        chart.Name = "Chart";
        int series = chart.Chart.Series.Count;
        using var plain = new MemoryStream();
        presentation.Save(plain, DocumentFormat.Odp);
        AddMacros(plain);

        using var rsa = RSA.Create(2048);
        var request = new CertificateRequest("CN=PowerSharp Smoke", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        using X509Certificate2 certificate = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1));
        using var signed = new MemoryStream();
        plain.Position = 0;
        using (var loaded = Presentation.Load(plain))
        {
            Require(loaded.Slides[0].Shapes.FindByName("Chart") is [ChartFrame { Chart: { Type: ChartType.ClusteredColumn } read }] && read.Series.Count == series, "The chart did not come back.");
            loaded.Security.Signatures.Add(new SignatureRequest(certificate) { Comments = "Smoke" });
            loaded.Save(signed, DocumentFormat.Odp);
        }

        signed.Position = 0;
        using (var zip = new ZipArchive(signed, ZipArchiveMode.Read, leaveOpen: true))
        {
            using var reader = new StreamReader(zip.GetEntry(MacroFile)?.Open() ?? throw new InvalidOperationException("The macro library was lost."));
            Require(reader.ReadToEnd() == Module, "The macro library was changed.");
        }

        signed.Position = 0;
        using var result = Presentation.Load(signed);
        var policy = new X509ChainPolicy { TrustMode = X509ChainTrustMode.CustomRootTrust, RevocationMode = X509RevocationMode.NoCheck };
        policy.CustomTrustStore.Add(certificate);
        IReadOnlyList<DigitalSignature> signatures = result.Security.Signatures.Verify(new VerificationOptions { ChainPolicy = policy });
        Require(
            signatures is [{ Validity: SignatureValidity.Valid, CoversDocument: true, Comments: "Smoke" }],
            "The signature is not valid: " + string.Join("; ", signatures.SelectMany(static signature => signature.Problems)));
    }

    // The library cannot make macros, so the file gets them as another program would write them.
    private static void AddMacros(MemoryStream package)
    {
        using var zip = new ZipArchive(package, ZipArchiveMode.Update, leaveOpen: true);
        ZipArchiveEntry entry = zip.GetEntry("META-INF/manifest.xml")!;
        string manifest;
        using (var reader = new StreamReader(entry.Open()))
        {
            manifest = reader.ReadToEnd();
        }

        entry.Delete();
        const string Entry = "<manifest:file-entry manifest:full-path=\"{0}\" manifest:media-type=\"text/xml\"/>";
        string entries = string.Concat(new[] { "Basic/script-lc.xml", MacroFile }.Select(static path => Entry.Replace("{0}", path, StringComparison.Ordinal)));
        Add(zip, "META-INF/manifest.xml", manifest.Replace("</manifest:manifest>", entries + "</manifest:manifest>", StringComparison.Ordinal));
        Add(zip, "Basic/script-lc.xml", Libraries);
        Add(zip, MacroFile, Module);
    }

    private static void Add(ZipArchive zip, string name, string content)
    {
        using Stream stream = zip.CreateEntry(name).Open();
        stream.Write(Encoding.UTF8.GetBytes(content));
    }

    private static void Require(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException(message);
        }
    }
}
