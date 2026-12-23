// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Linq;
using System.Xml;
using System.Xml.Linq;
using PowerSharp.Charts;
using PowerSharp.Formats.Pptx.Preservation;

namespace PowerSharp.Formats.Pptx.Charts;

/// <summary>
/// Reads the number of the built-in chart style (SR-CHM-021): <c>c14:style</c> in a choice that requires <c>c14</c> comes before <c>c:style</c>. The block that holds nothing but the style is not kept, because the writer
/// always writes one.
/// </summary>
/// <param name="content">The context of the part.</param>
internal sealed class ChartStyleBlockReader(ChartReadContext content)
{
    private static readonly XmlReaderSettings s_settings = new() { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, ConformanceLevel = ConformanceLevel.Fragment };

    private (string Token, bool IsOffice2010, string Path)? _found;

    /// <summary>Reads a style element.</summary>
    /// <param name="chart">The chart.</param>
    /// <param name="name">The name, <c>style</c> or <c>c14:style</c>.</param>
    public void Read(Chart chart, string name)
    {
        bool isOffice2010 = name.StartsWith("c14:", StringComparison.Ordinal);
        string path = content.Reader.Path.ToString();
        if (content.ReadText(chart) is { } token && (_found is null || (isOffice2010 && !_found.Value.IsOffice2010)))
        {
            _found = (token, isOffice2010, path);
        }
    }

    /// <summary>Gives the chart its style, once the chart space was read.</summary>
    /// <param name="chart">The chart.</param>
    public void Complete(Chart chart)
    {
        foreach (PreservedPayload payload in chart.Preserved.Where(IsStyleBlock).ToArray())
        {
            _ = chart.Preserved.Remove(payload);
        }

        chart.HasOffice2010Style = _found is { IsOffice2010: true };
        if (_found is not { } found)
        {
            return;
        }

        if (ChartSimpleTypes.ParseInteger(found.Token) is >= int.MinValue and <= int.MaxValue and { } number && ChartStyle.TryFromFile((int)number, found.IsOffice2010, out ChartStyle style))
        {
            chart.Style = style;
            return;
        }

        chart.LoadStyleToken(found.Token);
        content.Report(ChartDiagnostics.StyleOutOfRange, found.Path);
    }

    private static bool IsStyleBlock(PreservedPayload payload)
    {
        if (payload is not { Kind: PreservedKind.AlternateContent, Text: { } text })
        {
            return false;
        }

        var names = new XmlNamespaceManager(new NameTable());
        foreach (PreservedNamespace declaration in payload.Namespaces)
        {
            if (declaration.Prefix is not ("xml" or "xmlns"))
            {
                names.AddNamespace(declaration.Prefix, declaration.NamespaceUri);
            }
        }

        using var reader = XmlReader.Create(new StringReader(text), s_settings, new XmlParserContext(null, names, null, XmlSpace.None));
        _ = reader.MoveToContent();
        var block = (XElement)XNode.ReadFrom(reader);
        return block.Elements().All(static branch => branch.Elements().All(static child =>
            child.Name.LocalName == "style" && !child.HasElements && child.Name.NamespaceName is ChartExNamespaces.C or ChartExNamespaces.C14));
    }
}
