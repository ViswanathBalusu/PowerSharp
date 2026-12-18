// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Packaging.Cfb;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing.Builders;

namespace PowerSharp.Tests.Spreadsheet.Package;

/// <summary>One sheet of a test workbook: its name and kind, and the visibility and relationship it is written with.</summary>
/// <param name="Name">The sheet name.</param>
/// <param name="Kind">The relationship type name: <c>worksheet</c>, <c>chartsheet</c>, <c>dialogsheet</c> or <c>xlMacrosheet</c>.</param>
/// <param name="State">The <c>state</c> attribute text, or <see langword="null"/> to omit it.</param>
/// <param name="WithRelationship">Whether the sheet has a relationship; without one the <c>r:id</c> is left out.</param>
internal sealed record TestSheet(string Name, string Kind = "worksheet", string? State = null, bool WithRelationship = true);

/// <summary>A part that a test workbook has besides its sheets, related to the workbook part.</summary>
/// <param name="Name">The part name relative to <c>/xl/</c>, for example <c>sharedStrings.xml</c>.</param>
/// <param name="ContentType">The content type of the part.</param>
/// <param name="RelationshipType">The relationship type name after the officeDocument prefix, for example <c>sharedStrings</c>.</param>
/// <param name="Data">The bytes of the part.</param>
internal sealed record TestWorkbookPart(string Name, string ContentType, string RelationshipType, byte[] Data);

/// <summary>An entry of the archive of a test workbook that nothing relates to the workbook part: a worksheet's relationships part or a table part.</summary>
/// <param name="Name">The name of the entry in the archive, for example <c>xl/tables/table1.xml</c>.</param>
/// <param name="ContentType">The content type of the part, or <see langword="null"/> for a part that the defaults of the package cover (<c>.rels</c>).</param>
/// <param name="Data">The bytes of the entry.</param>
internal sealed record TestPackageEntry(string Name, string? ContentType, byte[] Data);

/// <summary>
/// The workbook packages of the corpus of T16.19.03, built byte by byte with <see cref="ZipBuilder"/> and <see cref="CompoundFile"/> instead of kept
/// as binary files, so that every fixture is team-authored, reviewable as text and independent of any reader of PowerSharp (the expected values in
/// the tests are written out by hand). Each method makes the equivalent of one fixture of the task: <c>default-powerpoint.xlsx</c>,
/// <c>strict.xlsx</c>, <c>xlsm-with-vba.xlsm</c>, <c>xltx-template.xltx</c>, <c>xlsb-binary.xlsb</c>, <c>legacy-biff.bin</c>,
/// <c>ole-package-wrapper.bin</c>, <c>hidden-sheets.xlsx</c>, <c>chart-sheet.xlsx</c>, <c>defined-names-scoped.xlsx</c>, <c>iterate-on.xlsx</c>
/// and <c>too-many-cells.xlsx</c>.
/// </summary>
internal static class WorkbookTestPackages
{
    internal const string XlsxMain = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml";
    internal const string XltxMain = "application/vnd.openxmlformats-officedocument.spreadsheetml.template.main+xml";
    internal const string XlsmMain = "application/vnd.ms-excel.sheet.macroEnabled.main+xml";
    internal const string XltmMain = "application/vnd.ms-excel.template.macroEnabled.main+xml";
    internal const string XlsbMain = "application/vnd.ms-excel.sheet.binary.macroEnabled.main";

    private const string TransitionalMain = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private const string StrictMain = "http://purl.oclc.org/ooxml/spreadsheetml/main";
    private const string TransitionalRelationships = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string StrictRelationships = "http://purl.oclc.org/ooxml/officeDocument/relationships";
    private const string WorksheetContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml";

    private static readonly byte[] s_defaultSheet = Utf8("<worksheet xmlns=\"" + TransitionalMain + "\"><sheetData/></worksheet>");

    internal static byte[] Utf8(string text)
    {
        return new UTF8Encoding(false).GetBytes(text);
    }

    /// <summary>The sheets of <c>default-powerpoint.xlsx</c>: one worksheet named Sheet1.</summary>
    internal static IReadOnlyList<TestSheet> OneSheet { get; } = [new TestSheet("Sheet1")];

    /// <summary>Builds an OOXML workbook package.</summary>
    /// <param name="mainContentType">The content type of the workbook part.</param>
    /// <param name="sheets">The sheets in order; <see langword="null"/> for <see cref="OneSheet"/>.</param>
    /// <param name="strict">Whether the package is written in the Strict namespaces and relationship types.</param>
    /// <param name="workbookAttributes">Attributes of <c>workbookPr</c> as text, for example <c>date1904="1"</c>, or <see langword="null"/> for no element.</param>
    /// <param name="definedNames">The <c>definedName</c> elements as XML text, or <see langword="null"/> for no element.</param>
    /// <param name="calcPr">The attributes of <c>calcPr</c>, or <see langword="null"/> for no element.</param>
    /// <param name="extra">XML text that goes between <c>workbookPr</c> and <c>sheets</c>.</param>
    /// <param name="worksheetBytes">The bytes of every worksheet part.</param>
    /// <param name="withVba">Whether a VBA project part is added.</param>
    /// <returns>The package.</returns>
    internal static byte[] Package(
        string mainContentType = XlsxMain,
        IReadOnlyList<TestSheet>? sheets = null,
        bool strict = false,
        string? workbookAttributes = null,
        string? definedNames = null,
        string? calcPr = null,
        string extra = "",
        byte[]? worksheetBytes = null,
        bool withVba = false,
        IReadOnlyList<byte[]>? worksheetParts = null,
        IReadOnlyList<TestWorkbookPart>? extraParts = null,
        IReadOnlyList<TestPackageEntry>? extraEntries = null)
    {
        sheets ??= OneSheet;
        string main = strict ? StrictMain : TransitionalMain;
        string relationships = strict ? StrictRelationships : TransitionalRelationships;
        var workbook = new StringBuilder();
        workbook.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\n");
        workbook.Append("<workbook xmlns=\"").Append(main).Append("\" xmlns:r=\"").Append(relationships).Append("\">");
        workbook.Append("<fileVersion appName=\"xl\" lastEdited=\"7\"/>");
        if (workbookAttributes is not null)
        {
            workbook.Append("<workbookPr ").Append(workbookAttributes).Append("/>");
        }

        workbook.Append(extra);
        workbook.Append("<sheets>");
        var workbookRelationships = new StringBuilder();
        var overrides = new StringBuilder();
        var parts = new List<(string Name, byte[] Data)>();
        for (int i = 0; i < sheets.Count; i++)
        {
            TestSheet sheet = sheets[i];
            int number = i + 1;
            workbook.Append("<sheet name=\"").Append(sheet.Name).Append("\" sheetId=\"").Append(number).Append('"');
            if (sheet.State is not null)
            {
                workbook.Append(" state=\"").Append(sheet.State).Append('"');
            }

            if (sheet.WithRelationship)
            {
                workbook.Append(" r:id=\"rId").Append(number).Append('"');
                string folder = sheet.Kind == "worksheet" ? "worksheets" : sheet.Kind + "s";
                string target = "xl/" + folder + "/sheet" + number + ".xml";
                workbookRelationships.Append("<Relationship Id=\"rId").Append(number).Append("\" Type=\"").Append(RelationshipType(strict, sheet.Kind))
                    .Append("\" Target=\"").Append(folder).Append("/sheet").Append(number).Append(".xml\"/>");
                overrides.Append("<Override PartName=\"/").Append(target).Append("\" ContentType=\"").Append(WorksheetContentType).Append("\"/>");
                parts.Add((target, (worksheetParts is not null && i < worksheetParts.Count ? worksheetParts[i] : null) ?? worksheetBytes ?? s_defaultSheet));
            }

            workbook.Append("/>");
        }

        workbook.Append("</sheets>");
        if (definedNames is not null)
        {
            workbook.Append("<definedNames>").Append(definedNames).Append("</definedNames>");
        }

        if (calcPr is not null)
        {
            workbook.Append("<calcPr ").Append(calcPr).Append("/>");
        }

        workbook.Append("</workbook>");

        string packageRelationships = "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">"
            + "<Relationship Id=\"rId1\" Type=\"" + RelationshipType(strict, "officeDocument") + "\" Target=\"xl/workbook.xml\"/></Relationships>";
        string workbookPartRelationships = "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">"
            + workbookRelationships + "</Relationships>";
        if (withVba)
        {
            workbookPartRelationships = workbookPartRelationships.Replace(
                "</Relationships>",
                "<Relationship Id=\"rIdVba\" Type=\"http://schemas.microsoft.com/office/2006/relationships/vbaProject\" Target=\"vbaProject.bin\"/></Relationships>",
                StringComparison.Ordinal);
            overrides.Append("<Override PartName=\"/xl/vbaProject.bin\" ContentType=\"application/vnd.ms-office.vbaProject\"/>");
            parts.Add(("xl/vbaProject.bin", [0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1]));
        }

        if (extraParts is not null)
        {
            for (int i = 0; i < extraParts.Count; i++)
            {
                TestWorkbookPart extraPart = extraParts[i];
                workbookPartRelationships = workbookPartRelationships.Replace(
                    "</Relationships>",
                    "<Relationship Id=\"rIdX" + i + "\" Type=\"" + RelationshipType(strict, extraPart.RelationshipType) + "\" Target=\"" + extraPart.Name + "\"/></Relationships>",
                    StringComparison.Ordinal);
                overrides.Append("<Override PartName=\"/xl/").Append(extraPart.Name).Append("\" ContentType=\"").Append(extraPart.ContentType).Append("\"/>");
                parts.Add(("xl/" + extraPart.Name, extraPart.Data));
            }
        }

        if (extraEntries is not null)
        {
            foreach (TestPackageEntry entry in extraEntries)
            {
                if (entry.ContentType is not null)
                {
                    overrides.Append("<Override PartName=\"/").Append(entry.Name).Append("\" ContentType=\"").Append(entry.ContentType).Append("\"/>");
                }

                parts.Add((entry.Name, entry.Data));
            }
        }

        string contentTypes = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\n"
            + "<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\">"
            + "<Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/>"
            + "<Default Extension=\"xml\" ContentType=\"application/xml\"/>"
            + "<Default Extension=\"bin\" ContentType=\"application/octet-stream\"/>"
            + "<Override PartName=\"/xl/workbook.xml\" ContentType=\"" + mainContentType + "\"/>"
            + overrides + "</Types>";

        var zip = new ZipBuilder();
        zip.Add("[Content_Types].xml", Utf8(contentTypes));
        zip.Add("_rels/.rels", Utf8(packageRelationships));
        zip.Add("xl/workbook.xml", Utf8(workbook.ToString()));
        zip.Add("xl/_rels/workbook.xml.rels", Utf8(workbookPartRelationships));
        foreach ((string name, byte[] data) in parts)
        {
            zip.Add(name, data);
        }

        return zip.Build();
    }

    /// <summary>
    /// A package whose workbook part is the given XML text, with the one worksheet part that its relationships name; for a part that is damaged,
    /// has a wrong root element or says nothing.
    /// </summary>
    internal static byte[] PackageWithWorkbookXml(string workbookXml, string mainContentType = XlsxMain)
    {
        string contentTypes = "<?xml version=\"1.0\" encoding=\"UTF-8\"?>"
            + "<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\">"
            + "<Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/>"
            + "<Default Extension=\"xml\" ContentType=\"application/xml\"/>"
            + "<Override PartName=\"/xl/workbook.xml\" ContentType=\"" + mainContentType + "\"/></Types>";
        var zip = new ZipBuilder();
        zip.Add("[Content_Types].xml", Utf8(contentTypes));
        zip.Add("_rels/.rels", Utf8(
            "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"rId1\" Type=\""
            + RelationshipType(false, "officeDocument") + "\" Target=\"xl/workbook.xml\"/></Relationships>"));
        zip.Add("xl/workbook.xml", Utf8(workbookXml));
        return zip.Build();
    }

    /// <summary>A package with no <c>officeDocument</c> relationship.</summary>
    internal static byte[] PackageWithoutMainDocument()
    {
        var zip = new ZipBuilder();
        zip.Add("[Content_Types].xml", Utf8(
            "<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\">"
            + "<Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/>"
            + "<Default Extension=\"xml\" ContentType=\"application/xml\"/></Types>"));
        zip.Add("_rels/.rels", Utf8("<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"/>"));
        zip.Add("xl/workbook.xml", Utf8("<workbook xmlns=\"" + TransitionalMain + "\"/>"));
        return zip.Build();
    }

    /// <summary>The binary workbook <c>xlsb-binary.xlsb</c>: a package whose workbook part is <c>/xl/workbook.bin</c>.</summary>
    internal static byte[] BinaryWorkbook()
    {
        var zip = new ZipBuilder();
        zip.Add("[Content_Types].xml", Utf8(
            "<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\">"
            + "<Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/>"
            + "<Default Extension=\"bin\" ContentType=\"application/octet-stream\"/>"
            + "<Override PartName=\"/xl/workbook.bin\" ContentType=\"" + XlsbMain + "\"/></Types>"));
        zip.Add("_rels/.rels", Utf8(
            "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"rId1\" Type=\""
            + RelationshipType(false, "officeDocument") + "\" Target=\"xl/workbook.bin\"/></Relationships>"));
        zip.Add("xl/workbook.bin", [0x83, 0x01, 0x00]);
        return zip.Build();
    }

    /// <summary>A compound file with the given streams; the content of each is its name in UTF-8 unless a stream is given with bytes.</summary>
    internal static byte[] CompoundFileWith(params (string Name, byte[] Data)[] streams)
    {
        var file = CompoundFile.Create();
        foreach ((string name, byte[] data) in streams)
        {
            file.Root.AddStream(name).SetContent(data);
        }

        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()));
        using var output = new MemoryStream();
        file.Save(output, new CfbWriteOptions(), scope);
        return output.ToArray();
    }

    private static string RelationshipType(bool strict, string name)
    {
        string prefix = strict ? "http://purl.oclc.org/ooxml/officeDocument/relationships/" : "http://schemas.openxmlformats.org/officeDocument/2006/relationships/";
        return prefix + name;
    }
}
