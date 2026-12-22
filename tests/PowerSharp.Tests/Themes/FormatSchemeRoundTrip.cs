// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Xml.Linq;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Themes;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Themes;

namespace PowerSharp.Tests.Themes;

/// <summary>Writes theme parts and reads them back, for the format scheme tests.</summary>
internal static class FormatSchemeRoundTrip
{
    public const string A = "http://schemas.openxmlformats.org/drawingml/2006/main";

    public static byte[] Write(Theme theme)
    {
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(DiagnosticsSinks.Null));
        using var stream = new MemoryStream();
        ThemePartWiring.WritePart(theme, stream, scope, "/ppt/theme/theme1.xml");
        return stream.ToArray();
    }

    public static Theme Read(byte[] xml)
    {
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(DiagnosticsSinks.Null));
        var context = new PptxReadContext(scope);
        using PptxPartReader reader = context.OpenStream(new MemoryStream(xml), "/ppt/theme/theme1.xml");
        return ThemePartReader.Read(context, reader)!;
    }

    /// <summary>Reads a theme whose four lists have the given entries.</summary>
    public static Theme Lists(string fills = "", string lines = "", string effects = "", string backgrounds = "")
    {
        string xml = "<a:theme xmlns:a=\"" + A + "\" name=\"t\"><a:themeElements><a:fmtScheme name=\"f\"><a:fillStyleLst>" + fills
            + "</a:fillStyleLst><a:lnStyleLst>" + lines + "</a:lnStyleLst><a:effectStyleLst>" + effects
            + "</a:effectStyleLst><a:bgFillStyleLst>" + backgrounds + "</a:bgFillStyleLst></a:fmtScheme></a:themeElements></a:theme>";
        return Read(Encoding.UTF8.GetBytes(xml));
    }

    public static List<XElement> Entries(byte[] theme, string list)
    {
        return [.. XDocument.Load(new MemoryStream(theme)).Descendants(XName.Get(list, A)).Single().Elements()];
    }
}
