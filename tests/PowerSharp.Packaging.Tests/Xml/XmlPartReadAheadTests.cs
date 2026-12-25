// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using System.Xml;
using PowerSharp.Packaging.Opc;
using PowerSharp.Packaging.Xml;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;
using OpcPart = PowerSharp.Packaging.Opc.OpcPart;

namespace PowerSharp.Packaging.Tests.Xml;

/// <summary>Parts that other threads read before the load comes to them (T21.21.01): whatever the workers do, the load reads, reports, charges and fails as it does without them.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PPTX-034")]
public sealed class XmlPartReadAheadTests
{
    private const int PartCount = 60;

    private static byte[] Package(Func<int, string>? special = null)
    {
        var builder = new OpcBuilder();
        for (int i = 0; i < PartCount; i++)
        {
            StringBuilder xml = new StringBuilder("<?xml version=\"1.0\" encoding=\"UTF-8\"?><r xmlns=\"urn:r\" xmlns:p=\"urn:p").Append(i % 5).Append("\">");
            for (int k = 0; k < 40; k++)
            {
                xml.Append(string.Create(CultureInfo.InvariantCulture, $"<p:item{k % 9} a{i}=\"{k}\">text {i} {k}</p:item{k % 9}>"));
            }

            _ = builder.AddPart(string.Create(CultureInfo.InvariantCulture, $"/p/part{i}.xml"), "application/xml", special?.Invoke(i) ?? xml.Append("</r>").ToString());
        }

        return builder.Build();
    }

    // Reads the parts in their order, or those of an order of its own, and says what was read, reported and charged.
    private static string Read(byte[] file, int workers, IEnumerable<int>? order = null, ResourceLimits? limits = null)
    {
        var sink = new CollectingDiagnosticsSink();
        using var scope = new OperationScope(limits ?? ResourceLimits.Server, new DiagnosticsReporter(sink));
        using var input = new MemoryStream(file);
        using var package = OpcPackage.Open(input, PackageReadOptions.Default, scope);
        OpcPart[] parts = [.. Enumerable.Range(0, PartCount).Select(i => package.GetPart(PartName.Parse(string.Create(CultureInfo.InvariantCulture, $"/p/part{i}.xml")))!)];
        var resources = new SafeXmlReaderResources(new SharedNameTable());
        var trace = new StringBuilder();
        using (workers == 0 ? null : new XmlPartReadAhead(parts, resources, workers, scope, CancellationToken.None))
        {
            foreach (int i in order ?? Enumerable.Range(0, PartCount))
            {
                trace.Append('\n').Append(i).Append(": ");
                XmlReader? reader = null;
                Stream? stream = null;
                try
                {
                    reader = SafeXml.CreatePartReader(parts[i], parts[i].OpenRead, SafeXmlReaderOptions.Default, scope, parts[i].Name.Value, resources, parts[i].Length, isCheck: false, out stream);
                    while (reader.Read())
                    {
                        trace.Append(reader.NodeType).Append(' ').Append(reader.Name).Append(' ').Append(reader.NamespaceURI).Append(' ').Append(reader.Value).Append(' ')
                            .Append(reader.AttributeCount > 0 ? reader.GetAttribute(0) : null).Append(((IXmlLineInfo)reader).LinePosition).Append('|');
                    }
                }
                catch (Exception exception) when (exception is XmlException or PowerSharpException)
                {
                    trace.Append(exception.GetType().Name).Append(' ').Append(exception.Message);
                }
                finally
                {
                    reader?.Dispose();
                    stream?.Dispose();
                }
            }
        }

        trace.Append("\ncharged ").Append(scope.Budget.GetCharged(LimitIds.MaxTotalUncompressedBytes));
        foreach (Diagnostic diagnostic in sink.Diagnostics)
        {
            trace.Append('\n').Append(diagnostic.Code.Value).Append(' ').Append(diagnostic.Message).Append(' ').Append(diagnostic.Location);
        }

        return trace.ToString();
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(3)]
    [DataRow(200)]
    public void TheParts_ReadAsWithoutWorkers(int workers)
    {
        byte[] file = Package();

        Assert.AreEqual(Read(file, 0), Read(file, workers));
    }

    // A part that the load passes over is not charged, and one that it comes to late is read by the load.
    [TestMethod]
    [DataRow("skips")]
    [DataRow("backwards")]
    [DataRow("twice")]
    [DataRow("one")]
    public void AnotherOrder_ReadsAsWithoutWorkers(string order)
    {
        int[] parts = order switch
        {
            "skips" => [.. Enumerable.Range(0, PartCount).Where(static i => i % 7 == 3)],
            "backwards" => [.. Enumerable.Range(0, PartCount).Reverse()],
            "twice" => [.. Enumerable.Range(0, PartCount), .. Enumerable.Range(0, PartCount)],
            _ => [PartCount - 1],
        };
        byte[] file = Package();

        Assert.AreEqual(Read(file, 0, parts), Read(file, 3, parts));
    }

    // Whatever is wrong with a part is found by the load itself, in its order.
    [TestMethod]
    [DataRow("<r><open></r>")]
    [DataRow("<!DOCTYPE r><r/>")]
    [DataRow("<r>\u0001</r>")]
    [DataRow("<r><!-- a comment --><![CDATA[x]]>&#65;</r>")]
    [DataRow("")]
    [DataRow("no XML")]
    public void ADamagedPart_IsReportedAsWithoutWorkers(string xml)
    {
        byte[] file = Package(i => i % 11 == 4 ? xml : null!);

        Assert.AreEqual(Read(file, 0), Read(file, 3));
    }

    [TestMethod]
    public void TheLimits_HoldAsWithoutWorkers()
    {
        byte[] file = Package(static i => i == 20 ? "<r>" + new string('x', 20_000) + "</r>" : null!);

        foreach (ResourceLimits limits in new[]
        {
            ResourceLimits.Server with { MaxXmlPartBytes = 10_000 },
            ResourceLimits.Server with { MaxTotalUncompressedBytes = 60_000 },
        })
        {
            string expected = Read(file, 0, limits: limits);
            Assert.Contains(nameof(ResourceLimitExceededException), expected);
            Assert.AreEqual(expected, Read(file, 3, limits: limits));
        }
    }

    [TestMethod]
    public void ACancelledLoad_EndsTheWorkers()
    {
        using var cancellation = new CancellationTokenSource();
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()), cancellation: cancellation.Token);
        using var input = new MemoryStream(Package());
        using var package = OpcPackage.Open(input, PackageReadOptions.Default, scope);
        OpcPart[] parts = [.. package.Parts];
        var resources = new SafeXmlReaderResources(new SharedNameTable());
        using (new XmlPartReadAhead(parts, resources, 3, scope, cancellation.Token))
        {
            cancellation.Cancel();
        }

        Assert.IsNull(resources.ReadAhead);
    }

    [TestMethod]
    public void Constructor_WithoutAWorker_Throws()
    {
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()));

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new XmlPartReadAhead([], new SafeXmlReaderResources(), 0, scope, CancellationToken.None));
    }

    private sealed class SharedNameTable : XmlNameTable
    {
        private readonly NameTable _table = new();

        public override string Add(char[] array, int offset, int length)
        {
            lock (_table)
            {
                return _table.Add(array, offset, length);
            }
        }

        public override string Add(string array)
        {
            lock (_table)
            {
                return _table.Add(array);
            }
        }

        public override string? Get(char[] array, int offset, int length)
        {
            lock (_table)
            {
                return _table.Get(array, offset, length);
            }
        }

        public override string? Get(string array)
        {
            lock (_table)
            {
                return _table.Get(array);
            }
        }
    }
}
