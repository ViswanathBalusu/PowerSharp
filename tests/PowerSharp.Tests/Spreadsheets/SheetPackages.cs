// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Spreadsheet.Import;
using PowerSharp.Tests.Spreadsheet.Package;

namespace PowerSharp.Tests.Spreadsheets;

/// <summary>Workbooks for the tests of the workbook view, written as XML text (see <see cref="WorkbookTestPackages"/>).</summary>
internal static class SheetPackages
{
    internal const string Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    internal const string Relationships = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    internal const string StylesType = "application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml";
    internal const string StringsType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sharedStrings+xml";
    internal const string ThemeType = "application/vnd.openxmlformats-officedocument.theme+xml";

    /// <summary>A worksheet part with the given content.</summary>
    internal static byte[] Sheet(string content)
    {
        return WorkbookTestPackages.Utf8("<worksheet xmlns=\"" + Main + "\" xmlns:r=\"" + Relationships + "\">" + content + "</worksheet>");
    }

    /// <summary>A workbook with a worksheet named Data of the given content, as a file.</summary>
    internal static byte[] File(string content, string? definedNames = null)
    {
        return WorkbookTestPackages.Package(sheets: [new TestSheet("Data")], definedNames: definedNames, worksheetBytes: Sheet(content));
    }

    /// <summary>A shared-strings part with the given <c>si</c> elements.</summary>
    internal static TestWorkbookPart Strings(string items)
    {
        return new TestWorkbookPart("sharedStrings.xml", StringsType, "sharedStrings", WorkbookTestPackages.Utf8("<sst xmlns=\"" + Main + "\">" + items + "</sst>"));
    }

    /// <summary>A styles part with the given content.</summary>
    internal static TestWorkbookPart Styles(string content)
    {
        return new TestWorkbookPart("styles.xml", StylesType, "styles", WorkbookTestPackages.Utf8("<styleSheet xmlns=\"" + Main + "\">" + content + "</styleSheet>"));
    }

    /// <summary>A theme part whose slots have the given colors in the order of the part: dk1, lt1, dk2, lt2, accent1 to 6, hlink, folHlink.</summary>
    internal static TestWorkbookPart Theme(params string[] colors)
    {
        string[] slots = ["dk1", "lt1", "dk2", "lt2", "accent1", "accent2", "accent3", "accent4", "accent5", "accent6", "hlink", "folHlink"];
        string scheme = string.Concat(slots.Select((slot, i) => $"<a:{slot}><a:srgbClr val=\"{colors[i]}\"/></a:{slot}>"));
        const string Fill = "<a:solidFill><a:schemeClr val=\"phClr\"/></a:solidFill>";
        const string Line = "<a:ln w=\"6350\">" + Fill + "</a:ln>";
        const string Effect = "<a:effectStyle><a:effectLst/></a:effectStyle>";
        return new TestWorkbookPart("theme/theme1.xml", ThemeType, "theme", WorkbookTestPackages.Utf8(
            "<a:theme xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\" name=\"Test\"><a:themeElements><a:clrScheme name=\"Test\">" + scheme + "</a:clrScheme>"
            + "<a:fontScheme name=\"Test\"><a:majorFont><a:latin typeface=\"Test Major\"/><a:ea typeface=\"\"/><a:cs typeface=\"\"/></a:majorFont>"
            + "<a:minorFont><a:latin typeface=\"Test Minor\"/><a:ea typeface=\"\"/><a:cs typeface=\"\"/></a:minorFont></a:fontScheme>"
            + "<a:fmtScheme name=\"Test\"><a:fillStyleLst>" + Fill + Fill + Fill + "</a:fillStyleLst><a:lnStyleLst>" + Line + Line + Line + "</a:lnStyleLst>"
            + "<a:effectStyleLst>" + Effect + Effect + Effect + "</a:effectStyleLst><a:bgFillStyleLst>" + Fill + Fill + Fill + "</a:bgFillStyleLst></a:fmtScheme>"
            + "</a:themeElements></a:theme>"));
    }

    /// <summary>Opens a workbook with one worksheet.</summary>
    internal static Workbook Open(string sheet, WorkbookOpenOptions? options = null, string? workbookAttributes = null, string? definedNames = null, params TestWorkbookPart[] parts)
    {
        return Open(WorkbookTestPackages.Package(
            workbookAttributes: workbookAttributes, definedNames: definedNames, worksheetBytes: Sheet(sheet), extraParts: parts), options);
    }

    /// <summary>Opens a package.</summary>
    internal static Workbook Open(byte[] package, WorkbookOpenOptions? options = null)
    {
        using var stream = new MemoryStream(package, writable: false);
        return Workbook.Open(stream, options);
    }

    /// <summary>Options whose reports go to a list.</summary>
    internal static WorkbookOpenOptions Collect(out CollectingDiagnosticsSink sink)
    {
        sink = new CollectingDiagnosticsSink();
        return new WorkbookOpenOptions { Diagnostics = new DiagnosticsOptions { Sink = sink } };
    }

    /// <summary>The codes of a list, without repetitions, in order.</summary>
    internal static string Codes(CollectingDiagnosticsSink sink)
    {
        return string.Join(' ', sink.Diagnostics.Select(static d => d.Code.Value).Distinct().Order(StringComparer.Ordinal));
    }
}
