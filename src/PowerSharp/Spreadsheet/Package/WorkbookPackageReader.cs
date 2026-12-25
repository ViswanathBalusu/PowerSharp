// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.IO;
using System.Xml;
using PowerSharp.Diagnostics;
using PowerSharp.Packaging.Cfb;
using PowerSharp.Packaging.Namespaces;
using PowerSharp.Packaging.Opc;
using PowerSharp.Packaging.Xml;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Spreadsheet.Package;

/// <summary>
/// Opens the workbook behind a chart, or a standalone workbook of the import, and reads the workbook part (spec 16 FR-CHM-270, FR-CHM-271,
/// SR-CHM-120, section 5.13): it classifies the container, finds the workbook part through the <c>officeDocument</c> relationship, maps the sheets,
/// the date system and the defined names, and leaves every worksheet, the shared strings, the styles and the tables in the package until they are
/// first needed.
/// </summary>
/// <remarks>
/// <para>
/// <b>Containers.</b> An OOXML package is opened as it is (Transitional or Strict; Strict namespaces are read through
/// <see cref="NamespaceNormalizingReader"/> and Strict relationship types through the option of the package reader). A compound file is opened
/// as one: a <c>Package</c> stream is read as the OOXML workbook (the OLE embedding of Excel), a <c>Workbook</c> or <c>Book</c> stream is legacy
/// BIFF, and an <c>EncryptedPackage</c> stream is an encrypted workbook. Xlsb, legacy BIFF and encrypted workbooks are recognized, reported with
/// PS1608 and not read; the caller recovers the chart data from its caches.
/// </para>
/// <para>
/// <b>Damage and limits.</b> A workbook that is missing, damaged or not a workbook is reported with PS1607 and gives
/// <see cref="WorkbookReadStatus.Unreadable"/>, so that the chart degrades to its caches (FR-CHM-906). A limit of the package, of the XML parts or of
/// the compound file, and <see cref="ChartWorkbookOptions.MaxCells"/> (through <see cref="WorkbookPackageSource.CellBudget"/>), throws
/// <see cref="ResourceLimitExceededException"/> and is never turned into a diagnostic.
/// </para>
/// <para>
/// <b>Lifetime.</b> The workbook keeps the package open to read worksheets on first access. Everything the reader opened is registered with the
/// operation scope and is released when the scope ends; a stream that the caller passes in stays the caller's and must stay open and unchanged as
/// long as the workbook is used.
/// </para>
/// </remarks>
internal static class WorkbookPackageReader
{
    private const string Transitional = OoxmlNamespaces.TransitionalRelationshipTypePrefix;
    private const string OfficeDocumentType = Transitional + "officeDocument";
    private const string WorksheetType = Transitional + "worksheet";
    private const string ChartsheetType = Transitional + "chartsheet";
    private const string DialogsheetType = Transitional + "dialogsheet";
    private const string MacroSheetType = Transitional + "xlMacrosheet";
    private const string IntlMacroSheetType = Transitional + "xlIntlMacrosheet";

    private static readonly PackageReadOptions s_packageOptions = new() { NormalizeStrictRelationshipTypes = true };

    /// <summary>Reads the workbook that a blob holds: the embedded workbook of a chart (FR-CHM-270).</summary>
    /// <param name="source">The blob of the workbook, as the blob store of the presentation hands it out.</param>
    /// <param name="options">The workbook options of the load.</param>
    /// <param name="scope">The operation that the lazy reads of the workbook run in; it must stay open as long as the workbook is used.</param>
    /// <returns>The result.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ObjectDisposedException">The scope has ended.</exception>
    /// <exception cref="ResourceLimitExceededException">A limit of the package, an XML part or the compound file is exceeded (PS0511).</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    internal static WorkbookReadResult Read(IBlobSource source, ChartWorkbookOptions options, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(scope);
        ObjectDisposedException.ThrowIf(scope.IsClosed, scope);
        return ReadCore(source.OpenRead(), ownsStream: true, options, scope);
    }

    /// <summary>Reads a standalone workbook from a stream, for the workbook view of the import (FR-CHM-270, spec 31).</summary>
    /// <param name="stream">A readable, seekable stream that holds the whole workbook from offset 0. The reader does not close it, and it must stay open as long as the workbook is used.</param>
    /// <param name="options">The workbook options.</param>
    /// <param name="scope">The operation that the lazy reads of the workbook run in; it must stay open as long as the workbook is used.</param>
    /// <param name="owner">The element that has the workbook in the file around it, for the report that the workbook cannot be read, or <see langword="null"/>.</param>
    /// <returns>The result.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="stream"/> cannot be read or sought.</exception>
    /// <exception cref="ObjectDisposedException">The scope has ended.</exception>
    /// <exception cref="ResourceLimitExceededException">A limit of the package, an XML part or the compound file is exceeded (PS0511).</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    internal static WorkbookReadResult Read(Stream stream, ChartWorkbookOptions options, OperationScope scope, DiagnosticLocation? owner = null)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(scope);
        if (!stream.CanRead || !stream.CanSeek)
        {
            throw new ArgumentException("The workbook stream must be readable and seekable.", nameof(stream));
        }

        ObjectDisposedException.ThrowIf(scope.IsClosed, scope);
        return ReadCore(stream, ownsStream: false, options, scope, owner);
    }

    private static WorkbookReadResult ReadCore(Stream stream, bool ownsStream, ChartWorkbookOptions options, OperationScope scope, DiagnosticLocation? owner = null)
    {
        var holder = new WorkbookPackageSource(scope) { OriginalStream = stream, Owner = owner };
        if (ownsStream)
        {
            holder.Own(stream);
        }

        try
        {
            scope.Cancellation.ThrowIfCancellationRequested();
            WorkbookReadResult result = Open(stream, holder, options, scope);
            if (result.Status == WorkbookReadStatus.Loaded)
            {
                scope.Register(holder);
            }
            else
            {
                holder.Dispose();
            }

            return result;
        }
        catch
        {
            holder.Dispose();
            throw;
        }
    }

    private static WorkbookReadResult Open(Stream stream, WorkbookPackageSource holder, ChartWorkbookOptions options, OperationScope scope)
    {
        Span<byte> prefix = stackalloc byte[8];
        stream.Position = 0;
        int count = stream.ReadAtLeast(prefix, prefix.Length, throwOnEndOfStream: false);
        stream.Position = 0;
        return count == prefix.Length && WorkbookFormatDetector.IsCompoundFile(prefix)
            ? OpenCompoundFile(stream, holder, options, scope)
            : OpenPackage(stream, holder, options, scope);
    }

    private static WorkbookReadResult OpenCompoundFile(Stream stream, WorkbookPackageSource holder, ChartWorkbookOptions options, OperationScope scope)
    {
        CompoundFile file;
        try
        {
            file = CompoundFile.Open(stream, scope);
        }
        catch (Exception exception) when (IsDamage(exception))
        {
            return Unreadable(holder, WorkbookFormat.Unknown, null);
        }

        holder.Own(file);
        switch (WorkbookFormatDetector.Classify(file))
        {
            case CompoundWorkbookKind.OoxmlPackage:
                return OpenWrappedPackage(file, holder, options, scope);
            case CompoundWorkbookKind.LegacyBiff:
                return NotEditable(holder, WorkbookFormat.LegacyBiff, null);
            case CompoundWorkbookKind.Encrypted:
                return NotEditable(holder, WorkbookFormat.Unknown, null);
            default:
                return Unreadable(holder, WorkbookFormat.Unknown, null);
        }
    }

    // The Package stream of an OLE embedding holds the OOXML workbook as a package of its own.
    private static WorkbookReadResult OpenWrappedPackage(CompoundFile file, WorkbookPackageSource holder, ChartWorkbookOptions options, OperationScope scope)
    {
        Stream inner;
        try
        {
            inner = file.Root.GetStream(WorkbookFormatDetector.PackageStreamName)!.OpenRead();
        }
        catch (Exception exception) when (IsDamage(exception))
        {
            return Unreadable(holder, WorkbookFormat.Unknown, null);
        }

        holder.Own(inner);
        holder.IsWrapped = true;
        return OpenPackage(inner, holder, options, scope);
    }

    private static WorkbookReadResult OpenPackage(Stream stream, WorkbookPackageSource holder, ChartWorkbookOptions options, OperationScope scope)
    {
        OpcPackage package;
        try
        {
            package = OpcPackage.Open(stream, s_packageOptions, scope);
        }
        catch (Exception exception) when (IsDamage(exception))
        {
            return Unreadable(holder, WorkbookFormat.Unknown, null);
        }

        holder.Own(package);
        holder.Package = package;
        OpcPart? part = FindWorkbookPart(package);
        if (part is null)
        {
            return Unreadable(holder, WorkbookFormat.Unknown, null);
        }

        string partName = part.Name.Value;
        WorkbookFormat format = WorkbookFormatDetector.Classify(part.ContentType);
        if (format == WorkbookFormat.Xlsb)
        {
            return NotEditable(holder, format, partName);
        }

        if (format == WorkbookFormat.Unknown)
        {
            return Unreadable(holder, format, partName) with { IsOtherDocument = true };
        }

        WorkbookPartData? data;
        try
        {
            using Stream partStream = part.OpenRead();
            using XmlReader reader = new NamespaceNormalizingReader(SafeXml.CreateReader(partStream, SafeXmlReaderOptions.Default, scope, partName));
            data = WorkbookPartReader.Read(reader, scope.Diagnostics, partName);
        }
        catch (Exception exception) when (exception is XmlException || IsDamage(exception))
        {
            return Unreadable(holder, format, partName);
        }

        if (data is null)
        {
            return Unreadable(holder, format, partName);
        }

        holder.Format = format;
        holder.IsStrict = package.Conformance == ConformanceClass.Strict;
        holder.WorkbookPart = part;
        holder.CellBudget = new WorkbookCellBudget(options, scope);
        holder.FormatCulture = options.FormatCulture;
        holder.PackageStream = stream;
        ChartWorkbook workbook = Build(data, part, holder, options, scope);
        workbook.Source = holder;

        // Every later edit is recorded, so that the writer can tell an unmodified workbook from an edited one (FR-CHM-280, FR-CHM-281).
        var changes = new WorkbookChangeTracker(workbook);
        workbook.AddChangeListener(changes);
        holder.Changes = changes;
        return new WorkbookReadResult(format, WorkbookReadStatus.Loaded, workbook);
    }

    private static OpcPart? FindWorkbookPart(OpcPackage package)
    {
        foreach (Relationship relationship in package.Relationships.GetByType(OfficeDocumentType))
        {
            if (relationship.TargetMode == TargetMode.Internal && relationship.ResolvedTarget is { } target)
            {
                return package.GetPart(target);
            }
        }

        return null;
    }

    private static ChartWorkbook Build(WorkbookPartData data, OpcPart part, WorkbookPackageSource holder, ChartWorkbookOptions options, OperationScope scope)
    {
        string partName = part.Name.Value;
        DiagnosticsReporter diagnostics = scope.Diagnostics;
        var workbook = new ChartWorkbook(options)
        {
            DateSystem = data.Date1904 ? DateSystem.Excel1904 : DateSystem.Excel1900,

            // TODAY and NOW read the clock of the load operation unless a recalculation names one (spec 16 section 6.12.6).
            TimeProvider = scope.TimeProvider,
        };

        for (int i = 0; i < data.Sheets.Count; i++)
        {
            RawWorkbookSheet raw = data.Sheets[i];
            Relationship? relationship = raw.RelationshipId is null ? null : part.Relationships.GetById(raw.RelationshipId);
            PartName? target = relationship is { TargetMode: TargetMode.Internal } ? relationship.ResolvedTarget : null;
            WorkbookSheetKind kind = target is null ? WorkbookSheetKind.Unknown : KindOf(relationship!.Type);
            if (target is null)
            {
                diagnostics.Report(
                    DiagnosticDescriptors.WorkbookMissingOrCorrupt,
                    new DiagnosticLocation(PartName: partName, XmlPath: "/x:workbook/x:sheets/x:sheet[" + (i + 1).ToString(CultureInfo.InvariantCulture) + "]"),
                    deduplicationKey: "sheet-" + i.ToString(CultureInfo.InvariantCulture));
            }

            if (raw.Name.Length == 0)
            {
                kind = WorkbookSheetKind.Unknown;
            }

            Worksheet? worksheet = kind == WorkbookSheetKind.Worksheet ? workbook.AppendWorksheet(raw.Name) : null;
            var entry = new WorkbookSheetEntry(raw.Name, raw.SheetId, raw.State, kind, raw.RelationshipId, target, worksheet?.Index ?? -1);
            holder.AddSheet(entry);

            // The cells stay in the package until the worksheet is first used (FR-CHM-270).
            worksheet?.MarkPending(holder, entry);
        }

        foreach (RawDefinedName raw in data.DefinedNames)
        {
            int? scopeIndex = null;
            if (raw.LocalSheetId is { } localSheetId)
            {
                if (localSheetId >= holder.Sheets.Count)
                {
                    diagnostics.Report(
                        DiagnosticDescriptors.InvalidChartValue,
                        new DiagnosticLocation(PartName: partName, XmlPath: "/x:workbook/x:definedNames/x:definedName/@localSheetId"),
                        deduplicationKey: "localSheetId-range");
                    continue;
                }

                // The index counts every sheet; a name that is scoped to a chart, dialog or macro sheet has no worksheet to belong to.
                int worksheetIndex = holder.Sheets[localSheetId].WorksheetIndex;
                if (worksheetIndex < 0)
                {
                    continue;
                }

                scopeIndex = worksheetIndex;
            }

            workbook.AppendDefinedName(new DefinedName(raw.Name, raw.Formula, scopeIndex, raw.Hidden) { IsMacro = raw.Macro });
        }

        if (data.Iterate)
        {
            diagnostics.Report(
                DiagnosticDescriptors.IterativeCalculationIgnored,
                new DiagnosticLocation(PartName: partName, XmlPath: "/x:workbook/x:calcPr/@iterate"),
                deduplicationKey: "iterate");
        }

        return workbook;
    }

    private static WorkbookSheetKind KindOf(string relationshipType)
    {
        return relationshipType switch
        {
            WorksheetType => WorkbookSheetKind.Worksheet,
            ChartsheetType => WorkbookSheetKind.ChartSheet,
            DialogsheetType => WorkbookSheetKind.DialogSheet,
            MacroSheetType or IntlMacroSheetType => WorkbookSheetKind.MacroSheet,
            _ => WorkbookSheetKind.Unknown,
        };
    }

    // What a damaged container looks like to the readers below: a corrupt archive or compound file, or a spanned archive.
    internal static bool IsDamage(Exception exception)
    {
        return exception is CorruptDocumentException or UnsupportedFormatException;
    }

    private static WorkbookReadResult Unreadable(WorkbookPackageSource holder, WorkbookFormat format, string? partName)
    {
        DiagnosticLocation? location = holder.Owner ?? (partName is null ? null : new DiagnosticLocation(PartName: partName));
        holder.Scope.Diagnostics.Report(DiagnosticDescriptors.WorkbookMissingOrCorrupt, location);
        return new WorkbookReadResult(format, WorkbookReadStatus.Unreadable, null) { Location = location };
    }

    private static WorkbookReadResult NotEditable(WorkbookPackageSource holder, WorkbookFormat format, string? partName)
    {
        DiagnosticLocation? location = holder.Owner ?? (partName is null ? null : new DiagnosticLocation(PartName: partName));
        holder.Scope.Diagnostics.Report(DiagnosticDescriptors.WorkbookNotEditable, location);
        return new WorkbookReadResult(format, WorkbookReadStatus.NotEditable, null) { Location = location };
    }
}
