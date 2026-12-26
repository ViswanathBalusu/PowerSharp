// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using PowerSharp.Conformance.Pdf;
using PowerSharp.Conformance.Svg;
using PowerSharp.Conversion;
using PowerSharp.Imaging;
using PowerSharp.Imaging.Metafiles;
using PowerSharp.Import.Pdf;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Testing.Conformance;
using PowerSharp.Testing.Odf;

namespace PowerSharp.Conformance.Conversion;

/// <summary>The validator of each format that a conversion writes (TR-LOW-002): the schemas, qpdf, the decoders of the images, and checks of the structure that share no code with the writers.</summary>
internal static class OutputValidators
{
    private const int EmfHeader = 1;
    private const int EmfEnd = 14;

    private static readonly XNamespace s_flat = "http://schemas.microsoft.com/office/2006/xmlPackage";

    /// <summary>Checks an output.</summary>
    /// <param name="format">The format.</param>
    /// <param name="content">The bytes.</param>
    /// <param name="pages">The number of pages that the output has.</param>
    /// <returns>The faults; none for a valid output.</returns>
    public static IReadOnlyList<string> Validate(ExportFormat format, byte[] content, int pages)
    {
        return format switch
        {
            ExportFormat.Pptx or ExportFormat.Pptm or ExportFormat.Ppsx or ExportFormat.Ppsm or ExportFormat.Potx or ExportFormat.Potm => Package(content),
            ExportFormat.PptxFlatXml => Package(Unflatten(content)),
            ExportFormat.Ppt or ExportFormat.Pps or ExportFormat.Pot => PptRecords.Validate(content),
            ExportFormat.Odp or ExportFormat.Otp => [.. OdfSchemaValidation.Validate(content), .. OdfPackageValidator.Validate(content)],
            ExportFormat.Fodp => [.. OdfSchemaValidation.Validate(content), .. OdfPackageValidator.ValidateFlat(content)],
            ExportFormat.Pdf => PdfFile(content, pages),
            ExportFormat.Xps => XpsValidation.Validate(new MemoryStream(content, writable: false), XpsValidation.RequireSchemas(openXps: false)),
            ExportFormat.Tiff => Image(content, ImageFormat.Tiff, TiffPages(content), pages),
            ExportFormat.TiffPerSlide => Image(content, ImageFormat.Tiff, TiffPages(content), 1),
            ExportFormat.Gif or ExportFormat.GifPerSlide => Image(content, ImageFormat.Gif, 1, 1),
            ExportFormat.Png => Image(content, ImageFormat.Png, 1, 1),
            ExportFormat.Jpeg => Image(content, ImageFormat.Jpeg, 1, 1),
            ExportFormat.Bmp => Image(content, ImageFormat.Bmp, 1, 1),
            ExportFormat.Svg => SvgDtdValidationTests.Validate(content, SvgDtdValidationTests.ReadDtd()),
            ExportFormat.Emf => Emf(content),
            ExportFormat.Html or ExportFormat.Html5 => HtmlMarkup.Validate(Utf8(content)),
            ExportFormat.Xaml => Xaml(content),
            ExportFormat.Markdown or ExportFormat.Text => Text(content),
            _ => throw new ArgumentOutOfRangeException(nameof(format), format, "The format has no validator."),
        };
    }

    /// <summary>Makes the test inconclusive when the schemas that a format needs are not in the cache.</summary>
    /// <param name="format">The format.</param>
    public static void Require(ExportFormat format)
    {
        switch (format)
        {
            case ExportFormat.Odp or ExportFormat.Otp or ExportFormat.Fodp:
                OdfSchemaValidation.RequireSchemas();
                break;
            case ExportFormat.Xps:
                _ = XpsValidation.RequireSchemas(openXps: false);
                break;
            case ExportFormat.Svg:
                _ = SvgDtdValidationTests.ReadDtd();
                break;
            default:
                if (ExportFormats.GetKind(format) == ExportFormatKind.Document && format is not (ExportFormat.Ppt or ExportFormat.Pps or ExportFormat.Pot))
                {
                    _ = SchemaAssert.RequireSchemas();
                }

                break;
        }
    }

    internal static string[] Package(byte[] content)
    {
        return [.. PackageFindings(content).Select(static finding => finding.ToString())];
    }

    /// <summary>Gets the schema errors of a package, without those that the published schemas give for each valid file.</summary>
    /// <param name="content">The package.</param>
    /// <returns>The errors.</returns>
    internal static IEnumerable<SchemaFinding> PackageFindings(byte[] content)
    {
        return new SchemaValidator().Validate(new MemoryStream(content, writable: false)).Findings.Where(static finding => !IsMoniker(finding));
    }

    // The schema of [MS-PPTX] section 5.3 has a strict wildcard for the content of pc:sldMkLst, which the grammar of the sections 2.12.3.10 and later says to be pc:docMk and pc:sldMk, and declares
    // no element for them. So every comment has these two errors.
    private static bool IsMoniker(SchemaFinding finding)
    {
        return finding.RuleId == SchemaValidator.ExtensionRule
            && (finding.Path.EndsWith("/pc:sldMkLst[1]/pc:docMk[1]", StringComparison.Ordinal) || finding.Path.EndsWith("/pc:sldMkLst[1]/pc:sldMk[1]", StringComparison.Ordinal))
            && finding.Message.EndsWith("element is not declared.", StringComparison.Ordinal);
    }

    /// <summary>Makes the ZIP package of a flat one, with the readers of .NET.</summary>
    internal static byte[] Unflatten(byte[] flat)
    {
        var root = XElement.Load(new MemoryStream(flat, writable: false), System.Xml.Linq.LoadOptions.PreserveWhitespace);
        XNamespace types = "http://schemas.openxmlformats.org/package/2006/content-types";
        var overrides = new XElement(types + "Types");
        using var output = new MemoryStream();
        using (var zip = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (XElement part in root.Elements(s_flat + "part"))
            {
                string name = (string)part.Attribute(s_flat + "name")!;
                overrides.Add(new XElement(types + "Override", new XAttribute("PartName", name), new XAttribute("ContentType", (string)part.Attribute(s_flat + "contentType")!)));
                using Stream entry = zip.CreateEntry(name.TrimStart('/')).Open();
                if (part.Element(s_flat + "xmlData") is { } xml)
                {
                    new XDocument(xml.Elements().Single()).Save(entry, System.Xml.Linq.SaveOptions.DisableFormatting);
                }
                else
                {
                    entry.Write(Convert.FromBase64String(part.Element(s_flat + "binaryData")!.Value));
                }
            }

            using Stream list = zip.CreateEntry("[Content_Types].xml").Open();
            new XDocument(overrides).Save(list);
        }

        return output.ToArray();
    }

    private static List<string> PdfFile(byte[] content, int pages)
    {
        PdfSourceInfo info = StructuralCheckTests.Read(content, out IReadOnlyList<Diagnostic> faults);
        List<string> errors = [.. faults.Select(static fault => fault.Code + " " + fault.Message)];
        if (info.Repaired)
        {
            errors.Add("The file was repaired.");
        }

        if (info.PageCount != pages)
        {
            errors.Add(FormattableString.Invariant($"The file has {info.PageCount} pages."));
        }

        if (Qpdf.IsAvailable && Qpdf.Check(content) is { } error)
        {
            errors.Add(error);
        }

        return errors;
    }

    private static List<string> Image(byte[] content, ImageFormat format, int pages, int expected)
    {
        var errors = new List<string>();
        if (ImageSniffer.DetectFormat(content) != format)
        {
            errors.Add("The bytes are not those of " + format + ".");
        }

        if (pages != expected)
        {
            errors.Add(FormattableString.Invariant($"The image has {pages} pages."));
        }

        for (int page = 0; page < pages; page++)
        {
            using var image = RasterImage.Decode(content, new DecodeOptions { FrameIndex = page });
            if (image.Width < 2 || image.Height < 2)
            {
                errors.Add(FormattableString.Invariant($"The image is {image.Width} x {image.Height}."));
            }
        }

        return errors;
    }

    // The number of image file directories (TIFF 6.0 section 2).
    private static int TiffPages(byte[] content)
    {
        int count = 0;
        for (uint at = BinaryPrimitives.ReadUInt32LittleEndian(content.AsSpan(4)); at != 0; count++)
        {
            int entries = BinaryPrimitives.ReadUInt16LittleEndian(content.AsSpan((int)at));
            at = BinaryPrimitives.ReadUInt32LittleEndian(content.AsSpan((int)at + 2 + (entries * 12)));
        }

        return count;
    }

    // The records of [MS-EMF] section 2.3 one after the other, the counts of the header, and the interpreter without a complaint.
    private static List<string> Emf(byte[] content)
    {
        var errors = new List<string>();
        int records = 0;
        int last = 0;
        int at = 0;
        while (at + 8 <= content.Length)
        {
            last = BinaryPrimitives.ReadInt32LittleEndian(content.AsSpan(at));
            int size = BinaryPrimitives.ReadInt32LittleEndian(content.AsSpan(at + 4));
            if ((records == 0) != (last == EmfHeader) || size < 8 || size % 4 != 0 || size > content.Length - at)
            {
                errors.Add(FormattableString.Invariant($"Record {records} of type {last} and size {size} at {at} is wrong."));
                return errors;
            }

            records++;
            at += size;
        }

        if (last != EmfEnd || at != content.Length)
        {
            errors.Add("The last record is not EMR_EOF at the end of the file.");
        }

        if (BinaryPrimitives.ReadInt32LittleEndian(content.AsSpan(48)) != content.Length || BinaryPrimitives.ReadInt32LittleEndian(content.AsSpan(52)) != records)
        {
            errors.Add("The header has another size or number of records.");
        }

        var sink = new CollectingDiagnosticsSink();
        _ = MetafileInterpreter.Interpret(content, new MetafileOptions { Diagnostics = sink });
        errors.AddRange(sink.Diagnostics.Where(static diagnostic => diagnostic.Severity >= DiagnosticSeverity.Warning).Select(static diagnostic => diagnostic.Code + " " + diagnostic.Message));
        return errors;
    }

    private static List<string> Xaml(byte[] content)
    {
        try
        {
            using var reader = XmlReader.Create(new MemoryStream(content, writable: false), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
            var root = XElement.Load(reader);
            return root.Name == XName.Get("Canvas", "http://schemas.microsoft.com/winfx/2006/xaml/presentation") ? [] : ["The root is " + root.Name + "."];
        }
        catch (XmlException exception)
        {
            return [exception.Message];
        }
    }

    // UTF-8 without a byte order mark, with line feeds, and no control characters but those of FR-LOW-129.
    private static List<string> Text(byte[] content)
    {
        string text = Utf8(content);
        var errors = new List<string>();
        if (text.StartsWith('\uFEFF'))
        {
            errors.Add("The text has a byte order mark.");
        }

        if (text.Any(static c => char.IsControl(c) && c is not ('\n' or '\t' or '\f')))
        {
            errors.Add("The text has a control character.");
        }

        return errors;
    }

    private static string Utf8(byte[] content)
    {
        return new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true).GetString(content);
    }
}
