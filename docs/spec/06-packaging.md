# 06. Packaging: OPC, ZIP, CFB, markup compatibility

Status: Draft 0.1 · Area code: PKG · Epic: [E06](../backlog/E06-packaging.md) · Depends on: [01](01-architecture.md), [04](04-core-primitives.md), [05](05-diagnostics-limits-resources.md)

## 1. Scope

The container and XML infrastructure under every document format, in `PowerSharp.Packaging` (layer L1).

In scope:

- **ZIP container:** reading on `ZipArchive` behind a central-directory pre-scan (Zip64, data descriptors, CRC verification, size and ratio monitoring, overlap and traversal defences, recovery of damaged archives) and a deterministic ZIP writer (Zip64 modes, compression levels, buffered and streaming modes, verbatim copy of compressed entries).
- **Open Packaging Conventions:** part names, the content-types stream, package and part relationships, relative references, the package model with editing operations and the save order, the core-properties part codec, the thumbnail part, the digital-signature origin structure, interleaved parts and the growth hint.
- **Markup compatibility and extensibility** (ECMA-376 Part 3): `Ignorable`, `ProcessContent`, `MustUnderstand`, `PreserveElements`, `PreserveAttributes`, `AlternateContent`, the understood-namespace table, integration with the preservation framework, and MCE-aware writing.
- **Strict and Transitional:** conformance detection and the namespace and relationship-type mapping between the two conformance classes.
- **Compound File Binary** ([MS-CFB]): reading and deterministic writing of version 3 and 4 files.
- **Flat OPC:** the single-XML package format (`pkg:package`).
- **Format detection:** sniffing rules for every format in spec 00 §5, recognition of non-presentation formats, and media signature sniffing.
- **Safe XML reader and writer factories** used by every XML-based format.
- **Package inspection** without loading the document model.
- **Write options** for ZIP64 and compression, and the AI surface of packaging.

Out of scope:

- The meaning of PresentationML parts, their relationship types and the PPTX part order ([21](21-pptx-io.md)); ODF manifests and ODF package encryption ([23](23-odp-io.md), [32](32-security.md)); OOXML encryption inside CFB and digital signing and verification ([32](32-security.md)); PPT binary records ([22](22-ppt-binary-io.md)); OLE object streams ([15](15-media-ole-ink-zoom.md)); VBA storage ([33](33-vba.md)); property-set streams ([MS-OLEPS], [22](22-ppt-binary-io.md)); extended and custom properties parts ([07](07-document-model.md)).
- Limits and diagnostics infrastructure ([05](05-diagnostics-limits-resources.md)); value codecs ([04](04-core-primitives.md)).
- Document inspection, sanitization and removal of external links or hidden data: chapter 40.

## 2. Normative references

The newest published edition is normative ([ADR-0008](adr/0008-latest-standards-policy.md)); older editions are supported for reading. Where a clause number is uncertain across editions, the topic is cited.

| Reference | Used for |
|---|---|
| PKWARE .ZIP File Format Specification (APPNOTE.TXT) 6.3.10 (2022): §4.3.6 overall format, §4.3.7 local file header, §4.3.9 data descriptor, §4.3.12 central directory header, §4.3.14 Zip64 end of central directory record, §4.3.15 Zip64 end of central directory locator, §4.3.16 end of central directory record, §4.4 field definitions (§4.4.4 general purpose flags, §4.4.5 compression method, §4.4.6 date and time), §4.5 extensible data fields (§4.5.3 Zip64 extended information), Info-ZIP Unicode Path extra field (0x7075), Appendix D (language encoding) | ZIP reading and writing |
| RFC 1951 (DEFLATE) | Compression method 8 |
| ECMA-376-2:2021 (5th edition; ISO/IEC 29500-2:2021), Open Packaging Conventions: abstract package model (part names, part name equivalence, content types, relationships, relative references), physical package model and ZIP mapping, interleaving, growth hint, core properties, thumbnails, digital signature structure | OPC |
| ECMA-376-3:2015 (5th edition; ISO/IEC 29500-3:2015), Markup Compatibility and Extensibility | MCE |
| ECMA-376-1:2016 (5th edition), Part 1 schemas (Transitional and Strict namespaces); ECMA-376-4:2016 (5th edition), Transitional migration features | Namespace tables, Transitional-only content |
| ECMA-376-1:2006 and ECMA-376-2:2006 (1st edition) | Reading 1st-edition packages |
| [MS-OI29500] (latest revision) | Office behaviour for OPC and MCE where it differs from the standard |
| [MS-PPTX], [MS-ODRAWXML], [MS-OE376] (latest revisions) | Office extension namespaces for the understood-namespace table; Office behaviour for 1st-edition files |
| [MS-CFB] (latest revision): §2.1 sector numbers and types, §2.2 header, §2.3 FAT sectors, §2.4 mini FAT sectors, §2.5 DIFAT sectors, §2.6 directory sectors (§2.6.1 directory entry, §2.6.2 root entry, §2.6.3 other entries, §2.6.4 red-black tree), §2.7 user-defined data sectors, §2.8 range lock sector, §2.9 size limits | Compound files |
| [MS-PPT] (latest revision), CurrentUserAtom | Detection of PPT files and RC4 CryptoAPI encryption |
| [MS-OFFCRYPTO] (latest revision), EncryptionInfo stream | Detection of encrypted OOXML packages |
| OASIS ODF 1.3 (2021) Part 2 (packages): mimetype file, manifest | Detection of ODF packages; ZIP constraints for ODF |
| W3C XML 1.0 Fifth Edition (2008), §2.2 characters, Appendix F (encoding detection); Namespaces in XML 1.0 Third Edition (2009) | Safe XML reading and writing |
| RFC 3986 (URI), RFC 3987 (IRI) | Part names and relative references |
| RFC 9110 (2022), §8.3.1 media type | Content-type syntax |
| Unicode 17.0, simple case mapping (UnicodeData.txt) | CFB name comparison |
| Microsoft Office flat OPC format (namespace `http://schemas.microsoft.com/office/2006/xmlPackage`) | Flat OPC; no standard defines it, so behaviour is derived from files that PowerPoint saves as "PowerPoint XML Presentation" |

## 3. Concepts and model

### 3.1 Layers

```
PowerSharp.Packaging
  Zip         ZipDirectory (pre-scan), ZipEntryInfo, ZipReader (ZipArchive-based), DeterministicZipWriter, ZipRecovery
  Opc         PartName, ContentType, ContentTypeMap, Relationship, RelationshipCollection, OpcPackage, OpcPart,
              CorePropertiesCodec, PackageSignatureInfo, PackageInspector
  Mce         MceXmlReader, MceOptions, UnderstoodNamespaces, AlternateContentRecord, IMcePreservationSink, MceWriter
  Namespaces  OoxmlNamespaces (Strict and Transitional tables), ConformanceDetector, NamespaceNormalizingReader
  Cfb         CompoundFile, CfbStorage, CfbStreamEntry, CfbWriter
  FlatOpc     FlatOpcReader, FlatOpcWriter
  Detection   FormatDetector, DetectionResult, DetectedFormat, MediaSniffer
  Xml         SafeXml (reader and writer factories), LimitedXmlReader, InvalidCharacterRecovery
```

Every operation in this chapter runs inside an `OperationScope` ([05](05-diagnostics-limits-resources.md)): diagnostics, limits, cancellation checkpoints and progress come from it.

### 3.2 ZIP

`ZipArchive` (System.IO.Compression) reads archives and decompresses entries. PowerSharp adds a pre-scan of the end-of-central-directory records and the central directory, used to validate the archive before `ZipArchive` sees it, to enforce limits, to detect overlapping entries, to find raw compressed data for verbatim copy, and to recover damaged archives. PowerSharp writes archives with its own `DeterministicZipWriter`, compressing with the runtime's Deflate encoder, because `ZipArchive` records the host platform in the "version made by" field, offers no way to force or forbid Zip64, cannot take explicit zlib levels, and cannot copy compressed data verbatim (open question 1).

```csharp
namespace PowerSharp.Packaging.Zip;

public sealed class ZipDirectory
{
    public static ZipDirectory Scan(Stream seekableSource, ZipReadOptions options, OperationScope scope);
    public IReadOnlyList<ZipEntryInfo> Entries { get; }      // central-directory order
    public bool UsesZip64 { get; }
    public bool WasRecovered { get; }
    public long CentralDirectoryOffset { get; }
}
public sealed record ZipEntryInfo(
    int Index, string Name, bool NameIsUtf8, ushort Method, ushort Flags, uint Crc32,
    long CompressedSize, long UncompressedSize, long LocalHeaderOffset, long DataOffset,
    ushort DosDate, ushort DosTime, ushort VersionMadeBy, ushort VersionNeeded, uint ExternalAttributes)
{
    public bool IsEncrypted { get; }
    public bool HasDataDescriptor { get; }
    public bool IsReadable { get; }                            // false for overlapping, encrypted or unsupported entries
}
public sealed record ZipReadOptions
{
    public CrcVerification VerifyCrc { get; init; } = CrcVerification.Report;   // Off, Report, Strict
    public ZipRecoveryMode Recovery { get; init; } = ZipRecoveryMode.OnFailure; // Off, OnFailure, Always
}
public sealed class ZipReader : IDisposable
{
    public ZipReader(Stream seekableSource, ZipDirectory directory, OperationScope scope);
    public Stream OpenEntry(ZipEntryInfo entry);              // decompressed, monitored, CRC-checked at end of stream
    public RawZipEntry OpenRawEntry(ZipEntryInfo entry);      // compressed bytes, CRC and sizes for verbatim copy
}

public enum Zip64Mode { Never, IfNecessary, Always }
public enum ZipWriteMode { Buffered, Streaming }
public enum IncompressibleContentPolicy { Compress, Store }
public sealed record ZipWriteOptions
{
    public int CompressionLevel { get; init; } = 6;            // 0 = stored, 1–9 = zlib levels
    public Zip64Mode Zip64 { get; init; } = Zip64Mode.IfNecessary;
    public ZipWriteMode Mode { get; init; } = ZipWriteMode.Buffered;
    public IncompressibleContentPolicy IncompressibleContent { get; init; } = IncompressibleContentPolicy.Store;
    public DateTime EntryTimestamp { get; init; } = new(1980, 1, 1);
}
public sealed class DeterministicZipWriter : IDisposable, IAsyncDisposable
{
    public DeterministicZipWriter(Stream output, ZipWriteOptions options, OperationScope scope);
    public Stream CreateEntry(string itemName, EntryCompression compression = default, string? contentTypeHint = null);
    public void CopyRawEntry(RawZipEntry source, string? itemName = null);
    public void Finish();                                       // central directory and end records
}
```

### 3.3 Open Packaging Conventions

```csharp
namespace PowerSharp.Packaging.Opc;

public readonly record struct PartName : IComparable<PartName>   // equality: ASCII case-insensitive on the canonical form
{
    public static PartName Parse(string value);
    public static bool TryParse(ReadOnlySpan<char> value, out PartName name, out PartNameError error);
    public static bool TryFromZipItemName(string itemName, out PartName name, out PartNameError error);
    public static readonly PartName PackageRelationships;      // "/_rels/.rels"
    public string Value { get; }                               // canonical: "/ppt/slides/slide1.xml"
    public string Extension { get; }                           // lowercase ASCII, without the dot
    public bool IsRelationshipsPart { get; }
    public PartName GetRelationshipsPartName();
    public PartName? GetSourcePartName();                      // for a relationships part
    public string ToZipItemName();
    public bool TryResolve(string relativeTarget, out PartName target);
    public string MakeRelative(PartName target);
}

public readonly record struct ContentType(string Type, string Subtype, IReadOnlyList<KeyValuePair<string, string>> Parameters)
{
    public static bool TryParse(ReadOnlySpan<char> value, out ContentType contentType);
    public string Original { get; }                            // written back as read
}
public sealed class ContentTypeMap
{
    public IReadOnlyDictionary<string, string> Defaults { get; }    // extension → content type
    public IReadOnlyDictionary<PartName, string> Overrides { get; }
    public string? GetContentType(PartName part);
}

public enum TargetMode { Internal, External }
public sealed record Relationship(string Id, string Type, string Target, TargetMode TargetMode)
{
    public PartName? ResolvedTarget { get; init; }             // internal targets that resolve
    public string? Fragment { get; init; }
}
public sealed class RelationshipCollection : IReadOnlyList<Relationship>
{
    public Relationship? GetById(string id);
    public IEnumerable<Relationship> GetByType(string type);
    public Relationship Add(string type, string target, TargetMode mode = TargetMode.Internal, string? id = null);
    public bool Remove(string id);
    public string NextId();                                    // rId<n>
}

public enum PackageFormat { Zip, FlatOpc }
public enum ConformanceClass { Transitional, Strict }
public sealed class OpcPackage : IDisposable
{
    public static OpcPackage Open(DocumentSource source, PackageReadOptions options, OperationScope scope);
    public static OpcPackage Create();
    public PackageFormat Format { get; }
    public ConformanceClass Conformance { get; }
    public IReadOnlyList<OpcPart> Parts { get; }               // package order
    public RelationshipCollection Relationships { get; }       // package relationships
    public ContentTypeMap ContentTypes { get; }
    public PackageSignatureInfo Signatures { get; }
    public OpcPart? GetPart(PartName name);
    public OpcPart AddPart(PartName name, string contentType);
    public void DeletePart(PartName name);
    public void RenamePart(PartName from, PartName to);
    public IReadOnlyList<OpcPart> FindOrphanParts();
    public void Save(Stream output, PackageWriteOptions options, IReadOnlyList<PartName>? partOrder, OperationScope scope);
}
public sealed class OpcPart
{
    public PartName Name { get; }
    public string ContentType { get; set; }
    public RelationshipCollection Relationships { get; }       // loaded on first access
    public long? Length { get; }
    public bool IsModified { get; }
    public Stream OpenRead();
    public Stream OpenWrite();                                 // replaces the content
}

public sealed record CorePropertiesData
{
    public string? Title { get; init; } public string? Subject { get; init; } public string? Creator { get; init; }
    public string? Keywords { get; init; } public string? Description { get; init; } public string? LastModifiedBy { get; init; }
    public string? Revision { get; init; } public W3cDateTime? LastPrinted { get; init; }
    public W3cDateTime? Created { get; init; } public W3cDateTime? Modified { get; init; }
    public string? Category { get; init; } public string? ContentStatus { get; init; } public string? Identifier { get; init; }
    public string? Language { get; init; } public string? Version { get; init; }
    public IReadOnlyList<string> PreservedElements { get; init; } = [];   // unknown elements as raw XML
}

public sealed record PackageWriteOptions
{
    public int CompressionLevel { get; init; } = 6;
    public Zip64Mode Zip64 { get; init; } = Zip64Mode.IfNecessary;
    public ZipWriteMode WriteMode { get; init; } = ZipWriteMode.Buffered;
    public IncompressibleContentPolicy IncompressibleContent { get; init; } = IncompressibleContentPolicy.Store;
    public DateTime EntryTimestamp { get; init; } = new(1980, 1, 1);
    public bool CopyUnchangedPartsVerbatim { get; init; } = true;
    public bool ForceRecompress { get; init; }
    public ConformanceClass Conformance { get; init; } = ConformanceClass.Transitional;
    public void Validate();
}
```

### 3.4 Markup compatibility

```csharp
namespace PowerSharp.Packaging.Mce;

public sealed class UnderstoodNamespaces                      // immutable
{
    public static UnderstoodNamespaces Default { get; }        // generated from the table in §6.8
    public bool IsUnderstood(string namespaceUri);
    public UnderstoodNamespaces With(params string[] namespaceUris);
    public UnderstoodNamespaces Without(params string[] namespaceUris);
}
public enum NonIgnorableUnknownPolicy { PreserveWithWarning, Error }
public sealed record MceOptions
{
    public UnderstoodNamespaces Understood { get; init; } = UnderstoodNamespaces.Default;
    public NonIgnorableUnknownPolicy NonIgnorableUnknown { get; init; } = NonIgnorableUnknownPolicy.PreserveWithWarning;
    public bool TreatMustUnderstandAsIgnorable { get; init; }  // recovery only
}
public interface IMcePreservationSink
{
    void OnIgnoredElement(string rawXml, int childIndex);                 // anchored to the element being read
    void OnIgnoredAttribute(string namespaceUri, string localName, string prefix, string value);
    void OnAlternateContent(AlternateContentRecord record, int childIndex);
    void OnProcessContentWrapper(string rawStartTag, int childIndex);
}
public sealed record AlternateContentRecord(
    string RawXml,                                             // the whole mc:AlternateContent element
    int SelectedChoice,                                        // index of the selected mc:Choice, -1 for mc:Fallback, -2 for none
    IReadOnlyList<KeyValuePair<string, string>> NamespaceContext);
public sealed class MceXmlReader : XmlReader                   // wraps an XmlReader; presents the processed view
{
    public MceXmlReader(XmlReader inner, MceOptions options, IMcePreservationSink? sink, OperationScope scope);
    public void SetPreservationSink(IMcePreservationSink? sink);    // format readers switch sinks per model node
    public McePartContext PartContext { get; }                 // Ignorable, ProcessContent and MustUnderstand values seen
}
```

### 3.5 Compound files

```csharp
namespace PowerSharp.Packaging.Cfb;

public enum CfbVersion { V3 = 3, V4 = 4 }
public sealed class CompoundFile : IDisposable
{
    public static CompoundFile Open(Stream seekableSource, OperationScope scope);
    public static CompoundFile Create(CfbVersion version = CfbVersion.V3);
    public CfbVersion Version { get; }
    public CfbStorage Root { get; }
    public void Save(Stream output, CfbWriteOptions options, OperationScope scope);
}
public abstract class CfbEntry
{
    public string Name { get; }
    public Guid ClassId { get; set; }
    public uint StateBits { get; set; }
    public DateTime? CreationTimeUtc { get; set; }
    public DateTime? ModifiedTimeUtc { get; set; }
}
public sealed class CfbStorage : CfbEntry
{
    public IReadOnlyList<CfbEntry> Entries { get; }            // sorted by the CFB name comparison (§6.11)
    public CfbStorage? GetStorage(string name);
    public CfbStreamEntry? GetStream(string name);
    public CfbStorage AddStorage(string name);
    public CfbStreamEntry AddStream(string name);
    public bool Remove(string name);
}
public sealed class CfbStreamEntry : CfbEntry
{
    public long Length { get; }
    public Stream OpenRead();
    public void SetContent(ReadOnlyMemory<byte> content);
    public void SetContent(BlobId blob);
}
public sealed record CfbWriteOptions(CfbVersion? Version = null);   // null: keep the source version, V3 for new files
```

### 3.6 Detection, sniffing and XML factories

```csharp
namespace PowerSharp.Packaging.Detection;

public enum DetectedFormat
{
    Unknown, Pptx, Pptm, Ppsx, Ppsm, Potx, Potm, FlatOpcPresentation, Ppt, Pps, Pot, Ppt95, Odp, Otp, Fodp,
    EncryptedOoxml, EncryptedPpt, Docx, Xlsx, OtherOoxml, Doc, Xls, OtherCfb, OtherOdf, Pdf, Html, Rtf, Keynote, Image, OtherZip,
}
public enum ContainerKind { None, Zip, Cfb, Xml, Pdf, Text, Image }
public enum DetectionConfidence { None, Low, High, Certain }
public sealed record DetectionResult(
    DetectedFormat Format, ContainerKind Container, bool IsEncrypted, DetectionConfidence Confidence,
    string? MainPartContentType, string? MediaType, IReadOnlyList<string> Evidence);
public static class FormatDetector
{
    public static DetectionResult Detect(Stream input, string? fileName = null, OperationScope? scope = null);
    public static DetectionResult Detect(ReadOnlySpan<byte> prefix, string? fileName = null);
}
public static class MediaSniffer
{
    public static SniffResult Sniff(ReadOnlySpan<byte> header);     // media type and confidence
}

namespace PowerSharp.Packaging.Xml;

public enum XmlDtdPolicy { Prohibit, Ignore }
public sealed record SafeXmlReaderOptions(XmlDtdPolicy Dtd = XmlDtdPolicy.Prohibit, bool RecoverInvalidCharacters = true);
public sealed record SafeXmlWriterOptions(bool WriteDeclaration = true, bool Standalone = true);
public static class SafeXml
{
    public static XmlReader CreateReader(Stream input, SafeXmlReaderOptions options, OperationScope scope);
    public static XmlWriter CreateWriter(Stream output, SafeXmlWriterOptions options);
}
```

### 3.7 Terms

| Term | Meaning |
|---|---|
| Item | A ZIP entry. Items whose names are valid part names are parts; `[Content_Types].xml` is the content-types stream; other items are ignored |
| Pre-scan | PowerSharp's parse of the end records and central directory before entries are read |
| Verbatim copy | Writing an unchanged part by copying its compressed bytes, CRC and sizes from the source archive |
| Processed view | The XML a format reader sees after markup-compatibility processing |
| Understood namespace | A namespace whose markup PowerSharp models; content in other namespaces is preserved |
| Conformance class | Transitional or Strict, as ECMA-376 Part 1 defines |

## 4. Functional requirements

### 4.1 ZIP reading

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-PKG-001 | The pre-scan MUST locate the end of central directory record by scanning backwards from the end of the source over at most 65,557 bytes, choosing the last signature whose comment length matches the bytes that follow it. | P0 | M0 | U |
| FR-PKG-002 | When a field of the end record holds its maximum value (0xFFFF or 0xFFFFFFFF) or a Zip64 end of central directory locator precedes it, the pre-scan MUST read the locator and the Zip64 end record (APPNOTE §4.3.14 and §4.3.15) and use their 64-bit values. A field of the end record that does not hold its maximum value MUST equal the value of the Zip64 end record; otherwise the archive is corrupt (`PS0610`), because two programs would list different entries of one file. | P0 | M0 | U |
| FR-PKG-003 | The pre-scan MUST parse every central directory header (APPNOTE §4.3.12) and take 64-bit sizes and offsets from the Zip64 extended information extra field (§4.5.3) when the 32-bit fields are 0xFFFFFFFF. | P0 | M0 | U |
| FR-PKG-004 | Entry names MUST be decoded as UTF-8 when general-purpose bit 11 is set or a valid Info-ZIP Unicode Path extra field (0x7075) with a matching CRC is present, and otherwise as IBM code page 437, reporting PS0602 when a byte above 0x7F occurs. | P0 | M0 | U |
| FR-PKG-005 | The reader MUST read each entry's local header (APPNOTE §4.3.7) before its data and compute the data offset from the local header's own name and extra-field lengths. | P0 | M0 | U |
| FR-PKG-006 | Entries using method 0 (stored), 8 (Deflate) or 9 (Deflate64) MUST be readable; any other method MUST make the entry unreadable with PS0603 without preventing the package from opening. | P0 | M0 | U |
| FR-PKG-007 | Entries with the encryption flag (bit 0) or the strong-encryption flag (bit 6) MUST be unreadable with PS0604; OOXML encryption uses the CFB container (chapter 32), never ZIP encryption. | P0 | M0 | U |
| FR-PKG-008 | Spanned and split archives (disk numbers other than 0) MUST be rejected with `UnsupportedFormatException` and PS0605. | P1 | M0 | U |
| FR-PKG-009 | Every decompressed entry stream MUST pass through `DecompressionMonitorStream` (chapter 05), so that entry-size, total-size and compression-ratio limits apply to actual output rather than declared sizes. | P0 | M0 | U |
| FR-PKG-010 | The reader MUST compute CRC-32 (System.IO.Hashing) over each entry read to its end and compare it with the central directory value; a mismatch MUST be reported with PS0606, and with `CrcVerification.Strict` MUST fail with `CorruptDocumentException`. | P0 | M0 | U |
| FR-PKG-011 | When the decompressed length differs from the declared uncompressed size, the reader MUST report PS0607 and end the stream at the smaller of the actual end and the entry limit. | P0 | M0 | U |
| FR-PKG-012 | The reader MUST decompress entries through `ZipArchive` in read mode over a seekable source, mapping its entries to pre-scanned entries by central-directory index; when `ZipArchive` rejects an archive that the pre-scan or recovery accepted, the reader MUST decode the raw data ranges with `DeflateStream` itself. | P0 | M0 | U |
| FR-PKG-013 | Entries with data descriptors (bit 3; APPNOTE §4.3.9), with or without the optional signature and in 32-bit or 64-bit form, MUST be readable, taking sizes and CRC from the central directory. | P0 | M0 | U |
| FR-PKG-014 | `OpenRawEntry` MUST expose an entry's compressed bytes together with its method, CRC and sizes, for verbatim copy. | P0 | M1 | U |
| FR-PKG-015 | The reader MUST support concurrent reading of different entries from several threads by giving each entry stream its own view of the source. | P1 | M2 | U |
| FR-PKG-016 | Archive and entry comments MUST be ignored on read. | P2 | M0 | U |
| FR-PKG-017 | Entry timestamps, external attributes and "version made by" MUST NOT affect OPC behaviour and MUST be kept only for inspection. | P1 | M0 | U |

### 4.2 ZIP validation and attack resistance

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-PKG-030 | An archive whose central directory offset, size or entry count is inconsistent with the source length MUST be rejected with `CorruptDocumentException` and PS0610, unless recovery (§4.4) succeeds. | P0 | M0 | U |
| FR-PKG-031 | The pre-scan MUST enforce `MaxInputBytes` on the source and `MaxPackageEntries` before allocating per-entry structures. | P0 | M0 | U |
| FR-PKG-032 | The pre-scan MUST detect entries whose local header and data range overlaps another entry or the central directory, and MUST make such entries unreadable with PS0611, which defeats overlapping-entry bombs. | P0 | M0 | U |
| FR-PKG-033 | An entry whose compressed range extends beyond the start of the central directory or the end of the source MUST be unreadable with PS0610. | P0 | M0 | U |
| FR-PKG-034 | When several entries map to equivalent part names (ASCII case-insensitive), the first in central-directory order MUST be used and later ones ignored with PS0612. | P0 | M0 | U |
| FR-PKG-035 | Entry names containing NUL or other control characters, backslashes, a drive letter, '..' or '.' segments or empty segments MUST NOT be mapped to parts; they MUST be ignored with PS0613 and not written on save. | P0 | M0 | U |
| FR-PKG-036 | No PowerSharp API MAY create files from entry names; any future extraction helper MUST map names through `PartName` and reject results outside the target directory. | P0 | M0 | A |
| FR-PKG-037 | Packages nested inside parts (embedded documents, OLE packages) MUST NOT be opened during load, only on request and within `MaxEmbeddedPackageDepth`. | P0 | M1 | U |
| FR-PKG-038 | The pre-scan MUST do work proportional to the central directory size and read at most one local header per entry. | P0 | M0 | F |
| FR-PKG-039 | An end record that claims more entries than fit in the central directory size, or a central directory larger than the source, MUST be rejected before allocation. | P0 | M0 | F |

### 4.3 ZIP writing

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-PKG-050 | PowerSharp MUST write ZIP archives with `DeterministicZipWriter` (local headers, data, optional data descriptors, central directory, end records and Zip64 records per APPNOTE 6.3.10), compressing with System.IO.Compression's Deflate encoder. | P0 | M0 | A |
| FR-PKG-051 | Entries MUST be written in the order the caller adds them; the OPC writer adds `[Content_Types].xml` first. | P0 | M0 | U |
| FR-PKG-052 | Every entry MUST carry the DOS date and time of `EntryTimestamp` (default 1980-01-01 00:00:00, as Office writes), external and internal attributes 0, no comment, disk number 0, and no extra field other than Zip64 extended information when needed. | P0 | M0 | U |
| FR-PKG-053 | "Version made by" MUST be 45 (host MS-DOS, specification 4.5) for entries with Zip64 fields and 20 (specification 2.0) otherwise; "version needed to extract" MUST be 45 with Zip64 fields, 20 for Deflate and 10 for stored entries. | P0 | M0 | U |
| FR-PKG-054 | General-purpose flags MUST be 0 except bit 3 in streaming mode and bit 11 for names with non-ASCII characters; OPC item names are ASCII, so bit 11 is used only by non-OPC containers. | P0 | M0 | U |
| FR-PKG-055 | `CompressionLevel` 0 MUST write stored entries, and levels 1 to 9 MUST map to `ZLibCompressionOptions.CompressionLevel` with the default strategy; the default level MUST be 6. | P0 | M0 | U |
| FR-PKG-056 | With `IncompressibleContentPolicy.Store` (default), entries whose content type or signature identifies an already-compressed format (JPEG, PNG, GIF, WebP, MP3, the MP4 family, WMA, WMV, ZIP-based packages, WOFF, WOFF2) MUST be stored instead of deflated. | P1 | M1 | U |
| FR-PKG-057 | Empty entries MUST be written as stored entries with CRC 0 and sizes 0. | P1 | M0 | U |
| FR-PKG-058 | `Zip64Mode.IfNecessary` (default) MUST add Zip64 fields only to entries whose sizes or offset need them and write the Zip64 end records only when the entry count, directory size or directory offset needs them; `Always` MUST write Zip64 fields for every entry and the Zip64 end records; `Never` MUST fail with a `PowerSharpException` carrying PS0620 when Zip64 would be needed. | P0 | M0 | U |
| FR-PKG-059 | In `Buffered` mode (default) the writer MUST compress each entry completely before writing its local header, so that CRC and sizes are in the local header and no data descriptor is written, using blob-store temporary storage for large entries. | P0 | M0 | U |
| FR-PKG-060 | In `Streaming` mode the writer MUST set bit 3, write a signed data descriptor after each entry (64-bit sizes when Zip64 applies), and never seek the output. | P1 | M1 | U |
| FR-PKG-061 | `CopyRawEntry` MUST copy compressed data, method, CRC and sizes from a source entry without decompressing, after verifying the source CRC once unless the entry was already fully read and verified. | P0 | M1 | U |
| FR-PKG-062 | The writer MUST reject an item name equivalent (ASCII case-insensitive) to one already written with `ArgumentException`. | P0 | M0 | U |
| FR-PKG-063 | Given the same entries, content and options, the writer MUST produce byte-identical archives on every RID and run (constraint C8); a CI test MUST compare archives across Tier 1 RIDs and report any difference caused by the runtime's Deflate encoder. | P0 | M0 | U |
| FR-PKG-064 | For ODF packages the writer MUST support a first entry named `mimetype`, stored, with no extra field and no data descriptor, as ODF 1.3 Part 2 requires. | P0 | M5 | U |
| FR-PKG-065 | Writing MUST check cancellation per entry and per 64 KiB of output and report progress in bytes. | P0 | M0 | U |
| FR-PKG-066 | The writer MUST write an end record with comment length 0 and no archive comment. | P1 | M0 | U |
| FR-PKG-067 | Raw entry copy MUST be public API (`[EditorBrowsable(Advanced)]`) across archives: `ZipReader.OpenRawEntry` on the source and `DeterministicZipWriter.CopyRawEntry` on the destination, so that format writers (the PPTX save of chapter 21) pass unchanged parts through without decompressing or recompressing, keeping method, CRC-32, compressed and uncompressed sizes, and adding Zip64 fields only when the new offset requires them. | P0 | M1 | U |

### 4.4 ZIP recovery

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-PKG-080 | Enhancement: when the central directory is missing, truncated or inconsistent, the reader MUST rebuild the entry list by scanning local file headers from the start of the source, accepting entries whose header and name are valid and whose data can be delimited (by stored size, or by decompressing a Deflate stream to its end), and report PS0615. | P1 | M1 | U |
| FR-PKG-081 | Recovery MUST stop at the first local header whose data cannot be delimited, and MUST obey every limit that applies to normal reading. | P1 | M1 | F |
| FR-PKG-082 | `ZipReadOptions.Recovery` MUST select `Off`, `OnFailure` (default) or `Always`, and a recovered package MUST be flagged in its inspection result. | P1 | M1 | U |
| FR-PKG-083 | A truncated final entry MUST be dropped with PS0616 while earlier entries stay usable. | P1 | M1 | U |
| FR-PKG-084 | When a local header and its central directory header disagree on name, method or sizes, the central directory MUST win outside recovery mode, and PS0617 MUST be reported. | P1 | M1 | U |

### 4.5 Part names

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-PKG-100 | `PartName.Parse` MUST enforce the part-name syntax of ECMA-376-2:2021: a non-empty name that starts with '/', consists of non-empty segments separated by '/', has no trailing '/', no segment ending with '.', no "." or ".." segment, and only RFC 3986 `pchar` characters or percent-encoded octets, with non-ASCII characters allowed as IRI characters. | P0 | M0 | U |
| FR-PKG-101 | Part names MUST NOT contain percent-encoded '/' or '\' (%2F, %5C) or percent-encoded unreserved characters; such names MUST be invalid. | P0 | M0 | U |
| FR-PKG-102 | The canonical form MUST percent-encode non-ASCII characters as UTF-8 with uppercase hex digits and keep other characters as written; it MUST be the ZIP item name (without the leading '/') and the basis of equivalence. | P0 | M0 | U |
| FR-PKG-103 | Part-name equivalence MUST be an ASCII case-insensitive comparison of canonical forms. | P0 | M0 | U |
| FR-PKG-104 | Mapping a ZIP item name to a part name MUST prefix '/', percent-encode non-ASCII characters of the decoded name, and reject names that FR-PKG-035 or FR-PKG-100 forbid. | P0 | M0 | U |
| FR-PKG-105 | The item `[Content_Types].xml` MUST be treated as the content-types stream and not as a part, and items whose names end in '/' (folder entries) MUST be ignored without a diagnostic. | P0 | M0 | U |
| FR-PKG-106 | A part name that equals another part name followed by '/' and more segments (a part that is also a folder of parts) MUST be reported with PS0621, and the later part in package order ignored. | P1 | M0 | U |
| FR-PKG-107 | `PartName` MUST compute the relationships part name `<folder>/_rels/<file>.rels` of a source part and the source part of a relationships part, and `/_rels/.rels` for the package. | P0 | M0 | U |
| FR-PKG-108 | `TryResolve` MUST resolve a relative reference against the source part by RFC 3986 §5.2 after separating any fragment, and MUST fail when the result is not a valid part name. | P0 | M0 | U |
| FR-PKG-109 | `MakeRelative` MUST return the shortest relative reference from a source part to a target part, using "../" segments, identical for the same pair on every run. | P0 | M1 | U |
| FR-PKG-110 | Part names longer than 1,024 characters MUST be treated as invalid (PS0613). | P1 | M0 | U |

### 4.6 Content types

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-PKG-130 | The reader MUST parse `[Content_Types].xml` with the safe XML reader into `Default` (extension, content type) and `Override` (part name, content type) entries. | P0 | M0 | U |
| FR-PKG-131 | A part's content type MUST be its `Override` if present, else the `Default` for its extension compared ASCII case-insensitively, else none. | P0 | M0 | U |
| FR-PKG-132 | A part without a content type MUST be reported with PS0623 and kept with a content type inferred from the media sniffer or the extension table of §6.5, so that the package still opens. | P0 | M0 | U |
| FR-PKG-133 | Duplicate `Default` extensions or `Override` part names MUST keep the first and report PS0624. | P1 | M0 | U |
| FR-PKG-134 | `Override` entries for parts that do not exist MUST be ignored with PS0625 and not written. | P1 | M0 | U |
| FR-PKG-135 | Content types MUST be parsed as media types (type, subtype and optional parameters, RFC 9110 §8.3.1), compared case-insensitively on type, subtype and parameter names, and written back as read when unchanged. | P0 | M0 | U |
| FR-PKG-136 | A missing or unparseable `[Content_Types].xml` MUST make the package corrupt with PS0626, unless recovery infers a content type for every part (§6.5), in which case PS0626 is reported as a warning and the package opens. | P0 | M1 | U |
| FR-PKG-137 | The writer MUST emit a `Default` for each extension whose parts all have the conventional content type of §6.5, sorted by extension, and an `Override` for every other part, sorted by canonical part name. | P0 | M0 | U |
| FR-PKG-138 | The writer MUST always emit `Default` entries for the extensions `rels` and `xml`, as PowerPoint does. | P0 | M0 | U |
| FR-PKG-139 | A `Default@Extension` with a leading '.' or uppercase letters MUST be accepted with PS0627 and normalized on write. | P2 | M0 | U |

### 4.7 Relationships

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-PKG-150 | The reader MUST parse each relationships part with the safe XML reader into `Relationship` records with `Id`, `Type`, `Target` and `TargetMode`. | P0 | M0 | U |
| FR-PKG-151 | `Id` MUST be a valid `xsd:ID` unique within its relationships part; a duplicate MUST keep the first and report PS0630. | P0 | M0 | U |
| FR-PKG-152 | `TargetMode` MUST default to `Internal`; values other than `Internal` and `External` MUST be reported with PS0631 and treated as `Internal`. | P0 | M0 | U |
| FR-PKG-153 | Internal targets MUST be resolved against the source part (FR-PKG-108); a target that does not resolve MUST be kept as written and reported with PS0632. | P0 | M0 | U |
| FR-PKG-154 | A relationship whose internal target part does not exist MUST be kept as a dangling relationship, reported with PS0633, and written back unchanged. | P0 | M1 | R |
| FR-PKG-155 | External targets MUST be kept as written, never resolved or dereferenced by the package layer, and exposed to the resolution service of chapter 05 on request. | P0 | M0 | U |
| FR-PKG-156 | Relationship types MUST be compared case-sensitively; in lenient mode a known type that matches only case-insensitively MUST be accepted with PS0634. | P1 | M0 | U |
| FR-PKG-157 | A relationships part for a relationships part MUST be ignored with PS0635. | P1 | M0 | U |
| FR-PKG-158 | A relationships part whose root element is not `Relationships` in the OPC relationships namespace MUST be ignored with PS0636. | P1 | M0 | U |
| FR-PKG-159 | `NextId` MUST return `rId<n>` with n one greater than the largest numeric suffix among existing `rId` IDs (1 when none), so that new IDs are deterministic and never collide. | P0 | M1 | U |
| FR-PKG-160 | The writer MUST emit relationships in collection order with attributes in the order `Id`, `Type`, `Target`, `TargetMode`, omitting `TargetMode` for internal targets, and MUST write targets read from the file and not changed exactly as read. | P0 | M1 | R |
| FR-PKG-161 | The writer MUST NOT write a relationships part for a part without relationships, and MUST write `/_rels/.rels` whenever the package has package relationships. | P0 | M1 | U |
| FR-PKG-162 | Internal targets with a fragment MUST keep the fragment as written while resolving the part without it. | P1 | M1 | U |
| FR-PKG-163 | `MaxRelationshipsPerPart` MUST be enforced while parsing each relationships part. | P0 | M0 | U |

### 4.8 Package model, editing and saving

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-PKG-180 | `OpcPackage` MUST expose parts in package order, package relationships, the content-type map, signature information and the detected conformance class. | P0 | M0 | U |
| FR-PKG-181 | `AddPart` MUST reject names equivalent to existing parts or that are relationships-part names; `DeletePart` MUST remove the part, its relationships part and its `Override`, and MUST NOT remove relationships that point to it. | P0 | M1 | U |
| FR-PKG-182 | `RenamePart` MUST move the part, its relationships part and its `Override`, and rewrite every internal relationship target that resolves to the old name with `MakeRelative`. | P1 | M1 | U |
| FR-PKG-183 | Part content MUST be held in the blob store: unchanged parts stay backed by their source entries, and written parts are buffered within the blob budget. | P0 | M1 | U |
| FR-PKG-184 | `FindOrphanParts` MUST return the parts that cannot be reached from the package relationships through internal relationships, excluding relationships parts. | P1 | M1 | U |
| FR-PKG-185 | Saving MUST write `[Content_Types].xml` first and `/_rels/.rels` second, then the parts in the order given by the format writer (chapter 21 defines the PPTX order), each relationships part immediately after its source part, and any remaining parts in their package order. | P0 | M1 | U |
| FR-PKG-186 | With `CopyUnchangedPartsVerbatim` (default), saving MUST copy each unchanged part with `CopyRawEntry`, keeping its compressed bytes; `ForceRecompress` MUST disable this. | P0 | M1 | B |
| FR-PKG-187 | Each part MUST track `IsModified`, set when its content, content type or relationships change, which format writers use for verbatim-copy decisions (spec 01 §4.2). | P0 | M1 | U |
| FR-PKG-188 | Opening a package MUST read the content-types stream and the package relationships only; part content MUST be read when requested and a part's relationships on first access (NFR-ARC-002). | P0 | M1 | B |
| FR-PKG-189 | Interleaved parts (piece items `<part>/[n].piece` ending with `<part>/[n].last.piece`) MUST be reassembled in numeric order when pieces 0 to n are present with exactly one last piece; otherwise the part MUST be ignored with PS0637; writers MUST NOT interleave. | P2 | M1 | U |
| FR-PKG-190 | The OPC growth hint MUST be ignored on read and never written. | P3 | M1 | U |
| FR-PKG-191 | Saving to the same file the package was opened from MUST go through the atomic path save of chapter 05, so that the source stays readable until the new file replaces it. | P0 | M1 | U |

### 4.9 Core properties, thumbnail and signature structure

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-PKG-200 | The core properties part MUST be found through the package relationship of type `http://schemas.openxmlformats.org/package/2006/relationships/metadata/core-properties`; the legacy variants listed in §6.6 MUST also be accepted on read. | P0 | M1 | U |
| FR-PKG-201 | `CorePropertiesCodec` MUST read and write `cp:coreProperties` with `dc:title`, `dc:subject`, `dc:creator`, `cp:keywords`, `dc:description`, `cp:lastModifiedBy`, `cp:revision`, `cp:lastPrinted`, `dcterms:created`, `dcterms:modified`, `cp:category`, `cp:contentStatus`, `dc:identifier`, `dc:language` and `cp:version`. | P0 | M1 | R |
| FR-PKG-202 | `dcterms:created` and `dcterms:modified` MUST be read as W3CDTF (chapter 04) and written with `xsi:type="dcterms:W3CDTF"`; `cp:lastPrinted` MUST be read as `xsd:dateTime`; the other elements MUST be read as text with `xml:lang` kept. | P0 | M1 | R |
| FR-PKG-203 | Unknown elements in the core properties part MUST be kept as raw XML and written after the known elements. | P1 | M1 | R |
| FR-PKG-204 | Markup-compatibility attributes and DTDs in the core properties part, which ECMA-376-2 forbids, MUST be reported with PS0640 and ignored, and MUST NOT be written. | P1 | M1 | U |
| FR-PKG-205 | Saving MUST keep core property values as loaded unless the model changed them, and MUST NOT change `dcterms:modified` unless `SaveOptions.UpdateModifiedTime` is set (spec 01 §7). | P0 | M1 | U |
| FR-PKG-206 | The thumbnail part MUST be found through the package relationship of type `http://schemas.openxmlformats.org/package/2006/relationships/metadata/thumbnail`, read and replaced as a blob with its content type, and created at `/docProps/thumbnail.jpeg` when a writer adds one. | P1 | M1 | U |
| FR-PKG-207 | The digital-signature origin part (package relationship type `http://schemas.openxmlformats.org/package/2006/relationships/digital-signature/origin`) and the signature and certificate parts it references MUST be recognized, exposed as `PackageSignatureInfo`, and preserved; signing and verification are chapter 32. | P0 | M1 | U |
| FR-PKG-208 | Saving a package whose signed parts or relationships changed MUST report that signatures are invalidated (code allocated by chapter 32) and follow chapter 32's policy for keeping or removing the signature parts. | P0 | M5 | U |
| FR-PKG-209 | The extended-properties and custom-properties parts MUST be handed to their codecs in chapter 07 and are ordinary parts to the package layer. | P0 | M1 | A |

### 4.10 Markup compatibility: reading

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-PKG-230 | The MCE reader MUST process `mc:Ignorable`, `mc:ProcessContent`, `mc:MustUnderstand`, `mc:PreserveElements`, `mc:PreserveAttributes`, `mc:AlternateContent`, `mc:Choice` and `mc:Fallback` in the namespace `http://schemas.openxmlformats.org/markup-compatibility/2006` as ECMA-376-3:2015 specifies. | P0 | M1 | U |
| FR-PKG-231 | Prefixes in MCE attribute values MUST be resolved with the namespace declarations in scope at the element that carries the attribute; an undeclared prefix MUST be reported with PS0650 and ignored. | P0 | M1 | U |
| FR-PKG-232 | Elements and attributes in a namespace that is declared ignorable and not understood MUST be removed from the processed view and delivered to the preservation sink with their position, unless the element is listed in `mc:ProcessContent`. | P0 | M1 | R |
| FR-PKG-233 | For an ignorable, non-understood element named in `mc:ProcessContent` (by qualified name or `prefix:*`), the reader MUST remove the element itself, present its children as children of its parent, and deliver the wrapper's start tag to the preservation sink. | P0 | M1 | U |
| FR-PKG-234 | An element whose `mc:MustUnderstand` names a namespace that is not understood MUST fail the load with `UnsupportedFormatException` and PS0651 naming the namespace, unless `TreatMustUnderstandAsIgnorable` is set, in which case PS0651 is a warning and the namespace is treated as ignorable. | P0 | M1 | U |
| FR-PKG-235 | For `mc:AlternateContent` the reader MUST select the first `mc:Choice` whose `Requires` prefixes all resolve to understood namespaces, otherwise the `mc:Fallback`, otherwise nothing, and present only the selected branch's children in the processed view. | P0 | M1 | U |
| FR-PKG-236 | The reader MUST deliver each `mc:AlternateContent` element (all branches as raw XML with the namespace declarations they need) and the index of the selected branch to the preservation sink as an `AlternateContentRecord`. | P0 | M1 | R |
| FR-PKG-237 | A `mc:Choice` without `Requires`, an empty `mc:AlternateContent`, more than one `mc:Fallback`, a `mc:Fallback` before a `mc:Choice`, or other child elements MUST be reported with PS0652, and the invalid parts MUST NOT be selected. | P1 | M1 | U |
| FR-PKG-238 | `mc:AlternateContent` MUST be processed at any depth, including inside a selected branch, and MCE attributes inside a branch MUST be processed in the branch's scope. | P0 | M1 | U |
| FR-PKG-239 | Elements in a namespace that is neither understood nor declared ignorable MUST by default be preserved and reported with PS0653 (`NonIgnorableUnknownPolicy.PreserveWithWarning`); with `Error`, the load MUST fail as ECMA-376-3 requires of a conforming consumer. Markup compatibility is suspended for application-defined extension elements and all their content (ECMA-376-3:2015 clauses 8 and 9) when `MceOptions.ExtensionListsAreApplicationDefined` is set, as the PresentationML reader sets it: nothing there is ignored, unwrapped or selected, `mc:MustUnderstand` is not examined and no mismatch is reported. The elements so designated are `extLst` in every understood namespace (ECMA-376-1:2016 clause 10 names `extLst`, not its `ext` children; that it means the `extLst` of every vocabulary, Office extension namespaces included, is PowerSharp's reading, because the clause gives no expanded names). | P0 | M1 | U |
| FR-PKG-240 | The `mc:Ignorable`, `mc:ProcessContent` and `mc:MustUnderstand` values seen in a part MUST be kept in its `McePartContext` so that writers can re-emit them for preserved content. | P0 | M1 | R |
| FR-PKG-241 | `mc:PreserveElements` and `mc:PreserveAttributes` MUST be honoured by keeping the listed content, which PowerSharp's preservation of all ignorable content satisfies, and their values MUST be re-emitted with the preserved content. | P2 | M1 | R |
| FR-PKG-242 | `xml:lang` and `xml:space` in scope MUST be carried into the processed view for content lifted out of `mc:ProcessContent` wrappers and selected branches. | P1 | M1 | U |
| FR-PKG-243 | The MCE reader MUST be an `XmlReader` wrapper so that every XML format reader processes markup compatibility identically, without format-specific MCE code. | P0 | M1 | A |
| FR-PKG-244 | The MCE reader MUST count nesting through `mc:AlternateContent` and lifted wrappers against `MaxXmlDepth`, and nested `mc:AlternateContent` elements against `MaxAlternateContentDepth` (registered by chapter 21). | P0 | M1 | F |

### 4.11 Understood namespaces

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-PKG-260 | `UnderstoodNamespaces.Default` MUST contain the Transitional and Strict namespaces of every ECMA-376 vocabulary PowerSharp reads and every Office extension namespace whose content PowerSharp models, as listed in §6.8. | P0 | M1 | U |
| FR-PKG-261 | An extension namespace MUST be added to the understood set only in the release in which its owning chapter implements the content; until then its content is preserved through the ignorable or `mc:AlternateContent` path. | P0 | M1 | A |
| FR-PKG-262 | Callers MUST be able to replace the understood set per load through `MceOptions.Understood`, for example to read fallback branches. | P1 | M1 | U |
| FR-PKG-263 | The table in §6.8 MUST be the single source of the default understood set, generated into code, with the owning chapter recorded for each entry. | P1 | M1 | C |

### 4.12 Markup compatibility: writing

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-PKG-280 | Writers MUST declare the MCE namespace with prefix `mc` on a part's root element when needed and emit `mc:Ignorable` there, listing the prefixes of ignorable namespaces used by preserved or written content in the order read, followed by new prefixes in alphabetical order. | P0 | M1 | R |
| FR-PKG-281 | An `AlternateContentRecord` whose model content did not change MUST be re-emitted verbatim. | P0 | M1 | R |
| FR-PKG-282 | When the model content that came from a selected `mc:Choice` changed, the writer MUST emit the new content inside the same `mc:Choice` (same `Requires`) and handle the `mc:Fallback` by the owning chapter's policy (regenerate, keep or drop with PS0654). | P0 | M1 | R |
| FR-PKG-283 | When the model content came from the `mc:Fallback` and changed, the writer MUST drop the choices with PS0654 and write the new content without `mc:AlternateContent`. | P1 | M1 | R |
| FR-PKG-284 | Writers MUST NOT emit `mc:MustUnderstand` except when re-emitting preserved content that carried it. | P0 | M1 | U |
| FR-PKG-285 | New content in an extension namespace MUST be wrapped in `mc:AlternateContent` with a `mc:Choice` requiring the extension prefix and a `mc:Fallback` when the owning chapter specifies one, and otherwise written with the prefix in `mc:Ignorable`. | P0 | M1 | R |

### 4.13 Strict and Transitional

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-PKG-300 | Conformance detection MUST classify a package as Strict when the main document part's root element is in a Strict namespace of §6.9 or carries `conformance="strict"`, and as Transitional otherwise. | P0 | M1 | U |
| FR-PKG-301 | `NamespaceNormalizingReader` MUST map every Strict namespace URI of §6.9 to its Transitional counterpart before format readers see it, so that one reader serves both conformance classes. | P0 | M1 | U |
| FR-PKG-302 | Relationship types MUST be normalized the same way, from `http://purl.oclc.org/ooxml/officeDocument/relationships/<name>` to `http://schemas.openxmlformats.org/officeDocument/2006/relationships/<name>`; OPC package relationship types are identical in both classes. | P0 | M1 | U |
| FR-PKG-303 | Readers MUST pass the `OoxmlValueSyntax` of the detected class to the value codecs of chapter 04. | P0 | M1 | U |
| FR-PKG-304 | Writing Strict MUST map the canonical Transitional namespaces and relationship types back to their Strict forms and use Strict value syntax. | P1 | M1 | R |
| FR-PKG-305 | Writing Strict MUST omit content that only Transitional allows (VML and other ECMA-376-4 migration features) and report it with PS2116 (chapter 21); owning chapters list such content. | P1 | M1 | U |
| FR-PKG-306 | Content types MUST be the same for both conformance classes. | P0 | M1 | U |
| FR-PKG-307 | Payloads preserved from a Strict package MUST keep their original namespace URIs and be mapped when written in the other class. | P1 | M1 | R |
| FR-PKG-308 | ECMA-376 1st-edition (2006) packages MUST be read as Transitional. | P0 | M1 | R |
| FR-PKG-309 | The table in §6.9 MUST be the single Strict and Transitional namespace table that chapter 21 (SR-PPTX-004) and every other format chapter use; a test MUST check that the generated `OoxmlNamespaces` code equals the table and that every Strict or Transitional namespace URI named in other spec chapters appears in it with the same counterpart. | P0 | M1 | C |

### 4.14 Compound files: reading

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-PKG-330 | The CFB reader MUST validate the header ([MS-CFB] §2.2): signature D0 CF 11 E0 A1 B1 1A E1, major version 3 or 4, byte order 0xFFFE, sector shift 9 for version 3 and 12 for version 4, and mini sector shift 6; other header deviations that do not prevent reading (minor version, reserved fields, mini stream cutoff) MUST be reported with PS0670. | P0 | M1 | U |
| FR-PKG-331 | The reader MUST build the FAT from the 109 header DIFAT entries and the DIFAT sector chain (§2.5), skipping FREESECT entries and detecting DIFAT loops. | P0 | M1 | U |
| FR-PKG-332 | Every sector chain MUST be followed with a visited set and bounded by the number of sectors in the file, so that loops, out-of-range sector numbers and chains through DIFSECT or FATSECT sectors fail with `CorruptDocumentException` and PS0671. | P0 | M1 | F |
| FR-PKG-333 | Directory entries (§2.6.1, 128 bytes) MUST be parsed with name (UTF-16LE, length in bytes including the terminating NUL, at most 64), object type, color, left sibling, right sibling and child IDs, CLSID, state bits, creation and modification FILETIMEs, starting sector and stream size. | P0 | M1 | U |
| FR-PKG-334 | For version 3 files the upper 32 bits of stream sizes MUST be ignored, as [MS-CFB] allows writers to leave them non-zero. | P0 | M1 | U |
| FR-PKG-335 | The directory tree MUST be traversed from the root's child through sibling and child links with cycle detection and `MaxCfbDirectoryEntries`; entries not reachable from the root MUST be ignored with PS0672. | P0 | M1 | F |
| FR-PKG-336 | Readers MUST NOT require valid red-black colors or tree order; entries MUST be listed in CFB name order (§6.11), and a duplicate name within a storage MUST keep the first with PS0673. | P0 | M1 | U |
| FR-PKG-337 | Streams shorter than the mini stream cutoff (4,096 bytes) MUST be read from the mini stream (the root entry's stream) through the mini FAT (§2.4), and longer ones from regular sectors. | P0 | M1 | U |
| FR-PKG-338 | A stream whose sector chain is shorter than its size requires MUST be read to the chain's end and reported with PS0674; a longer chain MUST be cut at the size. | P1 | M1 | U |
| FR-PKG-339 | A file whose length is not a multiple of the sector size MUST be read as if padded with zero bytes, with PS0675. | P1 | M1 | U |
| FR-PKG-340 | Stream data MUST be read lazily through the blob store, and `MaxCfbStreamBytes` MUST apply to each stream. | P0 | M1 | U |
| FR-PKG-341 | Entry names MUST be exposed exactly, including leading control characters such as U+0005 in property-set stream names. | P0 | M1 | U |
| FR-PKG-342 | The reader MUST ignore the range lock sector (§2.8) and user-defined data sectors (§2.7). | P2 | M1 | U |

### 4.15 Compound files: writing

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-PKG-360 | The CFB writer MUST write version 3 files (512-byte sectors) by default and version 4 (4,096-byte sectors) when requested or when the content exceeds the version 3 size limit of [MS-CFB] §2.9, reporting PS0676 for the automatic switch. | P0 | M1 | U |
| FR-PKG-361 | The writer MUST lay out sectors deterministically: header, FAT sectors, DIFAT sectors when needed, directory sectors, mini FAT sectors, the mini stream, then regular streams in directory order, with no free sectors except trailing padding. | P0 | M1 | U |
| FR-PKG-362 | Directory entries of each storage MUST be sorted by the CFB name comparison and linked as a balanced binary search tree with valid red-black colors, computed deterministically. | P0 | M1 | U |
| FR-PKG-363 | Times MUST be zero unless set, CLSIDs and state bits MUST be written as set (for example the root CLSID requested by the PPT writer), and unused directory slots MUST be written as empty entries with NOSTREAM links. | P0 | M1 | U |
| FR-PKG-364 | Names MUST be validated on write: 1 to 31 UTF-16 code units, none of '/', '\', ':' and '!', and unique within the storage under the CFB comparison. | P0 | M1 | U |
| FR-PKG-365 | Given the same tree and content, the writer MUST produce byte-identical files on every RID (constraint C8). | P0 | M1 | U |
| FR-PKG-366 | The writer MUST stream regular stream content from blobs without holding whole streams in memory. | P1 | M1 | B |
| FR-PKG-367 | Opening and saving a compound file without changes MUST keep every storage, stream, CLSID, state bit and time; the sector layout may change. | P0 | M1 | R |

### 4.16 Flat OPC

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-PKG-380 | The flat OPC reader MUST read a `pkg:package` document whose `pkg:part` children carry `pkg:name` and `pkg:contentType`, optionally `pkg:compression` and `pkg:padding`, and content as `pkg:xmlData` (one XML element) or `pkg:binaryData` (base64). | P1 | M1 | U |
| FR-PKG-381 | Flat OPC parts MUST map into the same `OpcPackage` model as ZIP packages, with content types from `pkg:contentType` and relationships from parts named like relationships parts. | P1 | M1 | U |
| FR-PKG-382 | `pkg:binaryData` MUST be decoded with the streaming base64 decoder of chapter 04 into the blob store, ignoring whitespace. | P1 | M1 | U |
| FR-PKG-383 | `pkg:xmlData` content MUST be stored as its child element serialized with the namespace declarations in scope, so that part readers see a standalone XML document. | P1 | M1 | U |
| FR-PKG-384 | The flat OPC writer MUST write an XML declaration, the processing instruction `<?mso-application progid="PowerPoint.Show"?>` and a `pkg:package` root with parts in the ZIP writer's order, without a content-types stream. | P1 | M1 | U |
| FR-PKG-385 | The writer MUST emit XML parts as `pkg:xmlData` and other parts as `pkg:binaryData` in base64 lines of 76 characters, and MUST write `pkg:compression` and `pkg:padding` only when preserved from the source. | P1 | M1 | U |
| FR-PKG-386 | A duplicate `pkg:name` MUST keep the first part and report PS0612. | P1 | M1 | U |
| FR-PKG-387 | `MaxXmlPartBytes` MUST apply to each `pkg:xmlData` element, `MaxEntryUncompressedBytes` to each decoded binary part, and `MaxFlatOpcBytes` (registered by chapter 21) and `MaxInputBytes` to the whole document. | P1 | M1 | U |

### 4.17 Format detection

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-PKG-400 | `FormatDetector.Detect` MUST classify input with the rules of §6.12 for every format of spec 00 §5 (PPTX, PPTM, PPSX, PPSM, POTX, POTM, flat OPC XML, PPT, PPS, POT, PowerPoint 95, ODP, OTP, FODP) and report container, encryption, confidence and the evidence used. | P0 | M0 | U |
| FR-PKG-401 | Detection MUST sniff at most the first 64 KiB of the input; for seekable inputs it MAY additionally read the ZIP central directory or the CFB directory, and at most 1 MiB of the entries needed to confirm the format. | P0 | M0 | U |
| FR-PKG-402 | Detection MUST restore the position of a seekable stream and MUST NOT lose bytes of a non-seekable stream: the sniffed prefix MUST be returned to the caller in a replay stream. | P0 | M0 | U |
| FR-PKG-403 | Detection MUST NOT throw for any input; unrecognized input MUST yield `Unknown` with the evidence gathered. | P0 | M0 | F |
| FR-PKG-404 | OPC packages MUST be classified by the content type of the part that the package relationship of type officeDocument (Transitional or Strict) targets, using the table of §6.12. | P0 | M0 | U |
| FR-PKG-405 | ODF packages MUST be classified by the `mimetype` item stored as the first entry or, when it is absent, by the media type of the root `manifest:file-entry` in `META-INF/manifest.xml`. | P1 | M0 | U |
| FR-PKG-406 | Compound files MUST be classified by their streams: `PowerPoint Document` with `Current User` as PPT (encrypted when the CurrentUserAtom header token is 0xF3D1C4DF), `EncryptionInfo` with `EncryptedPackage` as encrypted OOXML with its encryption version, and other Office streams as non-presentation formats. | P0 | M0 | U |
| FR-PKG-407 | XML input MUST be classified after BOM and encoding detection: a `pkg:package` root or an `mso-application` instruction with progid `PowerPoint.Show` as flat OPC, and an `office:document` root whose `office:mimetype` is a presentation type as FODP. | P1 | M0 | U |
| FR-PKG-408 | Detection MUST also recognize Word and Excel OOXML, DOC, XLS, other ODF types, PDF, HTML, RTF, Keynote packages and the media types of the sniffer, and report them as not presentations so that callers can give a precise error or route to an importer. | P1 | M0 | U |
| FR-PKG-409 | A file-name extension MUST only disambiguate formats with the same structure (PPT, PPS and POT); a contradiction between extension and content MUST be reported with PS0680, and the content MUST win. | P0 | M0 | U |
| FR-PKG-410 | For non-seekable ZIP input, detection MUST decompress `[Content_Types].xml` from the local headers inside the 64 KiB prefix when it is the first entry, and classify from its overrides. | P1 | M1 | U |

### 4.18 Media sniffing

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-PKG-420 | `MediaSniffer.Sniff` MUST identify by signature at least PNG, JPEG, GIF, BMP, TIFF (both byte orders and BigTIFF), ICO, WebP, AVIF, HEIC, EMF, WMF (placeable and standard), SVG, PDF, TrueType, OpenType, font collections, WOFF, WOFF2, EOT, MP3, the MP4 family by `ftyp` brand, WAV, AVI, ASF (WMA and WMV), MIDI, Ogg, FLAC, ZIP, CFB, binary glTF and RTF, returning a media type. | P0 | M0 | U |
| FR-PKG-421 | The sniffer MUST read at most 4 KiB, MUST NOT throw, and MUST return `application/octet-stream` with low confidence when nothing matches. | P0 | M0 | F |
| FR-PKG-422 | The package layer MUST use the sniffer to infer missing content types (FR-PKG-132) and to report parts whose declared content type contradicts their signature with PS0681, without changing the declared type. | P1 | M1 | U |

### 4.19 Safe XML factories

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-PKG-440 | `SafeXml.CreateReader` MUST create readers with DTD processing prohibited (or ignored where the owning chapter allows it, such as ODF and imported HTML), no `XmlResolver`, `MaxCharactersFromEntities` 0 and `MaxCharactersInDocument` from `MaxXmlPartBytes`. | P0 | M0 | U |
| FR-PKG-441 | The reader MUST enforce `MaxXmlDepth`, `MaxXmlAttributesPerElement`, `MaxXmlNameLength` and `MaxXmlAttributeValueLength` through a wrapping reader that fails with `ResourceLimitExceededException`. | P0 | M0 | U |
| FR-PKG-442 | The reader MUST accept UTF-8 and UTF-16 with or without BOM (XML 1.0 Appendix F) and, leniently, other declared encodings through `System.Text.Encoding.CodePages`, reporting PS0690 for OOXML parts that use them. | P0 | M0 | U |
| FR-PKG-443 | A document declaring XML version 1.1 MUST be reported with PS0691 and parsed as XML 1.0 when possible. | P2 | M0 | U |
| FR-PKG-444 | Enhancement: when a part contains characters that XML 1.0 forbids and `RecoverInvalidCharacters` is true, the reader MUST re-read the part with character checking off, replace each forbidden character in text and attribute values with U+FFFD, and report PS0692 with the count. | P1 | M1 | U |
| FR-PKG-445 | Whitespace MUST be reported as read (`IgnoreWhitespace` false); format readers skip comments and processing instructions except inside preserved payloads. | P0 | M0 | U |
| FR-PKG-446 | `SafeXml.CreateWriter` MUST write UTF-8 without BOM, the declaration `<?xml version="1.0" encoding="UTF-8" standalone="yes"?>` followed by CRLF, no indentation, carriage returns, line feeds and tabs in attribute values as character references, and MUST fail on characters XML 1.0 forbids so that unescaped text is caught in tests (writers escape text with chapter 04's `EncodeXstring` or replacement rules first). | P0 | M0 | U |
| FR-PKG-447 | Writers MUST declare namespaces on the part's root element in a deterministic order (the owning chapter's order, then alphabetical by prefix) and MUST NOT emit duplicate declarations. | P0 | M1 | U |
| FR-PKG-448 | XML output MUST be byte-identical for identical input on every RID (constraint C8). | P0 | M0 | U |

### 4.20 Package inspection

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-PKG-460 | `PackageInspector.Inspect` MUST return, without loading the document model, the format, conformance class, part list (name, content type, compressed and uncompressed size, method), external relationships, signature presence, Zip64 use, recovery flag and diagnostics. | P1 | M1 | U |
| FR-PKG-461 | Inspection MUST read only the directory, the content-types stream and relationships parts, within the limits. | P1 | M1 | B |
| FR-PKG-462 | `Presentation.Inspect` (spec 01 §5) MUST obtain package-level information from the package inspector. | P1 | M1 | A |

### 4.21 Write options

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-PKG-480 | `PackageWriteOptions` MUST expose `Zip64` (`Never`, `IfNecessary`, `Always`), `CompressionLevel` (0 to 9), `IncompressibleContent`, `WriteMode`, `EntryTimestamp`, `CopyUnchangedPartsVerbatim`, `ForceRecompress` and `Conformance`, and the save options of chapter 21 MUST compose it. | P0 | M1 | U |
| FR-PKG-481 | `PackageWriteOptions.Validate` MUST reject compression levels outside 0 to 9 and entry timestamps outside the DOS date range (1980 to 2107). | P0 | M1 | U |

### 4.22 AI surface

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-PKG-500 | `DeckView` at `Full` level MUST include a `package` object with format, conformance class, part count, total uncompressed size, preserved part names, external relationship count, signature presence, Zip64 use and recovery flag. | P1 | M1 | U |
| FR-PKG-501 | Save and export tools used by agents MUST accept a `package` options object with `zip64`, `compressionLevel` and `conformance`, validated against the schema of §12.2 with errors PSA0601 to PSA0604. | P1 | M3 | U |
| FR-PKG-502 | Lint rules PSL0601 to PSL0603 (§12.3) MUST run in the core package. | P2 | M2 | U |

### 4.23 Interface rules

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| IR-PKG-001 | Packaging types MUST live in `PowerSharp.Packaging` (layer L1, referencing only `PowerSharp.Primitives`) and MUST NOT reference document-model types. | P0 | M0 | A |
| IR-PKG-002 | ZIP, CFB, MCE-reader and XML-factory types MUST be public with `[EditorBrowsable(EditorBrowsableState.Advanced)]`; `OpcPackage`, `CompoundFile`, `FormatDetector` and `PackageInspector` are ordinary public API. | P1 | M0 | A |
| IR-PKG-003 | Every packaging operation MUST run inside an `OperationScope` of chapter 05 for diagnostics, limits, cancellation and progress. | P0 | M0 | A |

## 5. Serialization mapping

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-PKG-001 | `[Content_Types].xml` MUST use the namespace `http://schemas.openxmlformats.org/package/2006/content-types` with root `Types` and children `Default` (`Extension` and `ContentType`, both required) and `Override` (`PartName` and `ContentType`, both required). | P0 | M0 | R |
| SR-PKG-002 | Writers MUST write all `Default` children before the `Override` children. | P0 | M0 | R |
| SR-PKG-003 | `Default@Extension` MUST be written in lowercase without a leading dot, and `Override@PartName` as the canonical part name. | P0 | M0 | R |
| SR-PKG-004 | Relationships parts MUST use the namespace `http://schemas.openxmlformats.org/package/2006/relationships` with root `Relationships` and children `Relationship` (`Id`, `Type` and `Target` required, `TargetMode` optional). | P0 | M0 | R |
| SR-PKG-005 | New internal targets MUST be written as relative references from the source part's folder (for example `slides/slide1.xml` from `/ppt/presentation.xml`, `../slideLayouts/slideLayout1.xml` from a slide), and package-relationship targets without a leading '/' (`ppt/presentation.xml`), as PowerPoint writes them. | P0 | M1 | R |
| SR-PKG-006 | The core properties part MUST use the prefixes and namespaces cp `http://schemas.openxmlformats.org/package/2006/metadata/core-properties`, dc `http://purl.org/dc/elements/1.1/`, dcterms `http://purl.org/dc/terms/`, dcmitype `http://purl.org/dc/dcmitype/` and xsi `http://www.w3.org/2001/XMLSchema-instance`, declared on the root in that order. | P0 | M1 | R |
| SR-PKG-007 | Core property elements MUST be written in the order title, subject, creator, keywords, description, lastModifiedBy, revision, lastPrinted, created, modified, category, contentStatus, identifier, language, version, omitting absent ones; readers MUST accept any order because the schema uses `xsd:all`. | P0 | M1 | R |
| SR-PKG-008 | Package-level content types MUST be: relationships `application/vnd.openxmlformats-package.relationships+xml`, core properties `application/vnd.openxmlformats-package.core-properties+xml`, signature origin `application/vnd.openxmlformats-package.digital-signature-origin`, XML signature `application/vnd.openxmlformats-package.digital-signature-xmlsignature+xml`, signature certificate `application/vnd.openxmlformats-package.digital-signature-certificate`. | P0 | M1 | R |
| SR-PKG-009 | Package relationship types MUST be the OPC types under `http://schemas.openxmlformats.org/package/2006/relationships/`: `metadata/core-properties`, `metadata/thumbnail`, `digital-signature/origin`, `digital-signature/signature` and `digital-signature/certificate`. A Strict save of a package that was loaded with the Strict-prefixed thumbnail type, as PowerPoint writes it, keeps that type. | P0 | M1 | R |
| SR-PKG-010 | MCE attributes and elements MUST be recognized by namespace regardless of prefix and written with prefix `mc` unless a preserved payload uses another prefix. | P0 | M1 | R |
| SR-PKG-011 | Flat OPC elements and attributes MUST use the namespace `http://schemas.microsoft.com/office/2006/xmlPackage` with prefix `pkg`. | P1 | M1 | R |
| SR-PKG-012 | ZIP local headers MUST be written with signature 0x04034B50 and the fields of APPNOTE §4.3.7, central directory headers with signature 0x02014B50 and the fields of §4.3.12 (disk 0, attributes 0, local header offset), and the end record with signature 0x06054B50 (§4.3.16), using 0xFFFF and 0xFFFFFFFF markers with Zip64 records where FR-PKG-058 requires them. | P0 | M0 | U |
| SR-PKG-013 | DOS date and time fields MUST encode `EntryTimestamp` per APPNOTE §4.4.6; the default 1980-01-01 00:00:00 encodes as date 0x0021 and time 0x0000. | P0 | M0 | U |
| SR-PKG-014 | CFB headers MUST be written with a zero CLSID, minor version 0x003E, the major version, byte order 0xFFFE, the sector shifts, zero reserved fields, the directory sector count (0 for version 3), the FAT sector count, the first directory sector, transaction signature 0, mini stream cutoff 4,096, the first mini FAT sector and count, the first DIFAT sector and count, and 109 DIFAT entries padded with FREESECT. | P0 | M1 | U |
| SR-PKG-015 | CFB directory entries MUST be written with the name length in bytes including the terminating NUL, zero padding after the name, and NOSTREAM (0xFFFFFFFF) in unused sibling and child fields. | P0 | M1 | U |
| SR-PKG-016 | Flat OPC `pkg:xmlData` MUST contain exactly one element, and the part's XML declaration MUST NOT be written inside it. | P1 | M1 | R |

## 6. Behaviour and algorithms

### 6.1 ZIP read pipeline

1. Obtain a seekable source (spooled by chapter 05 when needed) and check `MaxInputBytes`.
2. Find the end record (FR-PKG-001), then Zip64 records (FR-PKG-002). Check that the directory offset plus size does not exceed the end record's position, and that the entry count fits the directory size (at least 46 bytes per header).
3. Check `MaxPackageEntries`, then parse each central directory header, decoding names (FR-PKG-004) and Zip64 extra fields.
4. Read each local header once (sorted by offset), compute data offsets, and run overlap detection (§6.2).
5. Map item names to part names; apply duplicate and validity rules (FR-PKG-034, FR-PKG-035).
6. If steps 2 to 4 fail and recovery is enabled, run §6.4 instead.
7. Open `ZipArchive` over the same source; map its entries by index. Entry streams are wrapped by CRC computation and `DecompressionMonitorStream`.

### 6.2 Overlap detection

Sort readable entries by local header offset. For each entry, its occupied range is from the local header offset to the data offset plus compressed size (plus the data descriptor when bit 3 is set). An entry is overlapping when its range starts before the previous entry's range ends, or when its range ends after the central directory start. Overlapping entries (both of a pair) become unreadable with PS0611. This rejects archives where many directory entries share one compressed stream, the structure of non-recursive overlapping-entry bombs.

### 6.3 ZIP write algorithm

For each entry in order:

1. Choose the method: stored for level 0, empty content or incompressible content (FR-PKG-056); otherwise Deflate at the level.
2. `Buffered` mode: compress into blob-store temporary storage while computing CRC-32 and sizes; decide Zip64 for the entry (`Always`, or a size or offset at or above 0xFFFFFFFF); write the local header with final values, then the data.
3. `Streaming` mode: write the local header with bit 3 and zero CRC and sizes (Zip64 extra field with zero sizes when `Always` or when the content length is known to need it); stream the data; write the signed data descriptor.
4. Record the central directory header.

After the last entry, write the central directory; decide the Zip64 end records (`Always`, or entry count above 65,535, or directory size or offset at or above 0xFFFFFFFF); write them and the end record. `Never` fails with PS0620 as soon as any Zip64 condition arises.

### 6.4 Recovery scan

1. Scan from offset 0 for the local header signature at entry boundaries.
2. Parse the header; reject names that are not valid item names; require method 0, 8 or 9.
3. Delimit the data: by the compressed size when bit 3 is clear and the size is plausible; otherwise by decompressing a Deflate stream to its end (stored entries with bit 3 cannot be delimited and end the scan).
4. Skip an optional data descriptor; continue at the next header.
5. Stop at the first failure, at the central directory signature or at the end of the source; report PS0615 and PS0616 as applicable.

### 6.5 Content-type inference and conventional defaults

When a part has no content type, the reader infers one: first by the media sniffer, then by extension using the table below, else `application/octet-stream`. The writer uses the same table to decide which extensions get a `Default` (FR-PKG-137).

| Extension | Content type |
|---|---|
| rels | application/vnd.openxmlformats-package.relationships+xml |
| xml | application/xml |
| jpeg, jpg | image/jpeg |
| png | image/png |
| gif | image/gif |
| bmp | image/bmp |
| tif, tiff | image/tiff |
| emf | image/x-emf |
| wmf | image/x-wmf |
| svg | image/svg+xml |
| wdp | image/vnd.ms-photo |
| bin | application/vnd.openxmlformats-officedocument.oleObject |
| vml | application/vnd.openxmlformats-officedocument.vmlDrawing |
| xlsx | application/vnd.openxmlformats-officedocument.spreadsheetml.sheet |
| docx | application/vnd.openxmlformats-officedocument.wordprocessingml.document |
| fntdata | application/x-fontdata |
| mp3 | audio/mpeg |
| wav | audio/wav |
| m4a | audio/mp4 |
| mp4 | video/mp4 |
| wma | audio/x-ms-wma |
| wmv | video/x-ms-wmv |
| glb | model/gltf-binary |

E06 checks this table against files saved by current PowerPoint and records corrections here (open question 2).

### 6.6 Known relationship type variants

- Core properties: `http://schemas.openxmlformats.org/package/2006/relationships/metadata/core-properties` is normative. Some early producers wrote a variant under `http://schemas.openxmlformats.org/officedocument/2006/relationships/metadata/core-properties`; readers accept it, writers never write it. The corpus task confirms the variants observed (open question 7).
- Strict relationship types: `http://purl.oclc.org/ooxml/officeDocument/relationships/<name>` maps to `http://schemas.openxmlformats.org/officeDocument/2006/relationships/<name>` (FR-PKG-302).

### 6.7 MCE processing

The MCE reader keeps a stack of contexts, one per open element. For each element it:

1. Collects namespace declarations, then reads `mc:Ignorable`, `mc:ProcessContent`, `mc:MustUnderstand`, `mc:PreserveElements` and `mc:PreserveAttributes`, resolving their prefixes in the element's scope (PS0650 for undeclared prefixes). The ignorable and process-content sets are inherited by descendants and extended by each element's own attributes.
2. Checks `mc:MustUnderstand` (FR-PKG-234).
3. Unless the element is, or is in, an application-defined extension element (FR-PKG-239; then it is passed through as it is and steps 2 to 4 are left out), decides the element's fate: understood namespace, keep; ignorable and not understood, remove (or lift its children when listed in `ProcessContent`) and report to the sink; neither, apply `NonIgnorableUnknown` (FR-PKG-239). `mc:AlternateContent` is resolved by FR-PKG-235 and FR-PKG-236.
4. Filters attributes the same way: ignorable, non-understood attributes are removed and reported; MCE attributes themselves are not shown in the processed view.
5. Presents the result through the `XmlReader` API, with depth, line numbers and namespace lookups reflecting the processed view.

Understood means present in `MceOptions.Understood`. The MCE namespace and the XML namespace are always understood.

### 6.8 Understood-namespace table (initial)

Namespaces are understood in the release in which the owning chapter implements their content (FR-PKG-261). Each owning chapter confirms its URIs against [MS-PPTX] and [MS-ODRAWXML].

| Prefix | Namespace | Owner | Understood from |
|---|---|---|---|
| p | `http://schemas.openxmlformats.org/presentationml/2006/main` and its Strict form | 21 | M1 |
| a | `http://schemas.openxmlformats.org/drawingml/2006/main` and its Strict form | 09–11 | M1 |
| r | `http://schemas.openxmlformats.org/officeDocument/2006/relationships` and its Strict form | 06 | M1 |
| pic, c, dgm, cdr, lc | DrawingML picture, chart, diagram, chartDrawing and lockedCanvas, Transitional and Strict | 14, 16, 18 | M1–M4 |
| m | `http://schemas.openxmlformats.org/officeDocument/2006/math` and its Strict form | 19 | M4 |
| ep, cuspr, vt, ds | extended properties, custom properties, docPropsVTypes, customXml, Transitional and Strict | 07 | M1 |
| v, o, pvml | `urn:schemas-microsoft-com:vml`, `urn:schemas-microsoft-com:office:office`, `urn:schemas-microsoft-com:office:powerpoint` | 15 | M4 |
| p14 | `http://schemas.microsoft.com/office/powerpoint/2010/main` | 15, 20 | M4 |
| p15 | `http://schemas.microsoft.com/office/powerpoint/2012/main` | 07, 20 | M4 |
| a14 | `http://schemas.microsoft.com/office/drawing/2010/main` | 10, 14 | M2 |
| a16 | `http://schemas.microsoft.com/office/drawing/2014/main` | 09 | M1 |
| asvg | `http://schemas.microsoft.com/office/drawing/2016/SVG/main` | 14 | M2 |
| c14, c15, c16, cx | chart extensions and chartex (`…/drawing/2007/8/2/chart`, `…/drawing/2012/chart`, `…/drawing/2014/chart`, `…/drawing/2014/chartex`) | 16 | M4 |
| cs | `http://schemas.microsoft.com/office/drawing/2012/chartStyle` (chart style and color style parts) | 16 | M4 |
| cx1–cx8 | chartex version namespaces used in `mc:Choice` (`…/drawing/2015/9/8/chartex`, `…/2015/10/21/chartex`, `…/2016/5/9/chartex`, `…/2016/5/10/chartex`, `…/2016/5/11/chartex` to `…/2016/5/14/chartex`; table in [16](16-charts-model-data.md) §5, SR-CHM-085) | 16 | M4 |
| dsp | `http://schemas.microsoft.com/office/drawing/2008/diagram` | 18 | M4 |
| p188 | `http://schemas.microsoft.com/office/powerpoint/2018/8/main` (modern comments) | 07 | M1 |
| pc, ac | `http://schemas.microsoft.com/office/powerpoint/2013/main/command` and `http://schemas.microsoft.com/office/drawing/2013/main/command` (modern-comment anchor monikers) | 07 | M1 |
| am3d | `http://schemas.microsoft.com/office/drawing/2017/model3d` | 15 | M4 |
| aink | `http://schemas.microsoft.com/office/drawing/2016/ink` | 15 | M4 |
| thm15 | `http://schemas.microsoft.com/office/thememl/2012/main` | 08 | M1 |

### 6.9 Strict and Transitional namespaces

| Vocabulary | Transitional | Strict |
|---|---|---|
| PresentationML | `http://schemas.openxmlformats.org/presentationml/2006/main` | `http://purl.oclc.org/ooxml/presentationml/main` |
| DrawingML main | `http://schemas.openxmlformats.org/drawingml/2006/main` | `http://purl.oclc.org/ooxml/drawingml/main` |
| DrawingML chart | `http://schemas.openxmlformats.org/drawingml/2006/chart` | `http://purl.oclc.org/ooxml/drawingml/chart` |
| DrawingML chartDrawing | `http://schemas.openxmlformats.org/drawingml/2006/chartDrawing` | `http://purl.oclc.org/ooxml/drawingml/chartDrawing` |
| DrawingML diagram | `http://schemas.openxmlformats.org/drawingml/2006/diagram` | `http://purl.oclc.org/ooxml/drawingml/diagram` |
| DrawingML picture | `http://schemas.openxmlformats.org/drawingml/2006/picture` | `http://purl.oclc.org/ooxml/drawingml/picture` |
| DrawingML lockedCanvas | `http://schemas.openxmlformats.org/drawingml/2006/lockedCanvas` | `http://purl.oclc.org/ooxml/drawingml/lockedCanvas` |
| Relationships (in markup) | `http://schemas.openxmlformats.org/officeDocument/2006/relationships` | `http://purl.oclc.org/ooxml/officeDocument/relationships` |
| Math | `http://schemas.openxmlformats.org/officeDocument/2006/math` | `http://purl.oclc.org/ooxml/officeDocument/math` |
| Extended properties | `http://schemas.openxmlformats.org/officeDocument/2006/extended-properties` | `http://purl.oclc.org/ooxml/officeDocument/extendedProperties` |
| Custom properties | `http://schemas.openxmlformats.org/officeDocument/2006/custom-properties` | `http://purl.oclc.org/ooxml/officeDocument/customProperties` |
| docPropsVTypes | `http://schemas.openxmlformats.org/officeDocument/2006/docPropsVTypes` | `http://purl.oclc.org/ooxml/officeDocument/docPropsVTypes` |
| Custom XML | `http://schemas.openxmlformats.org/officeDocument/2006/customXml` | `http://purl.oclc.org/ooxml/officeDocument/customXml` |
| Shared types | `http://schemas.openxmlformats.org/officeDocument/2006/sharedTypes` | `http://purl.oclc.org/ooxml/officeDocument/sharedTypes` |
| SpreadsheetML (embedded chart data) | `http://schemas.openxmlformats.org/spreadsheetml/2006/main` | `http://purl.oclc.org/ooxml/spreadsheetml/main` |
| Relationship types | `http://schemas.openxmlformats.org/officeDocument/2006/relationships/<name>` | `http://purl.oclc.org/ooxml/officeDocument/relationships/<name>` |

OPC namespaces (content types, relationships, core properties, digital signatures) and content types are the same in both classes. E06 verifies the table against the ECMA-376-1:2016 Strict schemas.

### 6.10 CFB read algorithm

1. Read and validate the 512-byte header (FR-PKG-330). For version 4, the header sector is padded to 4,096 bytes.
2. Read the FAT sector list from the header DIFAT and the DIFAT chain (each DIFAT sector holds sector-size / 4 − 1 entries and a next-DIFAT pointer); detect loops.
3. Load the FAT, then follow the directory chain from the first directory sector and parse 128-byte entries.
4. Traverse the tree from the root entry's child (FR-PKG-335).
5. Load the mini FAT chain and the mini stream (the root entry's stream) lazily.
6. Expose storages and streams; stream reads follow their chains through regular or mini sectors with bounds and loop checks (FR-PKG-332).

### 6.11 CFB name comparison

[MS-CFB] §2.6.4 orders sibling names by length first (UTF-16 code units, shorter first) and then by code unit after converting each to uppercase with the Unicode simple uppercase mapping (invariant, Unicode 17.0 data). Comparison is ordinal after the mapping. Writers use this order to build the tree; readers list entries in it.

### 6.12 Detection rules

| Evidence | Classification |
|---|---|
| Bytes `50 4B 03 04` (or `50 4B 05 06` for an empty archive) | ZIP container; continue below |
| ZIP item `[Content_Types].xml` and an officeDocument package relationship | OPC; the main part content type decides: `application/vnd.openxmlformats-officedocument.presentationml.presentation.main+xml` PPTX, `application/vnd.ms-powerpoint.presentation.macroEnabled.main+xml` PPTM, `application/vnd.openxmlformats-officedocument.presentationml.slideshow.main+xml` PPSX, `application/vnd.ms-powerpoint.slideshow.macroEnabled.main+xml` PPSM, `application/vnd.openxmlformats-officedocument.presentationml.template.main+xml` POTX, `application/vnd.ms-powerpoint.template.macroEnabled.main+xml` POTM; WordprocessingML or SpreadsheetML main types: Docx or Xlsx |
| ZIP whose first item is `mimetype` (stored), content `application/vnd.oasis.opendocument.presentation` or `…presentation-template` | ODP or OTP; other ODF media types: OtherOdf |
| ZIP with `Index.zip` or `Index/Document.iwa` | Keynote (not supported) |
| Bytes `D0 CF 11 E0 A1 B1 1A E1` | CFB; continue below |
| CFB stream `PowerPoint Document` with `Current User` | PPT; the CurrentUserAtom header token 0xF3D1C4DF means encrypted; extension `.pps` or `.pot` selects Pps or Pot |
| CFB stream `PowerPoint Document` without `Current User`, or a pre-97 document container version | Ppt95 (read P3) |
| CFB streams `EncryptionInfo` and `EncryptedPackage` | EncryptedOoxml, with the EncryptionInfo version (standard, agile or extensible) as evidence |
| CFB stream `WordDocument`; `Workbook` or `Book` | Doc; Xls |
| XML (after BOM and declaration) with `mso-application progid="PowerPoint.Show"` or root `pkg:package` | FlatOpcPresentation |
| XML root `office:document` with `office:mimetype="application/vnd.oasis.opendocument.presentation"` | Fodp |
| `%PDF-` | Pdf |
| `{\rtf` | Rtf |
| `<!DOCTYPE html` or `<html` (case-insensitive, after whitespace and BOM) | Html |
| Media sniffer match | Image (with media type) |

### 6.13 Media signatures

| Format | Signature |
|---|---|
| PNG | `89 50 4E 47 0D 0A 1A 0A` |
| JPEG | `FF D8 FF` |
| GIF | `GIF87a` or `GIF89a` |
| BMP | `BM` followed by a plausible header size |
| TIFF | `II 2A 00`, `MM 00 2A`, BigTIFF `II 2B 00` or `MM 00 2B` |
| ICO | `00 00 01 00` |
| WebP | `RIFF` …`WEBP` |
| AVIF, HEIC | `ftyp` box with brand `avif`, `avis`, `heic`, `heix` or `mif1` |
| EMF | record type 1 and ` EMF` signature at offset 40 |
| WMF | `D7 CD C6 9A` (placeable) or a standard header of type 1 or 2 with header size 9 |
| SVG | XML whose root element is `svg` in the SVG namespace |
| TrueType, OpenType, collections | `00 01 00 00`, `true`, `OTTO`, `ttcf` |
| WOFF, WOFF2 | `wOFF`, `wOF2` |
| EOT | version and magic number 0x504C at offset 34 |
| MP3 | `ID3`, or an MPEG audio frame sync |
| MP4 family | `ftyp` box (brands `isom`, `mp41`, `mp42`, `M4A `, `M4V `, `qt  `) |
| WAV, AVI | `RIFF` …`WAVE`, `RIFF` …`AVI ` |
| ASF (WMA, WMV) | GUID `30 26 B2 75 8E 66 CF 11 A6 D9 00 AA 00 62 CE 6C` |
| MIDI, Ogg, FLAC | `MThd`, `OggS`, `fLaC` |
| binary glTF | `glTF` |

### 6.14 Flat OPC mapping

Each `pkg:part` becomes an `OpcPart`. `pkg:name` gives the part name (validated by `PartName`); `pkg:contentType` the content type. Relationships parts are ordinary `pkg:part` elements with names ending in `.rels`. `pkg:xmlData` content is serialized with its in-scope namespace declarations into a UTF-8 part; `pkg:binaryData` is base64-decoded. On writing, the part order is that of the ZIP writer without `[Content_Types].xml`, and XML parts are embedded without their XML declaration.

### 6.15 XML reader stack

Format readers read through, from the bottom: the part stream (with `DecompressionMonitorStream`), the `XmlReader` created by `SafeXml.CreateReader` (DTD policy, character checks, `MaxCharactersInDocument`), `LimitedXmlReader` (depth, attribute count, name and value lengths), `NamespaceNormalizingReader` (Strict to Transitional), and `MceXmlReader` (processed view and preservation). When invalid characters are found and recovery is enabled, the stack is rebuilt over a fresh stream of the part with character checking off and the replacement filter (FR-PKG-444).

## 7. Rendering rules

Not applicable: this chapter does not render.

## 8. Errors, limits and security

### 8.1 Limits enforced by this chapter

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-PKG-520 | `MaxInputBytes` MUST be checked against the source length (or the spooled length for non-seekable sources) before the pre-scan. | P0 | M0 | U |
| FR-PKG-521 | `MaxPackageEntries` MUST bound ZIP entries, flat OPC parts and CFB directory entries (with `MaxCfbDirectoryEntries`) before per-entry allocation. | P0 | M0 | U |
| FR-PKG-522 | `MaxEntryUncompressedBytes`, `MaxTotalUncompressedBytes` and `MaxCompressionRatio` MUST be enforced on decompressed output through `DecompressionMonitorStream`. | P0 | M0 | U |
| FR-PKG-523 | `MaxXmlPartBytes`, `MaxXmlDepth`, `MaxXmlAttributesPerElement`, `MaxXmlNameLength` and `MaxXmlAttributeValueLength` MUST be enforced by the safe XML reader stack for every XML part. | P0 | M0 | U |
| FR-PKG-524 | `MaxRelationshipsPerPart` MUST be enforced while parsing each relationships part. | P0 | M0 | U |
| FR-PKG-525 | `MaxCfbStreamBytes` MUST be enforced per CFB stream, and the number of sectors visited MUST be bounded by the file's sector count. | P0 | M1 | U |
| FR-PKG-526 | `MaxEmbeddedPackageDepth` MUST be enforced when callers open packages nested in parts or CFB streams. | P0 | M1 | U |
| FR-PKG-527 | Every limit failure MUST name the part or item being read in the exception location. | P0 | M0 | U |

Security rules: DTDs and external entities are never processed (FR-PKG-440); entry names never reach the file system (FR-PKG-036); nested packages are not opened implicitly (FR-PKG-037); external relationship targets are never dereferenced by this layer (FR-PKG-155); overlapping and inconsistent ZIP structures are rejected (FR-PKG-030 to FR-PKG-039).

### 8.2 Diagnostic codes owned by this chapter

| Code | Name | Severity | Meaning |
|---|---|---|---|
| PS0602 | NonUtf8EntryName | info | A ZIP item name was decoded as code page 437 |
| PS0603 | UnsupportedCompressionMethod | warning | A ZIP entry uses a method other than stored, Deflate or Deflate64 |
| PS0604 | EncryptedZipEntry | warning | A ZIP entry is encrypted |
| PS0605 | MultiDiskArchive | error | Spanned or split archive |
| PS0606 | CrcMismatch | warning | An entry's CRC-32 differs from the central directory |
| PS0607 | SizeMismatch | warning | An entry's decompressed size differs from the declared size |
| PS0610 | CorruptZipStructure | error | End records, central directory or entry ranges are inconsistent |
| PS0611 | OverlappingZipEntries | warning | Entries share or overlap data ranges and were made unreadable |
| PS0612 | DuplicatePartName | warning | Several items map to one part name; the first is used |
| PS0613 | InvalidPartName | warning | An item name is not a valid part name and was ignored |
| PS0615 | ZipRecovered | warning | The entry list was rebuilt from local headers |
| PS0616 | TruncatedZipEntry | warning | The final entry is truncated and was dropped |
| PS0617 | LocalHeaderMismatch | warning | Local and central headers disagree |
| PS0620 | Zip64Required | error | Zip64 is needed but `Zip64Mode.Never` was requested |
| PS0621 | PartNamePrefixConflict | warning | A part name is also the folder of other parts |
| PS0623 | MissingContentType | warning | A part has no content type; one was inferred |
| PS0624 | DuplicateContentTypeEntry | info | A duplicate `Default` or `Override` was ignored |
| PS0625 | OverrideForMissingPart | info | An `Override` names a part that does not exist |
| PS0626 | ContentTypesMissing | error | `[Content_Types].xml` is missing or unreadable (warning when recovered) |
| PS0627 | NonCanonicalContentTypes | info | `Default@Extension` with a dot or uppercase letters |
| PS0630 | DuplicateRelationshipId | warning | A duplicate relationship ID was ignored |
| PS0631 | InvalidTargetMode | warning | `TargetMode` is neither Internal nor External |
| PS0632 | InvalidRelationshipTarget | warning | An internal target does not resolve to a valid part name |
| PS0633 | DanglingRelationship | info | An internal target part does not exist; the relationship is kept |
| PS0634 | RelationshipTypeCaseMismatch | info | A relationship type matched a known type only case-insensitively |
| PS0635 | RelationshipsOfRelationshipsPart | info | A relationships part has its own relationships part, which was ignored |
| PS0636 | InvalidRelationshipsPart | warning | A relationships part has the wrong root element or namespace |
| PS0637 | InvalidInterleavedPart | warning | Interleaved pieces are incomplete or inconsistent |
| PS0640 | ForbiddenMarkupInCoreProperties | warning | Markup compatibility or a DTD in the core properties part |
| PS0650 | UndeclaredMcePrefix | warning | An MCE attribute names an undeclared prefix |
| PS0651 | MustUnderstandNotUnderstood | error | `mc:MustUnderstand` names a namespace PowerSharp does not understand |
| PS0652 | InvalidAlternateContent | warning | Malformed `mc:AlternateContent` |
| PS0653 | NonIgnorableUnknownNamespace | warning | Content in an unknown, non-ignorable namespace was preserved |
| PS0654 | AlternateContentBranchDropped | info | A branch of `mc:AlternateContent` was dropped after an edit |
| PS0660 | TransitionalOnlyContentDropped | warning | Content not allowed in Strict was omitted |
| PS0670 | CfbHeaderDeviation | info | A CFB header field deviates without preventing reading |
| PS0671 | CfbChainCorrupt | error | A CFB sector chain loops or leaves the file |
| PS0672 | CfbUnreachableEntry | info | A CFB directory entry is not reachable from the root |
| PS0673 | CfbDuplicateName | warning | Two entries in one storage share a name |
| PS0674 | CfbShortChain | warning | A CFB stream's chain is shorter than its size |
| PS0675 | CfbTruncatedSector | info | The file ends inside a sector |
| PS0676 | CfbVersion4Used | info | The writer switched to version 4 because of size |
| PS0680 | ExtensionMismatch | warning | The file-name extension contradicts the detected format |
| PS0681 | ContentTypeSignatureMismatch | info | A part's declared content type contradicts its signature |
| PS0690 | NonUtfXmlEncoding | warning | An OOXML part uses an encoding other than UTF-8 or UTF-16 |
| PS0691 | Xml11Document | warning | A part declares XML 1.1 |
| PS0692 | InvalidXmlCharactersReplaced | warning | Forbidden XML characters were replaced with U+FFFD |

## 9. Non-functional requirements

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| NFR-PKG-001 | The pre-scan of a 100,000-entry central directory MUST take under 100 ms and under 64 MB. | P1 | M1 | B |
| NFR-PKG-002 | Reading Deflate entries MUST sustain at least 300 MB/s of decompressed output per core on the reference runner of chapter 35. | P2 | M2 | B |
| NFR-PKG-003 | Verbatim copy of unchanged parts MUST run at disk speed (at least 1 GB/s from memory) and allocate under 1 MB per package. | P1 | M1 | B |
| NFR-PKG-004 | Writing in `Buffered` mode MUST keep memory within the blob budget plus 2 MB regardless of part sizes. | P0 | M1 | B |
| NFR-PKG-005 | The MCE reader MUST add under 10% to XML read time for parts without MCE markup and under 25% for parts with it. | P1 | M1 | B |
| NFR-PKG-006 | Opening a 1 GB compound file MUST read only the header, FAT, DIFAT, directory and mini FAT, and complete in under 50 ms. | P1 | M1 | B |
| NFR-PKG-007 | Format detection MUST complete in under 1 ms for local seekable inputs, excluding device latency. | P1 | M0 | B |
| NFR-PKG-008 | Parsing and comparing canonical ASCII part names MUST allocate nothing. | P2 | M0 | B |
| NFR-PKG-009 | All packaging code MUST be NativeAOT- and trim-compatible with zero warnings. | P0 | M0 | C |
| NFR-PKG-010 | Reading distinct parts of one package from several threads concurrently MUST be safe. | P0 | M2 | U |
| NFR-PKG-011 | Loading and saving a 2 GB package containing 100 MB media parts MUST stay under 256 MB peak working set with temporary files allowed. | P1 | M2 | B |

## 10. Test and acceptance

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| TR-PKG-001 | Unit tests MUST cover every requirement with fixtures built by the independent test package builder of chapter 36, not by PowerSharp's own writer. | P0 | M0 | U |
| TR-PKG-002 | Differential tests MUST compare the pre-scan and entry contents with `ZipArchive` on every corpus file and on 100,000 fuzzed archives, and every disagreement MUST be explained by a rule of this chapter. | P0 | M1 | F |
| TR-PKG-003 | Archives written by `DeterministicZipWriter` MUST be verified with `ZipArchive`, with Info-ZIP `unzip -t` on Linux CI, and for a sample set by opening them in PowerPoint on the reference runner. | P0 | M1 | C |
| TR-PKG-004 | Zip64 tests MUST cover entries above 4 GiB (sparse temporary files), more than 65,535 entries, and each `Zip64Mode`. | P0 | M1 | U |
| TR-PKG-005 | ZIP bomb tests (with chapter 05's bomb corpus) MUST cover high-ratio, overlapping, Zip64-count and nested-archive bombs and assert the limit or code. | P0 | M1 | F |
| TR-PKG-006 | Part-name tests MUST cover every syntax rule with valid and invalid examples, equivalence of case and percent-encoding variants, and ZIP item mapping of non-ASCII names. | P0 | M0 | U |
| TR-PKG-007 | Relationship tests MUST cover relative resolution (sibling, parent, root, fragment, percent-encoded characters), dangling and external targets, and ID allocation. | P0 | M0 | U |
| TR-PKG-008 | MCE tests MUST cover the ECMA-376-3 examples for Ignorable, ProcessContent, MustUnderstand and AlternateContent, nested AlternateContent, undeclared prefixes and the preservation records. | P0 | M1 | U |
| TR-PKG-009 | Round-trip tests MUST show that every corpus package saved without model changes has the same parts, content types, relationships and MCE content (semantic XML diff of chapter 36) and identical bytes for verbatim-copied parts. | P0 | M1 | R |
| TR-PKG-010 | Strict tests MUST read Strict corpus files (made by saving Transitional corpus decks as Strict in PowerPoint) and compare their package models with the Transitional originals. | P0 | M1 | R |
| TR-PKG-011 | CFB tests MUST cover versions 3 and 4, mini streams, DIFAT chains beyond 109 entries, invalid red-black trees, chain loops, unreachable entries and byte-identical rewrites; written files MUST be read back by an independent CFB reader in the test project. | P0 | M1 | U |
| TR-PKG-012 | Flat OPC tests MUST round-trip PowerPoint-written flat XML files and compare their package model with the ZIP form of the same deck. | P1 | M1 | R |
| TR-PKG-013 | Detection tests MUST cover a sample of every format and container of §6.12, truncated inputs, non-seekable streams, extension contradictions and random bytes. | P0 | M0 | U |
| TR-PKG-014 | Safe XML tests MUST show that DTDs, external entities, entity-expansion payloads and deep nesting are rejected or bounded, and that invalid-character recovery works. | P0 | M0 | U |
| TR-PKG-015 | Determinism tests MUST write the same packages on every Tier 1 RID and compare SHA-256 hashes. | P0 | M1 | U |
| TR-PKG-016 | Fuzz targets MUST exist for the ZIP pre-scan and reader, part-name parser, content-types and relationships parsers, MCE reader, CFB reader, flat OPC reader and format detector. | P0 | M1 | F |
| TR-PKG-017 | Interoperability tests MUST open written packages in PowerPoint (reference runner) and LibreOffice (headless) without repair prompts for a nightly sample set. | P1 | M2 | C |
| TR-PKG-018 | Benchmarks MUST cover NFR-PKG-001 to NFR-PKG-011. | P1 | M2 | B |

Exit criteria for E06:

1. Every M0 and M1 requirement of this chapter is implemented with ≥ 90% line coverage of `PowerSharp.Packaging`.
2. The package round-trip of the M1 corpus (TR-PKG-009) and the Strict comparison (TR-PKG-010) pass.
3. The ZIP differential tests and fuzz targets run nightly without unexplained findings.
4. Written packages pass `ZipArchive`, `unzip -t` and PowerPoint checks, and are byte-identical across Tier 1 RIDs.
5. CFB read and write pass the independent-reader tests.

## 11. Feature coverage matrix

| Aspose.Slides type | PowerSharp equivalent | Requirements | Pri | Notes |
|---|---|---|---|---|
| Export.Zip64Mode | `Zip64Mode` in `PackageWriteOptions.Zip64` | FR-PKG-058, FR-PKG-480 | P0 | Never, IfNecessary and Always map one to one |
| Export.CompressionLevel | `PackageWriteOptions.CompressionLevel` (0 to 9) | FR-PKG-055, FR-PKG-480 | P1 | No compression maps to 0 (stored entries); levels 1 to 9 map to the zlib levels |

## 12. AI surface

This chapter adds no document operations and no `ElementRef` steps; packaging is reached through save and export options and through `DeckView`.

### 12.1 DeckView

| Level | Field | Content |
|---|---|---|
| `Full` | `package.format` | Detected format, for example `Pptx` |
| `Full` | `package.conformance` | `Transitional` or `Strict` |
| `Full` | `package.parts`, `package.uncompressedBytes` | Part count and total size |
| `Full` | `package.preservedParts` | Names of parts PowerSharp keeps without modelling |
| `Full` | `package.externalRelationships` | Count of external targets (details through chapter 05's inventory) |
| `Full` | `package.signed`, `package.zip64`, `package.recovered` | Flags |

### 12.2 Save options for agents

```json
{
  "package": { "zip64": "ifNecessary", "compressionLevel": 6, "conformance": "transitional" }
}
```

| Code | Meaning | `expected` | `hint` |
|---|---|---|---|
| PSA0601 | Compression level outside 0 to 9 | 0–9 | "6 is the default; 0 stores without compression" |
| PSA0602 | `zip64: never` but the deck needs Zip64 | `ifNecessary` or `always` | "Use ifNecessary" |
| PSA0603 | Strict requested but the deck has Transitional-only content that would be dropped | `allowContentLoss: true` | Lists the content kinds |
| PSA0604 | Unknown package option or value | option names and values | nearest valid name |

### 12.3 Lint rules

| Rule | Severity | Package | Checks | Suggested fix |
|---|---|---|---|---|
| PSL0601 | info | core | Parts not reachable from the package relationships (orphans) | none; chapter 40 sanitization removes them |
| PSL0602 | info | core | The package needed structural repairs at load (PS06xx warnings; PSL2103 reports the PS21xx repairs); saving will normalize it | none |
| PSL0603 | info | core | The deck is digitally signed and has unsaved changes, so saving invalidates the signature | none |

Requirements: FR-PKG-500 to FR-PKG-502.

## 13. Open questions

1. ADR-0002 says OPC is implemented on `ZipArchive`. This chapter reads through `ZipArchive` but writes with its own deterministic writer (§3.2). Default: own writer. Decides: owner, with an ADR-0002 amendment by the lead. Tracked as D-023.
2. Conventional content types per extension (§6.5) and whether PowerPoint writes `Default` or `Override` entries for media. Default: the table as written. Decides: E06 by inspecting files saved by current PowerPoint.
3. Whether storing already-compressed media (FR-PKG-056) causes problems for any consumer. Default: store. Decides: E06 interoperability tests.
4. Default for non-ignorable unknown namespaces: preserve with a warning (lenient) or fail (ECMA-376-3 consumer conformance). Default: preserve. Decides: owner. Tracked as D-024.
5. Exact URIs of the Office extension namespaces in §6.8. Default: as listed. Decides: the epic of each owning chapter, against [MS-PPTX] and [MS-ODRAWXML].
6. Meaning and writing of `pkg:padding` and `pkg:compression` in flat OPC. Default: preserve only. Decides: E06 by observing PowerPoint output.
7. Legacy relationship-type variants for core properties (§6.6). Default: accept the listed variant. Decides: E06 corpus survey.
8. The version 3 size threshold for the automatic switch to version 4. Default: the limit stated in [MS-CFB] §2.9. Decides: E06.
9. Spec 01 §4.1 says detection sniffs at most 64 KiB; FR-PKG-401 also allows reading the archive directory for seekable inputs. Default: as FR-PKG-401. Decides: lead (01 wording). Tracked as D-114.
10. Parser differentials with Office (threat model gap G-17). FR-PKG-034 keeps the first of duplicate or case-variant entries and reports the others (PS0612), but Office may resolve duplicates, relationship edge cases and part-name variants differently, so a scanner or sanitizer built on PowerSharp can miss content that Office loads. Proposed: report every ambiguous package structure (PS0612 and the related codes of §8.2) as a finding that the security scanner of [40](40-enhancements.md) EN-11 surfaces, and add differential tests against Office on the reference runner (D-010) for duplicate names, case variants and relationship edge cases. Decides: E06 with E40.
11. Namespace table, found by T06.08.05. The `<name>` row keeps relationship-type names, but `extendedProperties` and `customProperties` are `extended-properties` and `custom-properties` in Transitional; §6.9 should state these two exceptions. The Transitional `drawingml/2006/table`, `drawingml/2006/compatibility` and `presentationml/2006/ole` URIs, used as `a:graphicData@uri` values in chapters 09, 13 and 15, have no Strict row; the consistency test exempts them by name until the table or a note settles their Strict form. Measured by T21.16.03: the Strict form of the OLE URI that PowerPoint 16.0 writes and accepts is `http://purl.oclc.org/ooxml/officeDocument/oleObject`; it refuses `http://purl.oclc.org/ooxml/presentationml/ole`. The writer uses the former and reads both.
12. Transitional-only content and payload mapping, found by T06.08.02 and T06.08.03. Besides the v, o and pvml namespaces of §6.8, the default registry also lists the office:word and office:excel VML namespaces, the legacyDiagramText relationship type and the DrawingML compatibility namespace, not yet checked against ECMA-376 Part 4. The PS0660 template has no placeholder, so the kind travels only as an argument; adding {kind} would name it. Transitional-only content nested inside a kept preserved payload is not found, and relationship types inside payload text are not mapped. The table and OLE graphicData@uri values of open question 11 still have no Strict row.
13. Package tests, found by T06.05.04 to T06.12.05. Relationship parts are compared by meaning and not by bytes, because the writer always writes them in one form. A package read from flat OPC can only be saved as flat OPC. Archives above 4 GiB are tested only when POWERSHARP_NIGHTLY is 1, with a sparse stream in memory. No workflow fetches the corpus yet, so the round trips of the corpus are skipped in CI until a step and a store exist.

