// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.Formats.Conversion;
using PowerSharp.Formats.Pptx;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Sanitization;

namespace PowerSharp.SecurityScanning.Checks;

/// <summary>The checks of embedded fonts and of the parts of the file (T40.26.06): what the license of a font forbids, oversized parts, and what the load repaired, dropped or refused.</summary>
internal static class PackageHealthChecks
{
    private const int EotFsType = 32;
    private const int Os2FsType = 8;
    private const int MaxFontTables = 512;

    // OpenType OS/2 fsType: the usage permissions are bits 1 to 3, of which the least restrictive one applies.
    private const int RestrictedEmbedding = 0x0002;
    private const int UsageMask = 0x000E;

    internal static void FindRestrictedFonts(ScanContext context)
    {
        foreach (EmbeddedFont font in context.Presentation.EmbeddedFontList)
        {
            context.CancellationToken.ThrowIfCancellationRequested();
            string[] parts = [.. font.PartNames.OfType<string>()];
            int restricted = 0;
            bool isUnknown = false;
            foreach (IBlobSource face in new[] { font.Regular, font.Bold, font.Italic, font.BoldItalic }.OfType<IBlobSource>())
            {
                int? permissions = font.Format == EmbeddedFontFormat.Obfuscated ? null : ReadFsType(face);
                isUnknown |= permissions is null;
                restricted += (permissions & UsageMask) == RestrictedEmbedding ? 1 : 0;
            }

            if (restricted > 0)
            {
                context.Findings.Add(new SecurityFinding(
                    SecurityCheck.EmbeddedFonts,
                    ScanContext.RulePrefix + "restrictedFont",
                    DiagnosticSeverity.Warning,
                    "The license of an embedded font does not allow embedding (OS/2 fsType). Faces: " + restricted.ToString(CultureInfo.InvariantCulture) + ".",
                    [ElementRef.Deck],
                    parts,
                    SanitizeCategory.EmbeddedFonts,
                    null,
                    new LintValue("typeface", font.Typeface),
                    new LintValue("faces", restricted)));
            }

            if (isUnknown)
            {
                context.Gaps.Add(new SecurityScanGap(SecurityCheck.EmbeddedFonts, "The embedding permissions of a font face cannot be read.", [ElementRef.Deck], parts));
            }
        }
    }

    internal static void FindUnhealthyParts(ScanContext context)
    {
        Presentation presentation = context.Presentation;
        if (presentation.SourcePackage is { } source)
        {
            foreach (OpcPart part in source.Package.Parts)
            {
                if (part.Length is { } length && length > context.Options.MaxPartBytes)
                {
                    context.Findings.Add(new SecurityFinding(
                        SecurityCheck.PackageHealth,
                        ScanContext.RulePrefix + "oversizedPart",
                        DiagnosticSeverity.Warning,
                        string.Create(CultureInfo.InvariantCulture, $"A part has {length} bytes, more than the limit of {context.Options.MaxPartBytes}."),
                        null,
                        [part.Name.Value],
                        null,
                        null,
                        new LintValue("bytes", length),
                        new LintValue("maxPartBytes", context.Options.MaxPartBytes)));
                }
            }
        }

        // A repair knows its part; the summary of the diagnostics has the first place of each code.
        var repaired = new HashSet<string>(StringComparer.Ordinal);
        foreach (LoadRepair repair in presentation.LoadReport.Repairs)
        {
            _ = repaired.Add(repair.Code.Value);
            AddMalformed(context, repair.Code.Value, repair.Severity, "The load repaired a part (" + repair.Code.Value + ").", repair.PartName, repair.Occurrences);
        }

        foreach (DiagnosticSummaryEntry entry in presentation.LoadDiagnostics.Entries)
        {
            if (entry.First.Category is DiagnosticCategory.SourceCorruption or DiagnosticCategory.Security or DiagnosticCategory.Limits && !repaired.Contains(entry.Code.Value))
            {
                AddMalformed(context, entry.Code.Value, entry.Severity, "The load reported " + entry.Code.Value + ".", entry.First.Location?.PartName, entry.Count);
            }
        }

        foreach (IGrouping<string, ConversionLoss> losses in presentation.LoadReport.Conversion.Losses.GroupBy(static loss => loss.Code, StringComparer.Ordinal))
        {
            int count = losses.Sum(static loss => loss.Occurrences);
            context.Findings.Add(new SecurityFinding(
                SecurityCheck.PackageHealth,
                ScanContext.RulePrefix + "changedContent",
                DiagnosticSeverity.Info,
                "The load of the file changed or dropped content (" + losses.Key + "), which was not examined.",
                losses.Select(static loss => loss.Target).OfType<ElementRef>(),
                null,
                null,
                losses.Key,
                new LintValue("count", count)));
        }
    }

    private static void AddMalformed(ScanContext context, string code, DiagnosticSeverity severity, string message, string? partName, int count)
    {
        context.Findings.Add(new SecurityFinding(
            SecurityCheck.PackageHealth,
            ScanContext.RulePrefix + "malformedPart",
            severity == DiagnosticSeverity.Info ? DiagnosticSeverity.Info : DiagnosticSeverity.Warning,
            message,
            null,
            string.IsNullOrEmpty(partName) ? null : [partName],
            null,
            code,
            new LintValue("count", count)));
    }

    // The permissions of a face from the header of an EOT file or the OS/2 table of an sfnt font, or null when they cannot be read.
    private static int? ReadFsType(IBlobSource face)
    {
        try
        {
            using Stream stream = face.OpenRead();
            Span<byte> head = stackalloc byte[36];
            if (stream.ReadAtLeast(head, head.Length, throwOnEndOfStream: false) < head.Length)
            {
                return null;
            }

            if (head[34] == 0x4C && head[35] == 0x50)
            {
                return BinaryPrimitives.ReadUInt16LittleEndian(head[EotFsType..]);
            }

            if (!stream.CanSeek)
            {
                return null;
            }

            long directory = 0;
            uint tag = BinaryPrimitives.ReadUInt32BigEndian(head);
            if (tag == 0x74746366)
            {
                // A collection: the first font stands for it.
                directory = BinaryPrimitives.ReadUInt32BigEndian(head[12..]);
                stream.Position = directory;
                stream.ReadExactly(head[..12]);
                tag = BinaryPrimitives.ReadUInt32BigEndian(head);
            }

            if (tag is not (0x00010000 or 0x4F54544F or 0x74727565))
            {
                return null;
            }

            int tables = BinaryPrimitives.ReadUInt16BigEndian(head[4..]);
            Span<byte> record = stackalloc byte[16];
            stream.Position = directory + 12;
            for (int i = 0; i < Math.Min(tables, MaxFontTables); i++)
            {
                stream.ReadExactly(record);
                if (record.StartsWith("OS/2"u8))
                {
                    stream.Position = BinaryPrimitives.ReadUInt32BigEndian(record[8..]) + Os2FsType;
                    stream.ReadExactly(record[..2]);
                    return BinaryPrimitives.ReadUInt16BigEndian(record);
                }
            }

            return null;
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or PowerSharpException)
        {
            return null;
        }
    }
}
