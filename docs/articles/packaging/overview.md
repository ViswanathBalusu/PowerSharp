# Packaging overview

Status: draft · Task: [T06.15.01](../../backlog/E06-packaging.md) · Spec: [06 §3.2 to §3.3, §4.5 to §4.8, §4.21](../../spec/06-packaging.md) · Requirement: IR-PKG-002

An Office file is a package: a ZIP archive whose items are parts, linked to each other by relationships, with the content type of every part declared in one stream. PowerSharp reads and writes that container in two layers. The ZIP layer (`PowerSharp.Packaging.Zip`) reads archives and writes them deterministically. The Open Packaging Conventions layer (`PowerSharp.Packaging.Opc`) turns an archive into an `OpcPackage` of parts, content types and relationships, and writes such a package back.

This article covers the OPC layer as the code in `src/PowerSharp.Packaging` implements it: the model, how a package is opened, created, edited and saved, the save order, verbatim copy of unchanged parts, the write options, and the limits. It does not cover markup compatibility or compound files.

The code blocks of this article are one program. Each section continues from the previous one, and the first block holds every `using` directive. The program is compiled and run by `PackagingOverviewArticleTests` in `tests/PowerSharp.Packaging.Tests/Docs`, and its output is compared with the text shown under the last block.

## 1. The package model

An `OpcPackage` holds:

| Member | Meaning |
|---|---|
| `Parts` | The parts, in package order (the order of the central directory, with added parts last). Relationships parts are not among them. |
| `Relationships` | The package relationships, read from `/_rels/.rels`. |
| `ContentTypes` | The content types: the `Default` entries by extension and the `Override` entries by part name. |
| `GetPart(name)` | The part with that name, or `null`. |
| `Format` | The container the package was read from. `OpcPackage.Open` always sets `PackageFormat.Zip`. |
| `Conformance` | The conformance class, Transitional or Strict, detected on first use from the root element of the main part. |

An `OpcPart` holds its `Name`, its `ContentType`, its `Relationships`, its content (`OpenRead` and `OpenWrite`), and two flags: `IsModified`, which is true when the content, the content type, the name or the relationships changed, and `Length`, the declared size of the content when it is known.

### Part names

A `PartName` is a name such as `/ppt/slides/slide1.xml`. `PartName.Parse` checks the name and returns it in canonical form, and `PartName.TryParse` returns the first rule that a bad name breaks instead of throwing. The rules are these: the name starts with `/`, every segment is non-empty, the name does not end with `/`, no segment ends with a dot, and every character is an RFC 3986 character, a percent-encoded octet or a non-ASCII character. A name is at most 1,024 characters long.

Two names are the same part when they differ only in the case of ASCII letters. `ToZipItemName` gives the name of the item in the archive, without the leading slash. `GetRelationshipsPartName` gives the name of the relationships part of a part, and `PartName.PackageRelationships` is `/_rels/.rels`.

<!-- compile: packaging-overview-create -->
```csharp
using System;
using System.IO;
using System.IO.Compression;
using System.Text;
using PowerSharp.Packaging.Opc;
using PowerSharp.Packaging.Zip;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.IO;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;

const string OfficeDocument = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument";
const string PresentationType = "application/vnd.openxmlformats-officedocument.presentationml.presentation.main+xml";
const string PresentationXml = "<p:presentation xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\"/>";

var sink = new CollectingDiagnosticsSink();
using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink));

// A save takes the writing phase of its scope, so each save runs in an operation of its own.
void WriteArchive(OpcPackage target, Stream output, PackageWriteOptions options, PartName[]? partOrder)
{
    using var saving = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink));
    target.Save(output, options, partOrder, saving);
}

using var package = OpcPackage.Create();
package.Relationships.Add(OfficeDocument, "ppt/presentation.xml");
OpcPart presentation = package.AddPart(PartName.Parse("/ppt/presentation.xml"), PresentationType);
using (Stream content = presentation.OpenWrite())
{
    content.Write(Encoding.UTF8.GetBytes(PresentationXml));
}
```

`OpcPackage.Create` makes an empty package to fill. `AddPart` adds a part and its content type. `OpenWrite` returns a stream that replaces the content of the part; the bytes are committed when the stream is disposed. The first package relationship gets the identifier `rId1`, because no identifier was given.

## 2. Content types

A part's content type is its override if it has one, otherwise the default of its extension. `ContentTypeMap.GetContentType` returns the one that applies, or `null`. A part that has no content type when the package is opened gets one inferred from the first bytes of its content (the media sniffer), and the inferred type is recorded as an override.

When you add, rename or retype a part, the package records an override unless the default of the extension already gives the same text. When you save, `[Content_Types].xml` lists every part that is written, with its content type. You do not write that stream yourself.

## 3. Relationships

A `Relationship` is a record with an `Id`, a `Type` (a URI), a `Target`, a `TargetMode` (`Internal` or `External`), and, for an internal target that resolves, a `ResolvedTarget` part name and an optional `Fragment`. A relationship that you add without an identifier gets the next free one from `RelationshipCollection.NextId`.

Relationships of a part are stored in its relationships part, such as `/ppt/slides/_rels/slide1.xml.rels`, and read on the first access to `OpcPart.Relationships`. A damaged relationships part is reported and gives an empty collection, so that one damaged part does not make the package unusable. A relationships part of a relationships part is ignored.

Lookups are `GetById` and `GetByType`. `Remove` deletes a relationship and leaves the target part in place.

## 4. Opening a package

`OpcPackage.Open` takes a seekable stream that holds the whole archive, the `PackageReadOptions` and an `OperationScope`. The scope carries the limits, the diagnostics and the cancellation of the operation. Opening is cheap: the directory, the content types and the package relationships are read, and the content of the parts stays in the source until you ask for it. The source must stay open while the package is used, and the package does not dispose it.

Every read of the package runs in the scope that `Open` was given. When that scope ends, or the package is disposed, content and relationships that were not read yet cannot be read any more. The reads of different parts may run on several threads at once; edits may not.

`PackageReadOptions` has a `Recovery` mode (`ZipRecoveryMode.Off`, `OnFailure` or `Always`) that rebuilds the entry list from the local headers when the central directory is damaged, a `KnownRelationshipTypes` list, and a `Blobs` policy for content that you write.

The next block saves the package from section 1 to a stream and opens that stream again, then lists the parts and the relationships. The block after it checks part names, which section 1 describes, and reads a content type, which section 2 describes.

<!-- compile: packaging-overview-read -->
```csharp
using var archive = new MemoryStream();
WriteArchive(package, archive, new PackageWriteOptions(), null);
archive.Position = 0;

using var reopened = OpcPackage.Open(archive, PackageReadOptions.Default, scope);
foreach (OpcPart part in reopened.Parts)
{
    Console.WriteLine($"part {part.Name.Value} {part.ContentType}");
}

foreach (Relationship relationship in reopened.Relationships)
{
    Console.WriteLine($"rel {relationship.Id} {relationship.Target} {relationship.ResolvedTarget?.Value}");
}
```

<!-- compile: packaging-overview-names -->
```csharp
var slide = PartName.Parse("/ppt/slides/slide1.xml");
Console.WriteLine($"zip {slide.ToZipItemName()} ext {slide.Extension} rels {slide.GetRelationshipsPartName().Value}");
Console.WriteLine($"same {slide.Equals(PartName.Parse("/PPT/Slides/Slide1.XML"))}");
bool valid = PartName.TryParse("/ppt/../slides/slide1.xml", out _, out PartNameError error);
Console.WriteLine($"valid {valid} {error}");
Console.WriteLine($"type {reopened.ContentTypes.GetContentType(PartName.Parse("/ppt/presentation.xml"))}");
```

## 5. Creating and editing

`OpcPackage.Create()` makes an empty package. `AddPart`, `DeletePart` and `RenamePart` edit the parts, and keep the content types, the relationships parts and the targets that point to a renamed part consistent. `OpcPart.OpenWrite` replaces the content of a part with bytes held by the package's blob store, and unchanged parts stay backed by their source entries. `FindOrphanParts` lists the parts that cannot be reached from the package relationships by following internal relationships, in any number of steps.

Edits are not thread-safe.

## 6. Saving and the save order

`OpcPackage.Save(output, options, partOrder, scope)` writes a ZIP archive to a writable stream. The entries are written in this order:

1. `[Content_Types].xml`.
2. `_rels/.rels`, when the package has package relationships.
3. The parts of `partOrder`, in that order. Pass `null` or an empty list for package order. Each part is followed at once by its relationships part, when it has relationships.
4. The other parts, in package order, each followed by its relationships part when it has one.

A save takes the writing phase of the scope it is given, so one scope serves one save; the sample below gives each save its own. Folder entries are not written. A relationships part is written only for a part that has relationships, so a part whose relationships were all removed loses its relationships part. Relationships are written from the model, not copied from the source. The same package and options give the same bytes on every run.

The arguments are checked, and the relationships of every part are read, before the first byte is written. A bad argument therefore leaves the output untouched. A failure later in the save leaves an incomplete archive in the output. The output must be writable, and it must not be the stream the package reads from. `Save` never opens a path. To save to a file, use the atomic file writer, which writes a temporary file next to the target and replaces the target only when the archive is complete:

<!-- compile: packaging-overview-save-order -->
```csharp
PartName[] order = [PartName.Parse("/ppt/presentation.xml")];
using var ordered = new MemoryStream();
WriteArchive(package, ordered, new PackageWriteOptions(), order);
ordered.Position = 0;
using var zip = new ZipArchive(ordered, ZipArchiveMode.Read, leaveOpen: true);
foreach (ZipArchiveEntry entry in zip.Entries)
{
    Console.WriteLine($"entry {entry.FullName}");
}
```

<!-- compile: packaging-overview-atomic-save -->
```csharp
string path = Path.Combine(Path.GetTempPath(), "powersharp-overview.zip");
using var writing = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink));
AtomicFileWriter.Write(writing, path, stream => package.Save(stream, new PackageWriteOptions(), order, writing));
Console.WriteLine($"file {File.Exists(path)}");
File.Delete(path);
```

## 7. Read and write options

Opening a package takes `PackageReadOptions`, described in section 4. Saving takes `PackageWriteOptions`. Its members are these:

| Member | Default | Meaning |
|---|---|---|
| `CompressionLevel` | 6 | 0 stores entries; 1 to 9 are the zlib levels. Other values are rejected by `Validate`. |
| `Zip64` | `IfNecessary` | `Never` fails with PS0620 when the archive needs Zip64; `Always` writes Zip64 fields for every entry. |
| `WriteMode` | `Buffered` | `Buffered` writes each entry with its final sizes. `Streaming` writes entries as they are produced, with a data descriptor after the data. |
| `IncompressibleContent` | `Store` | Entries of formats that are already compressed are stored, not deflated again. `Compress` compresses every entry. |
| `EntryTimestamp` | 1980-01-01 00:00:00 | The modification time of every entry. The range is the MS-DOS range, 1980 to 2107. |
| `CopyUnchangedPartsVerbatim` | `true` | Copies unchanged parts with their compressed bytes (section 8). |
| `ForceRecompress` | `false` | Compresses every part again, and turns verbatim copy off. |
| `Conformance` | `Transitional` | Checked for a defined value. The save does not change its output for either value in this release. |

Each record is immutable, so you change a copy with a `with` expression. `Validate` throws an `ArgumentException` whose `ParamName` names the bad property. `ToZipWriteOptions` maps the ZIP members to the options of the ZIP writer, and `ShouldCopyUnchangedPartsVerbatim` tells you whether verbatim copy is on for these options.

<!-- compile: packaging-overview-write-options -->
```csharp
PackageWriteOptions options = new()
{
    CompressionLevel = 9,
    Zip64 = Zip64Mode.IfNecessary,
    WriteMode = ZipWriteMode.Buffered,
    IncompressibleContent = IncompressibleContentPolicy.Store,
    EntryTimestamp = new DateTime(2020, 6, 15, 10, 30, 0),
};
options.Validate();
PackageWriteOptions recompress = options with { ForceRecompress = true };
Console.WriteLine($"copy {options.ShouldCopyUnchangedPartsVerbatim} {recompress.ShouldCopyUnchangedPartsVerbatim}");

try
{
    (options with { CompressionLevel = 10 }).Validate();
}
catch (ArgumentException exception)
{
    Console.WriteLine($"invalid {exception.ParamName}");
}
```

## 8. Verbatim copy

A part is copied verbatim when all three of these hold: `CopyUnchangedPartsVerbatim` is on, `ForceRecompress` is off, and the part is still backed by its source entry with `IsModified` false. A copied entry keeps the compression method, the CRC-32 and both sizes of its source entry, so its compressed bytes are those of the source, whichever encoder wrote them. The CRC-32 of the source entry is checked once before it is trusted, and a mismatch fails the save.

Every other part is read and compressed again, and every relationships part is written from the model. The compression level and the incompressible-content policy do not apply to a copied entry. Copying is what makes saving an unchanged package cheap. Set `ForceRecompress` when you want every entry written by the current encoder.

<!-- compile: packaging-overview-verbatim -->
```csharp
OpcPart source = reopened.Parts[0];
Console.WriteLine($"modified {source.IsModified}");
using var copied = new MemoryStream();
WriteArchive(reopened, copied, new PackageWriteOptions(), null);
using var recompressed = new MemoryStream();
WriteArchive(reopened, recompressed, recompress, null);
```

## 9. Limits

Every read and write runs under the `ResourceLimits` of its `OperationScope`. A limit that is exceeded fails with `ResourceLimitExceededException` (PS0511). The defaults below are the values of `ResourceLimits.Server`, the default preset. The other presets are at least as large.

| Limit | Default | What it bounds |
|---|---|---|
| `MaxInputBytes` | 2 GiB | The size of the source archive. |
| `MaxPackageEntries` | 100,000 | The number of items in the archive. |
| `MaxEntryUncompressedBytes` | 2 GiB | The uncompressed size of one entry. |
| `MaxTotalUncompressedBytes` | 8 GiB | The uncompressed size of all entries together. |
| `MaxCompressionRatio` | 1,000 | The ratio of uncompressed to compressed size of an entry. |
| `MaxXmlPartBytes` | 512 MiB | The size of one XML part, such as a relationships part. |
| `MaxXmlDepth` | 256 | The nesting depth of XML. |
| `MaxRelationshipsPerPart` | 100,000 | The relationships of one relationships part. |

The 1,024-character limit on a part name is part of the name rules and is not configurable. A limit is changed with a `with` expression on a copy of the preset. The next sample opens the archive again with a limit of two entries, which the three-entry archive exceeds.

<!-- compile: packaging-overview-limits -->
```csharp
ResourceLimits tight = ResourceLimits.Server with { MaxPackageEntries = 2 };
using var tightScope = new OperationScope(tight, new DiagnosticsReporter(sink));
using var small = new MemoryStream(archive.ToArray());
try
{
    using var rejected = OpcPackage.Open(small, PackageReadOptions.Default, tightScope);
    Console.WriteLine("limit not reached");
}
catch (ResourceLimitExceededException)
{
    Console.WriteLine("limit reached");
}
```

## 10. Diagnostics and failures

Problems that the library repairs or skips are reported as diagnostics to the sink of the scope, and do not throw. Failures throw a `PowerSharp` exception that carries its diagnostic code. The codes that this layer raises include PS0511 (a limit was exceeded), PS0610 (the archive or a part cannot be read), PS0615 (the entry list was rebuilt from the local headers), PS0620 (the archive needs Zip64 and the mode is `Never`), and PS0635 and PS0636 (a relationships part was ignored or is damaged).

## 11. What this release does not cover

- `OpcPackage.Open` reads ZIP packages only. A flat OPC XML document is recognised by format detection but is not opened as a package.
- `PackageWriteOptions.Conformance` is validated and stored, but the save writes the same bytes for either conformance class.
- Package inspection without loading the document model is covered by `PackageInspector.Inspect`, not by this article; the `InspectPackage` sample in `samples/Packaging` shows it.

Output of the program, in order:

```text
part /ppt/presentation.xml application/vnd.openxmlformats-officedocument.presentationml.presentation.main+xml
rel rId1 ppt/presentation.xml /ppt/presentation.xml
zip ppt/slides/slide1.xml ext xml rels /ppt/slides/_rels/slide1.xml.rels
same True
valid False SegmentEndsWithDot
type application/vnd.openxmlformats-officedocument.presentationml.presentation.main+xml
entry [Content_Types].xml
entry _rels/.rels
entry ppt/presentation.xml
file True
copy True False
invalid CompressionLevel
modified False
limit reached
```
