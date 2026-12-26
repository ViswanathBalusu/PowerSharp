// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml;
using PowerSharp.AgentInterface.Operations.Text;
using PowerSharp.Diagnostics;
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

namespace PowerSharp.AgentInterface.Operations.Equations;

/// <summary>The equation of <c>insertMath</c> and <c>setMath</c>, in one of four notations (spec 19 section 12.3, FR-MTH-402).</summary>
internal readonly record struct MathContentSource(string? Latex, string? MathML, string? UnicodeMath, string? Omml)
{
    private const string SourceName = "/omml.xml";

    private static readonly SearchValues<char> s_nameEnds = SearchValues.Create(" \t\r\n/>");

    // The prefixes that Office uses, so that a fragment copied without its declarations can be read.
    private static readonly (string Prefix, string Uri)[] s_prefixes =
    [
        ("m", MathReader.MathNamespace),
        ("a", "http://schemas.openxmlformats.org/drawingml/2006/main"),
        ("w", "http://schemas.openxmlformats.org/wordprocessingml/2006/main"),
    ];

    /// <summary>The member that has the equation.</summary>
    public string Pointer => Latex is not null ? "/latex" : MathML is not null ? "/mathml" : UnicodeMath is not null ? "/unicodeMath" : "/omml";

    /// <summary>Reads the equation, or reports why it cannot be read.</summary>
    public MathContent? Validate(ValidationContext context)
    {
        int given = (Latex is null ? 0 : 1) + (MathML is null ? 0 : 1) + (UnicodeMath is null ? 0 : 1) + (Omml is null ? 0 : 1);
        if (given != 1)
        {
            context.Report(
                PsaCodes.SchemaViolation, "/latex", "The operation needs exactly one of latex, mathml, unicodeMath and omml.", null, ["latex", "mathml", "unicodeMath", "omml"],
                TextOperationErrors.Say($"{given} members"), "Give the formula once; latex is the shortest form, without $ signs around it.");
            return null;
        }

        string pointer = Pointer;
        MathContent? content;
        try
        {
            content = Omml is { } omml ? ReadOmml(omml, context) : Read(out _);
        }
        catch (MathParseException exception)
        {
            MathOperationErrors.Parse(context, pointer, exception);
            return null;
        }

        if (content is not null && MathNodeCount.Of(content) == 0)
        {
            context.Report(PsaCodes.ValueOutOfRange, pointer, "The equation is empty.", null, ["at least one symbol"], "nothing", "Give a formula, or remove an equation with deleteMath.");
            return null;
        }

        return content;
    }

    /// <summary>Reads the equation that <see cref="Validate"/> accepted, with what its notation has and the model does not.</summary>
    public MathContent Read(out MathConversionReport? report)
    {
        report = null;
        return Latex is not null ? MathConverter.ParseLatex(Latex, display: false)
            : MathML is not null ? MathConverter.ParseMathMLWithReport(MathML, out report)
            : UnicodeMath is not null ? MathConverter.ParseUnicodeMath(UnicodeMath, display: false)
            : ReadOmml(Omml!, null)!;
    }

    /// <summary>Reports several equations where a line of text can hold one.</summary>
    public static bool CheckDisplay(ValidationContext context, MathContent content, bool display, string pointer)
    {
        if (display || content is not MathParagraph { Zones.Count: > 1 } several)
        {
            return true;
        }

        context.Report(
            PsaCodes.ValueOutOfRange, pointer, "The formula has several equations, which only display math holds.", null, ["one equation"],
            TextOperationErrors.Say($"{several.Zones.Count} equations"), "Insert it as display math into a text ref, or insert each equation by itself.");
        return false;
    }

    private static MathContent? ReadOmml(string omml, ValidationContext? context)
    {
        if (omml.Length > MathLimits.MaxMathMLLength)
        {
            MathOperationErrors.Limit(context!, "/omml", TextOperationErrors.Say($"The XML has {omml.Length} characters; the limit is {MathLimits.MaxMathMLLength}."));
            return null;
        }

        string xml = Declare(omml);
        if (context is not null && OmmlSchema.FindError(xml) is { } error)
        {
            MathOperationErrors.Omml(context, "/omml", error.Detail, error.Expected);
            return null;
        }

        var sink = new CollectingDiagnosticsSink();
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink));
        var reading = new PptxReadContext(scope, mceOptions: MathReader.WithMathNamespaces(PptxUnderstoodNamespaces.MceOptions));
        MathContent? content = null;
        string? failure = null;
        try
        {
            using PptxPartReader reader = reading.OpenStream(new MemoryStream(Encoding.UTF8.GetBytes("<a14:m xmlns:a14=\"" + MathItem.ElementNamespace + "\">" + xml + "</a14:m>")), SourceName, ownsStream: true);
            while (reader.Read() && reader.NodeType != XmlNodeType.Element)
            {
            }

            content = MathReader.ReadContent(reading, reader, new RelationshipHyperlinkHost(new RelationshipCollection(PartName.Parse(SourceName))), out _);
        }
        catch (Exception exception) when (exception is XmlException or PowerSharpException)
        {
            failure = exception.Message;
        }

        if (context is null)
        {
            return content;
        }

        Diagnostic? first = sink.Diagnostics.FirstOrDefault(static item => item.Severity >= DiagnosticSeverity.Warning);
        if (sink.Diagnostics.Any(static item => item.Code == DiagnosticDescriptors.MathNestingOrSizeLimitExceeded.Code))
        {
            MathOperationErrors.Limit(context, "/omml", "The equation is nested too deep or too large.");
            return null;
        }

        if (content is null || first is not null)
        {
            MathOperationErrors.Omml(context, "/omml", failure ?? (first is null ? "The equation cannot be read." : Say(first)), "values that the schema allows");
            return null;
        }

        return content;
    }

    private static string Say(Diagnostic diagnostic)
    {
        // The element is on the first line, behind the start tag that the reader needs around it, so only the path is of use.
        return diagnostic.Location is { XmlPath: { Length: > 0 } path } ? diagnostic.Message + " It is at " + path + "." : diagnostic.Message;
    }

    // Adds the declarations of the usual prefixes that the root does not have.
    private static string Declare(string omml)
    {
        string text = omml.Trim().TrimStart('\uFEFF');
        int end = text.StartsWith("<?xml", StringComparison.Ordinal) ? text.IndexOf("?>", StringComparison.Ordinal) : -1;
        if (end >= 0)
        {
            text = text[(end + 2)..].TrimStart();
        }

        int tag = text.IndexOf('>', StringComparison.Ordinal);
        int name = text.AsSpan().IndexOfAny(s_nameEnds);
        if (tag < 0 || name <= 1 || text[0] != '<')
        {
            return text;
        }

        var missing = new StringBuilder();
        foreach ((string prefix, string uri) in s_prefixes)
        {
            if (!text.AsSpan(0, tag).Contains("xmlns:" + prefix + "=", StringComparison.Ordinal))
            {
                _ = missing.Append(" xmlns:").Append(prefix).Append("=\"").Append(uri).Append('"');
            }
        }

        return text.Insert(name, missing.ToString());
    }
}
