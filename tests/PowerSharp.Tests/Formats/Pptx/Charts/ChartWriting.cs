// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml.Linq;
using PowerSharp.Charts;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Charts;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Formats.Pptx.Text;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.Repairs;

namespace PowerSharp.Tests.Formats.Pptx.Charts;

/// <summary>Writes a chart part from its model without a save.</summary>
internal static class ChartWriting
{
    private const string Mc = ChartDeck.Mc;

    /// <summary>Writes the part.</summary>
    public static string Write(Chart chart, string? workbook = null, Func<string, string?>? mapRelationship = null)
    {
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()));
        using var output = new MemoryStream();
        ChartPartWriter.Write(scope, PartName.Parse("/ppt/charts/chart1.xml"), output, chart, CanonicalNodeWriter.ImageHost.Instance, TextBodyWriter.CanonicalHyperlinkHost.Instance, workbook, mapRelationship);
        return Encoding.UTF8.GetString(output.ToArray());
    }

    /// <summary>Gets the text of the first element with a name, without the declarations of its namespaces.</summary>
    public static string Element(string xml, string name)
    {
        var root = XElement.Parse(xml, System.Xml.Linq.LoadOptions.PreserveWhitespace);
        return Plain(root.DescendantsAndSelf().First(element => element.Name.LocalName == name));
    }

    /// <summary>Gets the content of the part without the declarations of namespaces and without what the writer always adds to a chart space.</summary>
    public static string Plain(XElement element)
    {
        var text = new StringBuilder();
        Append(text, element);
        return text.ToString();
    }

    /// <summary>Wraps the content of a chart group in the parts around it that the writer always writes, for a chart that had none of them.</summary>
    public static string Space(string plotArea)
    {
        return "<c:chartSpace><c:date1904 val=\"0\"/><c:roundedCorners val=\"1\"/>"
            + "<c:chart><c:autoTitleDeleted val=\"1\"/><c:plotArea>" + plotArea + "</c:plotArea><c:plotVisOnly val=\"1\"/><c:dispBlanksAs val=\"zero\"/><c:showDLblsOverMax val=\"1\"/></c:chart></c:chartSpace>";
    }

    /// <summary>The style block.</summary>
    public static string Style(int number)
    {
        return "<mc:AlternateContent><mc:Choice Requires=\"c14\"><c14:style val=\"" + (number + 100) + "\"/></mc:Choice><mc:Fallback><c:style val=\"" + number + "\"/></mc:Fallback></mc:AlternateContent>";
    }

    private static void Append(StringBuilder text, XElement element)
    {
        string name = Prefix(element.Name.NamespaceName) + element.Name.LocalName;
        _ = text.Append('<').Append(name);
        foreach (XAttribute attribute in element.Attributes().Where(static attribute => !attribute.IsNamespaceDeclaration))
        {
            _ = text.Append(' ').Append(Prefix(attribute.Name.NamespaceName)).Append(attribute.Name.LocalName).Append("=\"").Append(attribute.Value).Append('"');
        }

        if (!element.Nodes().Any())
        {
            _ = text.Append("/>");
            return;
        }

        _ = text.Append('>');
        foreach (XNode node in element.Nodes())
        {
            _ = node is XElement child ? AppendChild(text, child) : text.Append(((XText)node).Value);
        }

        _ = text.Append("</").Append(name).Append('>');
    }

    private static StringBuilder AppendChild(StringBuilder text, XElement child)
    {
        Append(text, child);
        return text;
    }

    private static string Prefix(string namespaceUri)
    {
        return namespaceUri switch
        {
            "" => string.Empty,
            ChartDeck.C => "c:",
            ChartDeck.C14 => "c14:",
            ChartDeck.Cx => "cx:",
            ChartExNamespaces.C15 => "c15:",
            ChartExNamespaces.C16 => "c16:",
            ChartExNamespaces.C16R3 => "c16r3:",
            Mc => "mc:",
            RepairDeck.A => "a:",
            RepairDeck.R => "r:",
            _ => "x:",
        };
    }
}
