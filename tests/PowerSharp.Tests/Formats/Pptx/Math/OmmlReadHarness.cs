// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Xml;
using PowerSharp.Equations;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Mapping;
using PowerSharp.Formats.Pptx.Omml;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.RichText;
using PowerSharp.Testing.Diagnostics;

namespace PowerSharp.Tests.Formats.Pptx.Omml;

/// <summary>
/// Reads hand-written Office Math through <see cref="MathReader"/> for the tests of the structure and run readers (T19.02.02 to T19.02.04). The fragments use the
/// prefixes <c>m</c>, <c>a</c>, <c>a14</c>, <c>w</c> and <c>x</c>, which the wrapper declares.
/// </summary>
internal static class OmmlReadHarness
{
    public const string PartPath = "/ppt/slides/slide1.xml";
    public const string A = "http://schemas.openxmlformats.org/drawingml/2006/main";
    public const string A14 = "http://schemas.microsoft.com/office/drawing/2010/main";
    public const string M = "http://schemas.openxmlformats.org/officeDocument/2006/math";
    public const string MStrict = "http://purl.oclc.org/ooxml/officeDocument/math";
    public const string W = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
    public const string X = "urn:test:x";
    public const string Declarations = " xmlns:a14=\"" + A14 + "\" xmlns:m=\"" + M + "\" xmlns:a=\"" + A + "\" xmlns:w=\"" + W + "\" xmlns:x=\"" + X + "\"";

    /// <summary>Reads an <c>a14:m</c> element whose content is <paramref name="content"/>.</summary>
    public static InlineItem Read(string content, out RecordingDiagnosticsSink sink, string declarations = Declarations)
    {
        sink = new RecordingDiagnosticsSink();
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink));
        var context = new PptxReadContext(scope);
        string text = "<a14:m" + declarations + ">" + content + "</a14:m>";
        var payload = PreservedPayload.CreateXml(PreservedFormat.Ooxml, PreservedKind.Element, PreservedAnchor.BeforeChild(0), A14, "m", text, "a14");
        return MathReader.Read(context, payload, NewHost(), PartPath);
    }

    /// <summary>Reads an inline zone made of <paramref name="nodes"/>.</summary>
    public static MathZone ReadZone(string nodes, out RecordingDiagnosticsSink sink, string declarations = Declarations)
    {
        InlineItem item = Read("<m:oMath>" + nodes + "</m:oMath>", out sink, declarations);
        Assert.IsInstanceOfType<MathItem>(item, "The math was not read: " + string.Join(", ", sink.Codes));
        return (MathZone)((MathItem)item).Content;
    }

    /// <summary>Reads a zone that holds the single node <paramref name="node"/>, of type <typeparamref name="T"/>.</summary>
    public static T ReadNode<T>(string node, out RecordingDiagnosticsSink sink, string declarations = Declarations)
        where T : MathNode
    {
        MathZone zone = ReadZone(node, out sink, declarations);
        Assert.HasCount(1, zone.Nodes);
        Assert.IsInstanceOfType<T>(zone.Nodes[0]);
        return (T)zone.Nodes[0];
    }

    /// <summary>Reads a zone that holds the single node <paramref name="node"/>, of type <typeparamref name="T"/>, and checks that nothing was reported.</summary>
    public static T ReadNode<T>(string node)
        where T : MathNode
    {
        T read = ReadNode<T>(node, out RecordingDiagnosticsSink sink);
        sink.AssertNone();
        return read;
    }

    /// <summary>Runs a test on a reader positioned on the root element of a part made of the fragment, which declares the namespaces of the harness.</summary>
    public static void OnElement(string fragment, Action<MathReadState> test, out RecordingDiagnosticsSink sink)
    {
        sink = new RecordingDiagnosticsSink();
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink));
        var context = new PptxReadContext(scope, mceOptions: MathReader.WithMathNamespaces(PptxUnderstoodNamespaces.MceOptions));
        int nameEnd = fragment.IndexOfAny([' ', '/', '>']);
        string xml = fragment[..nameEnd] + Declarations + fragment[nameEnd..];
        using PptxPartReader reader = context.OpenStream(new MemoryStream(Encoding.UTF8.GetBytes(xml)), PartPath, ownsStream: true);
        while (reader.Read() && reader.NodeType != XmlNodeType.Element)
        {
        }

        test(new MathReadState(context, reader, NewHost()));
    }

    /// <summary>Gives the text of the single run of an argument.</summary>
    public static string TextOf(MathArgument argument)
    {
        Assert.HasCount(1, argument.Nodes, "The argument holds " + argument.Nodes.Count + " nodes.");
        Assert.IsInstanceOfType<MathRun>(argument.Nodes[0]);
        return ((MathRun)argument.Nodes[0]).Text;
    }

    /// <summary>A run of one character, as an <c>m:r</c> element.</summary>
    public static string Run(string text)
    {
        return "<m:r><m:t>" + text + "</m:t></m:r>";
    }

    /// <summary>An argument element holding a run.</summary>
    public static string Arg(string name, string text)
    {
        return "<m:" + name + ">" + Run(text) + "</m:" + name + ">";
    }

    private static RelationshipHyperlinkHost NewHost()
    {
        return new RelationshipHyperlinkHost(new RelationshipCollection(PartName.Parse(PartPath)));
    }
}
