// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using PowerSharp.Packaging.Cfb;
using PowerSharp.Packaging.Detection;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;

// Sample for FR-PKG-460 (T06.15.03): the format of an input is detected, a package is inspected without loading its document model, and
// the tree of a compound file is listed. With no argument it inspects two inputs that it builds in memory, so the transcript does not depend
// on the machine. With file arguments it reports each file under its name only (CI runs it on corpus files that way).
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

if (args.Length == 0)
{
    using MemoryStream deck = BuildPresentation();
    Report("deck.pptx", deck);

    using MemoryStream legacy = BuildLegacyPresentation();
    Report("legacy.ppt", legacy);
}
else
{
    foreach (string path in args)
    {
        using FileStream file = File.OpenRead(path);
        Report(Path.GetFileName(path), file);
    }
}

// Prints what the input is, what its package holds and, for a compound file, its tree. A failure is printed as its diagnostic code.
static void Report(string name, Stream input)
{
    try
    {
        DetectionResult detected = FormatDetector.Detect(input, name);
        Console.WriteLine($"{name}: format {detected.Format}, container {detected.Container}, confidence {detected.Confidence}, encrypted {detected.IsEncrypted}");

        PackageInfo info = PackageInspector.Inspect(input, new PackageInspectOptions { SourceName = name });
        Console.WriteLine($"  diagnostics {info.Diagnostics.Count}");
        if (info.Container == ContainerKind.Cfb)
        {
            PrintTree(input);
            return;
        }

        if (info.OpcFormat is { } opcFormat)
        {
            Console.WriteLine($"  package {opcFormat}, conformance {info.Conformance}, main part {info.MainPartContentType ?? "none"}");
            Console.WriteLine($"  zip64 {info.UsesZip64}, recovered {info.WasRecovered}, signatures {info.HasSignatures}, external relationships {info.ExternalRelationships.Count}");
        }

        foreach (PackagePartInfo part in info.Parts)
        {
            Console.WriteLine($"  part {part.Name} {part.ContentType ?? "-"} {part.Method} {part.UncompressedSize} bytes");
        }

        Console.WriteLine($"  uncompressed total {info.UncompressedBytes} bytes");
    }
    catch (PowerSharpException exception)
    {
        Console.WriteLine($"{name}: failed {exception.Code}");
    }
}

// Lists the storages and streams of the compound file in the input, by name within each storage.
static void PrintTree(Stream input)
{
    var sink = new CollectingDiagnosticsSink();
    using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink));
    input.Position = 0;
    using var file = CompoundFile.Open(input, scope);
    Console.WriteLine($"  compound file {file.Version}, tree:");
    WriteEntries(file.Root, "    ");
}

static void WriteEntries(CfbStorage storage, string indent)
{
    foreach (CfbEntry entry in storage.Entries.OrderBy(entry => entry.Name, StringComparer.Ordinal))
    {
        if (entry is CfbStorage child)
        {
            Console.WriteLine($"{indent}storage {child.Name}");
            WriteEntries(child, indent + "  ");
        }
        else if (entry is CfbStreamEntry stream)
        {
            Console.WriteLine($"{indent}stream {stream.Name} {stream.Length} bytes");
        }
    }
}

// A presentation package with one part and one package relationship, written with the default options.
static MemoryStream BuildPresentation()
{
    const string OfficeDocument = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument";
    const string PresentationType = "application/vnd.openxmlformats-officedocument.presentationml.presentation.main+xml";
    const string PresentationXml = "<p:presentation xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\"/>";

    var sink = new CollectingDiagnosticsSink();
    using var package = OpcPackage.Create();
    package.Relationships.Add(OfficeDocument, "ppt/presentation.xml");
    OpcPart presentation = package.AddPart(PartName.Parse("/ppt/presentation.xml"), PresentationType);
    using (Stream content = presentation.OpenWrite())
    {
        content.Write(Encoding.UTF8.GetBytes(PresentationXml));
    }

    var output = new MemoryStream();
    using (var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink)))
    {
        package.Save(output, new PackageWriteOptions(), null, scope);
    }

    output.Position = 0;
    return output;
}

// A PowerPoint 97 to 2003 presentation: the two streams that the classifier looks for, and a storage that holds a stream of its own.
static MemoryStream BuildLegacyPresentation()
{
    var sink = new CollectingDiagnosticsSink();
    using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink));
    using var file = CompoundFile.Create();
    file.Root.AddStream("PowerPoint Document").SetContent(new byte[] { 0x01, 0x02, 0x03, 0x04 });
    file.Root.AddStream("Current User").SetContent(new byte[] { 0x14, 0x00, 0x00, 0x00 });
    CfbStorage pictures = file.Root.AddStorage("Pictures");
    pictures.AddStream("Blip0001").SetContent(new byte[] { 0xFF, 0xD8, 0xFF });

    var output = new MemoryStream();
    file.Save(output, new CfbWriteOptions(), scope);
    output.Position = 0;
    return output;
}
