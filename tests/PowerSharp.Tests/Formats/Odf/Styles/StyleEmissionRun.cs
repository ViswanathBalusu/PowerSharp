// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Xml;
using PowerSharp.Formats.Odf.Styles;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Odf.Styles;

/// <summary>An operation with a style index and a resolver over documents written by hand, for the tests of the style emitters (T23.03.03 to T23.03.05).</summary>
internal sealed class StyleEmissionRun : IDisposable
{
    public const string Namespaces =
        "xmlns:office=\"urn:oasis:names:tc:opendocument:xmlns:office:1.0\" "
        + "xmlns:style=\"urn:oasis:names:tc:opendocument:xmlns:style:1.0\" "
        + "xmlns:text=\"urn:oasis:names:tc:opendocument:xmlns:text:1.0\" "
        + "xmlns:draw=\"urn:oasis:names:tc:opendocument:xmlns:drawing:1.0\" "
        + "xmlns:presentation=\"urn:oasis:names:tc:opendocument:xmlns:presentation:1.0\" "
        + "xmlns:number=\"urn:oasis:names:tc:opendocument:xmlns:datastyle:1.0\" "
        + "xmlns:fo=\"urn:oasis:names:tc:opendocument:xmlns:xsl-fo-compatible:1.0\" "
        + "xmlns:svg=\"urn:oasis:names:tc:opendocument:xmlns:svg-compatible:1.0\" "
        + "xmlns:loext=\"urn:org:documentfoundation:names:experimental:office:xmlns:loext:1.0\"";

    public StyleEmissionRun(ResourceLimits? limits = null)
    {
        Sink = new CollectingDiagnosticsSink();
        Scope = new OperationScope(limits ?? ResourceLimits.Server, new DiagnosticsReporter(Sink));
        Index = new OdfStyleIndex(Scope);
        Resolver = new OdfStyleResolver(Index, Scope);
    }

    public CollectingDiagnosticsSink Sink { get; }

    public OperationScope Scope { get; }

    public OdfStyleIndex Index { get; }

    public OdfStyleResolver Resolver { get; }

    public string[] Codes => [.. Sink.Diagnostics.Select(static d => d.Code.Value)];

    public static void AssertItems(IEnumerable<string> actual, params string[] expected)
    {
        CollectionAssert.AreEqual(expected, actual.ToArray());
    }

    public void ReadStylesPart(string body)
    {
        Read("document-styles", body, "styles.xml", OdfStyleSource.Styles);
    }

    public void ReadContentPart(string body)
    {
        Read("document-content", body, "content.xml", OdfStyleSource.Content);
    }

    public void Dispose()
    {
        Scope.Dispose();
    }

    private void Read(string rootName, string body, string partName, OdfStyleSource source)
    {
        string xml = "<office:" + rootName + " " + Namespaces + " office:version=\"1.4\">" + body + "</office:" + rootName + ">";
        using XmlReader reader = OdfXmlReaderFactory.Create(new MemoryStream(new UTF8Encoding(false).GetBytes(xml)), Scope, partName);
        Index.ReadPart(reader, source);
    }
}
