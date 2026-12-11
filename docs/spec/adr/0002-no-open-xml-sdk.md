# ADR-0002: Own streaming PresentationML implementation instead of the Open XML SDK

Status: Accepted (2026-11-07)

## Context

The Open XML SDK (`DocumentFormat.OpenXml`) is Microsoft-maintained and MIT-licensed, so it would arguably fit the dependency rule. But it builds a full typed DOM per part, allocates heavily, has its own model of unknown content, and is large. PowerSharp needs its own format-agnostic model (AP1), exact preservation anchors (AP2), verbatim part copy, and the same model for PPT and ODP.

## Decision

PowerSharp reads and writes PresentationML/DrawingML/ChartML/DiagramML with `XmlReader`/`XmlWriter` directly into its own model, and implements OPC on `System.IO.Compression.ZipArchive` for reading and its own deterministic ZIP writer for writing (Amendment 1, [06](../06-packaging.md)). The Open XML SDK may be used only as a test-time validator if the owner approves (it is not in the allow-list).

## Consequences

- More code to write and maintain (E21, E06).
- Full control over performance, preservation and determinism.
- Schema validation in tests uses the ECMA-376 XSDs directly ([36](../36-testing-conformance.md)).

## Alternatives considered

- Open XML SDK as the I/O layer: rejected for allocation cost, double modelling and preservation mismatch.
- `System.IO.Packaging`: rejected; it adds little over `ZipArchive` and has known performance and streaming issues for large parts.

## Amendment 1 (2026-11-07): own deterministic ZIP writer

Status: Accepted by the lead; owner confirmation tracked as D-024 (default assumed: own writer).

Reading stays on `System.IO.Compression.ZipArchive`. Writing uses PowerSharp's own ZIP writer in `PowerSharp.Packaging` ([06](../06-packaging.md) §3.2), because `ZipArchive` cannot give what deterministic output (C9) and verbatim part copy need:

- it records the host operating system in "version made by", so equal inputs produce different bytes on Windows and Unix;
- it decides on Zip64 by itself and cannot be told to write or avoid Zip64 records;
- it exposes only the coarse `CompressionLevel` values, not zlib levels;
- it cannot copy a compressed entry from one archive to another without decompressing and recompressing it.

The writer compresses with `DeflateStream` and `ZLibCompressionOptions` from the BCL and computes CRC-32 with `System.IO.Hashing` (allow-listed). No new dependency is added. Output is byte-stable for a given .NET runtime version; across runtime versions, deflate output may change with the bundled zlib implementation, so golden tests compare part contents and only same-runtime tests compare archive bytes.
