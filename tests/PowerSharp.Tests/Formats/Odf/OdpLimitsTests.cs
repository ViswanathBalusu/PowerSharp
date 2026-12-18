// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Xml;
using PowerSharp.Formats;
using PowerSharp.Formats.Odf;
using PowerSharp.Formats.Odf.Flat;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Packaging.Xml;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;

namespace PowerSharp.Tests.Formats.Odf;

/// <summary>
/// Tests of <see cref="OdpLimits"/> and of the parse sites that enforce it (T23.23.01, FR-ODP-450, FR-ODP-451): the defaults are the literals of
/// FR-ODP-450, every limit has a breach fixture that raises <see cref="ResourceLimitExceededException"/> (PS0511) naming it, the sites that exist today
/// (inline subdocuments, base64 payloads) fail at the limit, and the ZIP and XML limits of chapter 06 apply to ODF parts. Observed values are chosen
/// by the test, and the configured values are the literals of the specification.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ODP-450")]
public sealed class OdpLimitsTests
{
    private const string OfficeUri = "urn:oasis:names:tc:opendocument:xmlns:office:1.0";
    private const string ChartMime = "application/vnd.oasis.opendocument.chart";
    private const string Presentation = "application/vnd.oasis.opendocument.presentation";

    private static readonly DiagnosticLocation s_location = new(PartName: "content.xml", Line: 12, Column: 3);

    private static void AssertBreach(CollectingDiagnosticsSink sink, ResourceLimitExceededException exception, string limit, long configured, long observed)
    {
        Assert.AreEqual("PS0511", exception.Code.Value);
        Assert.AreEqual(limit, exception.LimitId.Name);
        Assert.AreEqual(configured, exception.ConfiguredValue);
        Assert.AreEqual(observed, exception.ObservedValue);
        Assert.AreEqual(1, sink.Count);
        Assert.AreEqual("PS0511", sink.Diagnostics[0].Code.Value);
        Assert.AreEqual(12, exception.Location!.Line);
    }

    // Runs a check at the limit (passes) and one above it (fails naming the limit).
    private static void AssertGuard(Action<OdpLimits, DiagnosticsReporter, long> check, string limit, long configured)
    {
        var sink = new CollectingDiagnosticsSink();
        var reporter = new DiagnosticsReporter(sink);
        OdpLimits limits = OdpLimits.Default;

        check(limits, reporter, configured);
        Assert.AreEqual(0, sink.Count, "a value at the limit is allowed");

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() => check(limits, reporter, configured + 1));
        AssertBreach(sink, exception, limit, configured, configured + 1);
    }

    // ---- defaults

    [TestMethod]
    public void Defaults_AreTheValuesOfFrOdp450()
    {
        OdpLimits limits = new();

        Assert.AreEqual(4, limits.MaxSubdocumentDepth);
        Assert.AreEqual(64, limits.MaxStyleChainDepth);
        Assert.AreEqual(1_000, limits.MaxEquationsPerShape);
        Assert.AreEqual(100_000, limits.MaxEnhancedPathCommandsPerShape);
        Assert.AreEqual(1_000_000, limits.MaxSvgPathCommandsPerShape);
        Assert.AreEqual(10, limits.MaxListNestingDepth);
        Assert.AreEqual(100_000L, limits.MaxTimingNodesPerSlide);
        Assert.AreEqual(32, limits.MaxTimingDepth);
        Assert.AreEqual(1_073_741_824L, limits.MaxBase64PayloadBytes);
        Assert.AreEqual(1_000_000L, limits.MaxChartTableCells);
        limits.Validate();
    }

    [TestMethod]
    public void TimingNodes_IsTheLimitOfTheCatalog()
    {
        Assert.AreEqual(LimitIds.MaxTimingNodes, OdpLimits.TimingNodesId);
        Assert.AreEqual(ResourceLimits.Server.MaxTimingNodes, OdpLimits.Default.MaxTimingNodesPerSlide);
    }

    [TestMethod]
    public void From_TakesTheTimingLimitOfThePreset_AndKeepsTheOthers()
    {
        var untrusted = OdpLimits.From(ResourceLimits.Untrusted);
        var desktop = OdpLimits.From(ResourceLimits.TrustedDesktop);

        Assert.AreEqual(10_000L, untrusted.MaxTimingNodesPerSlide);
        Assert.AreEqual(1_000_000L, desktop.MaxTimingNodesPerSlide);
        Assert.AreEqual(OdpLimits.Default with { MaxTimingNodesPerSlide = 10_000 }, untrusted);
        Assert.AreEqual(OdpLimits.Default, OdpLimits.From(ResourceLimits.Server));
        Assert.ThrowsExactly<ArgumentNullException>(() => OdpLimits.From(null!));
    }

    [TestMethod]
    [DataRow(nameof(OdpLimits.MaxSubdocumentDepth))]
    [DataRow(nameof(OdpLimits.MaxStyleChainDepth))]
    [DataRow(nameof(OdpLimits.MaxEquationsPerShape))]
    [DataRow(nameof(OdpLimits.MaxEnhancedPathCommandsPerShape))]
    [DataRow(nameof(OdpLimits.MaxSvgPathCommandsPerShape))]
    [DataRow(nameof(OdpLimits.MaxListNestingDepth))]
    [DataRow(nameof(OdpLimits.MaxTimingNodesPerSlide))]
    [DataRow(nameof(OdpLimits.MaxTimingDepth))]
    [DataRow(nameof(OdpLimits.MaxBase64PayloadBytes))]
    [DataRow(nameof(OdpLimits.MaxChartTableCells))]
    public void Validate_RejectsALimitThatIsNotPositive(string name)
    {
        OdpLimits limits = name switch
        {
            nameof(OdpLimits.MaxSubdocumentDepth) => new() { MaxSubdocumentDepth = 0 },
            nameof(OdpLimits.MaxStyleChainDepth) => new() { MaxStyleChainDepth = 0 },
            nameof(OdpLimits.MaxEquationsPerShape) => new() { MaxEquationsPerShape = -1 },
            nameof(OdpLimits.MaxEnhancedPathCommandsPerShape) => new() { MaxEnhancedPathCommandsPerShape = 0 },
            nameof(OdpLimits.MaxSvgPathCommandsPerShape) => new() { MaxSvgPathCommandsPerShape = 0 },
            nameof(OdpLimits.MaxListNestingDepth) => new() { MaxListNestingDepth = 0 },
            nameof(OdpLimits.MaxTimingNodesPerSlide) => new() { MaxTimingNodesPerSlide = 0 },
            nameof(OdpLimits.MaxTimingDepth) => new() { MaxTimingDepth = 0 },
            nameof(OdpLimits.MaxBase64PayloadBytes) => new() { MaxBase64PayloadBytes = 0 },
            _ => new() { MaxChartTableCells = 0 },
        };

        ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(limits.Validate);

        Assert.AreEqual(name, exception.ParamName);
    }

    // ---- one breach fixture per limit

    [TestMethod]
    public void SubdocumentDepth_AboveFour_Fails()
    {
        AssertGuard((l, r, v) => l.RequireSubdocumentDepth(r, (int)v, s_location), "MaxSubdocumentDepth", 4);
    }

    [TestMethod]
    public void StyleChainDepth_Above64_Fails()
    {
        AssertGuard((l, r, v) => l.RequireStyleChainDepth(r, (int)v, s_location), "MaxStyleChainDepth", 64);
    }

    [TestMethod]
    public void EquationsPerShape_Above1000_Fail()
    {
        AssertGuard((l, r, v) => l.RequireEquations(r, v, s_location), "MaxEquationsPerShape", 1_000);
    }

    [TestMethod]
    public void EnhancedPathCommandsPerShape_Above100000_Fail()
    {
        AssertGuard((l, r, v) => l.RequireEnhancedPathCommands(r, v, s_location), "MaxEnhancedPathCommandsPerShape", 100_000);
    }

    [TestMethod]
    public void SvgPathCommandsPerShape_Above1000000_Fail()
    {
        AssertGuard((l, r, v) => l.RequireSvgPathCommands(r, v, s_location), "MaxSvgPathCommandsPerShape", 1_000_000);
    }

    [TestMethod]
    public void ListNestingDepth_Above10_Fails()
    {
        AssertGuard((l, r, v) => l.RequireListDepth(r, (int)v, s_location), "MaxListNestingDepth", 10);
    }

    [TestMethod]
    public void TimingNodesPerSlide_Above100000_Fail()
    {
        AssertGuard((l, r, v) => l.RequireTimingNodes(r, v, s_location), "MaxTimingNodes", 100_000);
    }

    [TestMethod]
    public void TimingNodesPerSlide_FollowsThePresetOfTheOperation()
    {
        var sink = new CollectingDiagnosticsSink();
        var reporter = new DiagnosticsReporter(sink);
        var limits = OdpLimits.From(ResourceLimits.Server with { MaxTimingNodes = 7 });

        limits.RequireTimingNodes(reporter, 7);
        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() => limits.RequireTimingNodes(reporter, 8, s_location));

        AssertBreach(sink, exception, "MaxTimingNodes", 7, 8);
    }

    [TestMethod]
    public void TimingDepth_Above32_Fails()
    {
        AssertGuard((l, r, v) => l.RequireTimingDepth(r, (int)v, s_location), "MaxTimingDepth", 32);
    }

    [TestMethod]
    public void ChartTableCells_Above1000000_Fail()
    {
        AssertGuard((l, r, v) => l.RequireChartTableCells(r, v, s_location), "MaxChartTableCells", 1_000_000);
    }

    [TestMethod]
    public void Base64PayloadBytes_Above1GiB_Fail()
    {
        AssertGuard((l, r, v) => l.RequireBase64Bytes(r, v, s_location), "MaxBase64PayloadBytes", 1_073_741_824L);
    }

    // ---- the parse sites that exist

    [TestMethod]
    public void GetBase64PayloadBound_IsTheSmallerOfTheOdpLimitAndTheEntryLimit()
    {
        OdpLimits limits = OdpLimits.Default;

        long server = limits.GetBase64PayloadBound(ResourceLimits.Server, out LimitId serverLimit);
        long untrusted = limits.GetBase64PayloadBound(ResourceLimits.Untrusted, out LimitId untrustedLimit);
        long equal = limits.GetBase64PayloadBound(ResourceLimits.Server with { MaxEntryUncompressedBytes = 1_073_741_824L }, out LimitId equalLimit);

        Assert.AreEqual(1_073_741_824L, server);
        Assert.AreEqual("MaxBase64PayloadBytes", serverLimit.Name);
        Assert.AreEqual(268_435_456L, untrusted);
        Assert.AreEqual("MaxEntryUncompressedBytes", untrustedLimit.Name);
        Assert.AreEqual(1_073_741_824L, equal);
        Assert.AreEqual("MaxEntryUncompressedBytes", equalLimit.Name);
    }

    [TestMethod]
    public void Base64Decode_PayloadAboveTheOdpLimit_FailsNamingIt()
    {
        byte[] data = new byte[3_000];
        new Random(5).NextBytes(data);
        var sink = new CollectingDiagnosticsSink();
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink));
        using var blobs = new BlobStore();
        using var source = new MemoryStream(Encoding.UTF8.GetBytes("<office:binary-data xmlns:office=\"" + OfficeUri + "\">" + Convert.ToBase64String(data) + "</office:binary-data>"));
        using XmlReader reader = SafeXml.CreateReader(source, SafeXmlReaderOptions.Default, scope);
        _ = reader.MoveToContent();
        OdpLimits limits = new() { MaxBase64PayloadBytes = 1_000 };

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() => Base64BlobDecoder.Decode(reader, blobs, scope, limits));

        Assert.AreEqual("PS0511", exception.Code.Value);
        Assert.AreEqual("MaxBase64PayloadBytes", exception.LimitId.Name);
        Assert.AreEqual(1_000L, exception.ConfiguredValue);
        Assert.IsGreaterThan(1_000L, exception.ObservedValue);
        Assert.AreEqual(0, blobs.Count);
    }

    private static string NestedFlat(int subdocuments)
    {
        // Every level wraps the next one in a draw:object of the body; the first body is the presentation's.
        string chart = "<office:body><office:chart/></office:body>";
        string current = chart;
        for (int i = 0; i < subdocuments; i++)
        {
            string document = "<office:document office:mimetype=\"" + ChartMime + "\" office:version=\"1.3\">" + current + "</office:document>";
            current = "<office:body><draw:object>" + document + "</draw:object></office:body>";
        }

        string host = current.Replace("<office:body>", "<office:body><office:presentation><draw:page><draw:frame>", StringComparison.Ordinal)
            .Replace("</office:body>", "</draw:frame></draw:page></office:presentation></office:body>", StringComparison.Ordinal);
        return "<office:document xmlns:office=\"" + OfficeUri + "\" xmlns:draw=\"urn:oasis:names:tc:opendocument:xmlns:drawing:1.0\" office:version=\"1.3\" office:mimetype=\"" + Presentation + "\">" + host + "</office:document>";
    }

    private static FlatOdfDocument ReadFlat(string xml, ResourceLimits limits, out CollectingDiagnosticsSink sink)
    {
        sink = new CollectingDiagnosticsSink();
        using var scope = new OperationScope(limits, new DiagnosticsReporter(sink));
        using var blobs = new BlobStore();
        using var source = new MemoryStream(Encoding.UTF8.GetBytes(xml));
        return FlatOdfReader.Read(source, blobs, scope);
    }

    [TestMethod]
    public void FlatSubdocuments_FourLevelsRead_FiveAreRefusedNamingTheOdpLimit()
    {
        // The catalog limit of embedded packages is raised out of the way, so that the limit of FR-ODP-450 decides.
        ResourceLimits limits = ResourceLimits.Server with { MaxEmbeddedPackageDepth = 20 };

        FlatOdfDocument four = ReadFlat(NestedFlat(4), limits, out _);
        Assert.IsNotNull(four.Content);

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() => ReadFlat(NestedFlat(5), limits, out _));

        Assert.AreEqual("PS0511", exception.Code.Value);
        Assert.AreEqual("MaxSubdocumentDepth", exception.LimitId.Name);
        Assert.AreEqual(4L, exception.ConfiguredValue);
        Assert.AreEqual(5L, exception.ObservedValue);
        Assert.IsNotNull(exception.Location);
    }

    // ---- FR-ODP-451: the limits of chapter 06 apply to ODF parts

    [TestMethod]
    [Requirement("FR-ODP-451")]
    public void Zip_MoreEntriesThanTheLimit_FailsWithPs0511()
    {
        var builder = new ZipBuilder();
        builder.Add("mimetype", Encoding.ASCII.GetBytes(Presentation));
        for (int i = 0; i < 5; i++)
        {
            builder.Add("Pictures/image" + i + ".png", [1, 2, 3]);
        }

        var sink = new CollectingDiagnosticsSink();
        using var scope = new OperationScope(ResourceLimits.Server with { MaxPackageEntries = 3 }, new DiagnosticsReporter(sink));
        using var source = new MemoryStream(builder.Build());

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() => OdfPackage.Open(source, scope));

        Assert.AreEqual("MaxPackageEntries", exception.LimitId.Name);
        Assert.AreEqual(DocumentFormat.Odp, OdfErrors.GetFormat(exception));
    }

    [TestMethod]
    [Requirement("FR-ODP-451")]
    public void Xml_ElementWithMoreAttributesThanTheLimit_FailsWithPs0511()
    {
        var sink = new CollectingDiagnosticsSink();
        using var scope = new OperationScope(ResourceLimits.Server with { MaxXmlAttributesPerElement = 2 }, new DiagnosticsReporter(sink));
        using var source = new MemoryStream(Encoding.UTF8.GetBytes("<a xmlns:office=\"" + OfficeUri + "\" office:x=\"1\" office:y=\"2\" office:z=\"3\"/>"));
        using XmlReader reader = OdfXmlReaderFactory.Create(source, scope, "content.xml");

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() => reader.Read());

        Assert.AreEqual("MaxXmlAttributesPerElement", exception.LimitId.Name);
    }

    [TestMethod]
    [Requirement("FR-ODP-451")]
    public void Xml_ElementsDeeperThanTheLimit_FailWithPs0511()
    {
        var sink = new CollectingDiagnosticsSink();
        using var scope = new OperationScope(ResourceLimits.Server with { MaxXmlDepth = 3 }, new DiagnosticsReporter(sink));
        using var source = new MemoryStream(Encoding.UTF8.GetBytes("<a><b><c><d/></c></b></a>"));
        using XmlReader reader = OdfXmlReaderFactory.Create(source, scope, "content.xml");

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() =>
        {
            while (reader.Read())
            {
            }
        });

        Assert.AreEqual("MaxXmlDepth", exception.LimitId.Name);
    }
}
