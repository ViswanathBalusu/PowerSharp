// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO;
using System.Text;
using System.Xml.Linq;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Parts;
using PowerSharp.Formats.Pptx.Tables;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Tests.Formats.Pptx.Tables;

/// <summary>Reads and writes a table styles part through the slot of the mapper, with the delegates that the registration names.</summary>
internal static class TableStylesHarness
{
    public const string A = TableHarness.A;
    public const string Style = "{11111111-2222-3333-4444-555555555555}";

    /// <summary>A style with a background and regions that use every kind of content.</summary>
    public const string FullStyle =
        "<a:tblBg><a:fill><a:solidFill><a:schemeClr val=\"accent1\" /></a:solidFill></a:fill><a:effectRef idx=\"2\"><a:schemeClr val=\"accent2\" /></a:effectRef></a:tblBg>"
        + "<a:wholeTbl><a:tcTxStyle b=\"off\" i=\"def\"><a:fontRef idx=\"minor\"><a:prstClr val=\"black\" /></a:fontRef><a:schemeClr val=\"dk1\" /></a:tcTxStyle>"
        + "<a:tcStyle><a:tcBdr><a:left><a:ln w=\"12700\"><a:solidFill><a:schemeClr val=\"lt1\" /></a:solidFill></a:ln></a:left><a:insideH><a:lnRef idx=\"1\"><a:schemeClr val=\"accent3\" /></a:lnRef></a:insideH></a:tcBdr>"
        + "<a:fillRef idx=\"1\"><a:schemeClr val=\"accent1\" /></a:fillRef></a:tcStyle></a:wholeTbl>"
        + "<a:firstRow><a:tcTxStyle b=\"on\"><a:font><a:latin typeface=\"Aptos\" charset=\"-122\" /><a:ea typeface=\"\" /><a:cs typeface=\"\" /></a:font></a:tcTxStyle>"
        + "<a:tcStyle><a:tcBdr /><a:fill><a:noFill /></a:fill><a:cell3D prstMaterial=\"metal\"><a:bevel w=\"100\" h=\"200\" /></a:cell3D></a:tcStyle></a:firstRow>";

    public static readonly PptxTableStylesHandler Handler = new(owner: 13, TableStylesPartReader.Read, TableStylesPartWriter.Write);

    public static string Part(string content, string attributes = " def=\"{5C22544A-7EE6-4342-B048-85BDC9FD1C3A}\"")
    {
        return "<a:tblStyleLst xmlns:a=\"" + A + "\"" + attributes + ">" + content + "</a:tblStyleLst>";
    }

    public static string StyleXml(string content, string name = "Custom", string id = Style)
    {
        return "<a:tblStyle styleId=\"" + id + "\" styleName=\"" + name + "\">" + content + "</a:tblStyle>";
    }

    public static Presentation Read(string xml)
    {
        Presentation presentation = Agent.Refs.RefFixtures.NewPresentation();
        var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()));
        var context = new PptxReadContext(scope, conformance: ConformanceClass.Transitional);
        using PptxPartReader reader = context.OpenStream(new MemoryStream(Encoding.UTF8.GetBytes(xml)), "/ppt/tableStyles.xml", ownsStream: true);
        _ = reader.MoveToContent();
        Handler.Read!(context, reader, presentation);
        return presentation;
    }

    public static XElement Write(Presentation presentation)
    {
        using var output = new MemoryStream();
        var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()));
        TableStylesPartMapper.Write(presentation, output, scope, "/ppt/tableStyles.xml", Handler);
        output.Position = 0;
        return XElement.Load(output);
    }

    public static void AssertSame(string expected, XElement actual)
    {
        TableHarness.AssertXml(XElement.Parse(expected), actual, "table styles");
    }
}
