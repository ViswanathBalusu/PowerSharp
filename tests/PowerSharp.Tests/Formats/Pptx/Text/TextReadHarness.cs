// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Xml;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing.Diagnostics;

namespace PowerSharp.Tests.Formats.Pptx.Text;

/// <summary>
/// A part <c>&lt;a:txBody&gt;CONTENT&lt;/a:txBody&gt;</c> with a reader positioned on the first element child of the root, a recorder for the preserved content and a
/// diagnostics sink, for the tests of the readers of the text properties. The documents are written by hand.
/// </summary>
internal sealed class TextReadHarness : IDisposable
{
    public const string PartName = "/ppt/slides/slide1.xml";
    public const string A = "http://schemas.openxmlformats.org/drawingml/2006/main";
    public const string AStrict = "http://purl.oclc.org/ooxml/drawingml/main";
    public const string R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    public const string X = "urn:test:x";

    private readonly OperationScope _scope;

    public TextReadHarness(string content, ConformanceClass conformance = ConformanceClass.Transitional, ResourceLimits? limits = null)
    {
        Sink = new RecordingDiagnosticsSink();
        _scope = new OperationScope(limits ?? ResourceLimits.Server, new DiagnosticsReporter(Sink));
        Context = new PptxReadContext(_scope, conformance: conformance);
        string ns = conformance == ConformanceClass.Strict ? AStrict : A;
        string xml = "<a:txBody xmlns:a=\"" + ns + "\" xmlns:r=\"" + R + "\" xmlns:x=\"" + X + "\">" + content + "</a:txBody>";
        Reader = Context.OpenStream(new MemoryStream(Encoding.UTF8.GetBytes(xml)), PartName, ownsStream: true);
        Root = new PowerSharp.RichText.TextBodyProperties();
        Recorder = new PreservedXmlRecorder(Reader, Root, _scope);
        _ = Reader.Read();
        do
        {
            _ = Reader.Read();
        }
        while (Reader.NodeType != XmlNodeType.Element && !Reader.EOF);
    }

    public RecordingDiagnosticsSink Sink { get; }

    public PptxReadContext Context { get; }

    public PptxPartReader Reader { get; }

    public PreservedXmlRecorder Recorder { get; }

    /// <summary>Gets the node that the recorder started with, which stands for the part's root.</summary>
    public PowerSharp.RichText.TextBodyProperties Root { get; }

    /// <summary>Gets where the reader is, as node type and local name.</summary>
    public string Position()
    {
        return Reader.NodeType + ":" + Reader.LocalName;
    }

    /// <summary>Reads the rest of the part and completes the recorder, which gives the held attributes to the model.</summary>
    public void Finish()
    {
        while (Reader.Read())
        {
        }

        Recorder.Complete();
    }

    public void Dispose()
    {
        Reader.Dispose();
        _scope.Dispose();
    }

    /// <summary>Describes a payload as kind, name and anchor, for comparisons.</summary>
    public static string Describe(PreservedPayload payload)
    {
        string name = payload.Prefix is null || payload.Prefix.Length == 0 ? payload.LocalName : payload.Prefix + ":" + payload.LocalName;
        return payload.Kind + " " + name + " " + payload.Anchor;
    }

    /// <summary>Describes every payload of a node.</summary>
    public static string[] Describe(IEnumerable<PreservedPayload> payloads)
    {
        return [.. payloads.Select(Describe)];
    }
}
