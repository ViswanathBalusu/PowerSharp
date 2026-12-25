// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using PowerSharp.Formats;
using PowerSharp.Import.Pdf.Diagnostics;
using PowerSharp.Import.Pdf.FileStructure.Repair;
using PowerSharp.Import.Pdf.Security;
using PowerSharp.Import.Pdf.Syntax;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Security;

namespace PowerSharp.Import.Pdf.FileStructure;

/// <summary>
/// Opens PDF files (spec 31 FR-IMP-032, FR-IMP-040 to FR-IMP-054, FR-IMP-080): header, cross-reference information, encryption and catalog, with one repair
/// by scanning when the file structure cannot be used.
/// </summary>
internal static class DocumentOpener
{
    /// <summary>Opens a file.</summary>
    /// <param name="file">The whole file; it must stay unchanged while the result is used.</param>
    /// <param name="password">The password of the caller, or <see langword="null"/>.</param>
    /// <param name="reporter">The reporter of the operation, which delivers what is thrown.</param>
    /// <param name="guard">The guard of the import; its aggregator receives the diagnostics.</param>
    /// <param name="limits">The limits of the import, or <see langword="null"/> for the defaults.</param>
    /// <returns>The document, which the caller disposes.</returns>
    /// <exception cref="UnsupportedFormatException">The data has neither a PDF header nor an object.</exception>
    /// <exception cref="CorruptDocumentException">The file has no catalog with a page tree, or its encryption dictionary is lost.</exception>
    /// <exception cref="EncryptedDocumentException">The document needs a password and none was given.</exception>
    /// <exception cref="InvalidPasswordException">The password is not accepted.</exception>
    /// <exception cref="FeatureNotSupportedException">The encryption is not supported (PS3117).</exception>
    /// <exception cref="ResourceLimitExceededException">The file exceeds a limit that throws.</exception>
    public static DocumentOpenResult Open(ReadOnlyMemory<byte> file, SecretValue? password, DiagnosticsReporter reporter, LimitGuard guard, PdfImportLimits? limits = null)
    {
        ArgumentNullException.ThrowIfNull(reporter);
        ArgumentNullException.ThrowIfNull(guard);
        limits ??= PdfImportLimits.Default;
        _ = guard.Check(limits[PdfLimitKind.MaxFileBytes], file.Length);
        var names = new PdfNameTable(limits, guard);
        PdfHeader? header = PdfHeader.Find(file.Span, guard.Aggregator);
        var repair = new RepairState(file, names, guard, limits);
        DocumentOpenResult? result = OpenWithSections(file, header, password, reporter, guard, limits, names, repair)
            ?? OpenRepaired(file, header, password, reporter, guard, limits, names, repair);
        if (header is null)
        {
            guard.Aggregator?.Report(DiagnosticDescriptors.PdfSyntaxRecovered);
        }

        return result;
    }

    // The file as its cross-reference sections describe it, or null when they are missing, damaged or do not lead to a catalog.
    private static DocumentOpenResult? OpenWithSections(
        ReadOnlyMemory<byte> file,
        PdfHeader? header,
        SecretValue? password,
        DiagnosticsReporter reporter,
        LimitGuard guard,
        PdfImportLimits limits,
        PdfNameTable names,
        RepairState repair)
    {
        if (!StartXrefLocator.TryFind(file.Span, limits, guard.Aggregator, out PdfStartXref start)
            || TrailerChain.TryRead(file.Span, start, names, guard, limits, XrefStreamReader.Instance, out TrailerChain? chain) != TrailerChainStatus.Read)
        {
            return null;
        }

        var store = new PdfObjectStore(file, new RelocatingLocator(chain!, repair), guard, limits, names, new ObjectStreamReader());
        if (chain!.Encrypt is not null && store.Resolve(chain.Encrypt) is not PdfDictionary)
        {
            return null;
        }

        PdfSecurity? security = SecurityHandlerFactory.Open(store, chain.Encrypt, chain.Id, password, reporter);
        if (TrailerReconstructor.IsCatalog(store, chain.Root))
        {
            return new DocumentOpenResult(store, header, chain.Root, store.Resolve(chain.Root).AsDictionary()!, chain.Info, security, repair);
        }

        security?.Dispose();
        return null;
    }

    private static DocumentOpenResult OpenRepaired(
        ReadOnlyMemory<byte> file,
        PdfHeader? header,
        SecretValue? password,
        DiagnosticsReporter reporter,
        LimitGuard guard,
        PdfImportLimits limits,
        PdfNameTable names,
        RepairState repair)
    {
        XrefRebuilder scan = repair.Scan();
        if (header is null && scan.RecoveredCount == 0)
        {
            NotPdf(reporter);
        }

        var streams = new ObjectStreamReader();
        var store = new PdfObjectStore(file, scan, guard, limits, names, streams);
        if (!TrailerReconstructor.TryFindEncrypt(scan, store, out PdfObject? encrypt))
        {
            Corrupt(reporter, "The PDF file is encrypted and its encryption dictionary is lost.");
        }

        PdfSecurity? security = SecurityHandlerFactory.Open(store, encrypt, TrailerReconstructor.FindId(scan, store), password, reporter);
        scan.AddCompressedObjects(store, streams);
        if (TrailerReconstructor.FindRoot(scan, store) is not { } root)
        {
            security?.Dispose();
            Corrupt(reporter, "The PDF file has no catalog with a page tree, also after a repair.");
            return null!;
        }

        repair.Report();
        return new DocumentOpenResult(store, header, root, store.Resolve(root).AsDictionary()!, TrailerReconstructor.FindInfo(scan, store), security, repair);
    }

    [DoesNotReturn]
    private static void Corrupt(DiagnosticsReporter reporter, string message)
    {
        DiagnosticCode code = DiagnosticDescriptors.PdfObjectMissing.Code;
        reporter.ReportAndThrow(Error(code, message), new CorruptDocumentException(code, message));
    }

    [DoesNotReturn]
    private static void NotPdf(DiagnosticsReporter reporter)
    {
        const string Message = "The data is not a PDF file: it has no header and no objects.";
        reporter.ReportAndThrow(Error(FormatErrorCodes.Read, Message), new UnsupportedFormatException(FormatErrorCodes.Read, Message));
    }

    private static Diagnostic Error(DiagnosticCode code, string message)
    {
        return new Diagnostic { Code = code, Severity = DiagnosticSeverity.Error, Category = DiagnosticCategory.SourceCorruption, Message = message };
    }
    // The sections of the file, with the scan for the entries that lead to something else.
    private sealed class RelocatingLocator(TrailerChain chain, RepairState repair) : IPdfObjectLocator
    {
        public int Size => chain.Size;

        public PdfXrefEntry GetEntry(int objectNumber)
        {
            return chain.GetEntry(objectNumber);
        }

        public bool TryRelocate(PdfReference reference, out PdfXrefEntry entry)
        {
            // The entry says that the object is stored directly, so the objects in object streams are not looked at.
            entry = repair.Scan().GetEntry(reference.ObjectNumber);
            if (entry.Kind != PdfXrefEntryKind.InUse || entry.Generation != reference.Generation)
            {
                return false;
            }

            repair.Report();
            return true;
        }
    }
}

/// <summary>The one scan that a document may cost (FR-IMP-053), and whether anything of it was used.</summary>
internal sealed class RepairState(ReadOnlyMemory<byte> file, PdfNameTable names, LimitGuard guard, PdfImportLimits limits)
{
    private XrefRebuilder? _scan;

    /// <summary>Gets a value that tells whether objects were found by the scan.</summary>
    public bool Repaired { get; private set; }

    /// <summary>Gets the number of objects found when the repair was reported.</summary>
    public int RecoveredCount { get; private set; }

    /// <summary>Scans the file, once.</summary>
    /// <returns>The result.</returns>
    public XrefRebuilder Scan()
    {
        return _scan ??= XrefRebuilder.Scan(file.Span, names, guard, limits);
    }

    /// <summary>Records that the scan is used, and reports PS3101 the first time.</summary>
    public void Report()
    {
        if (Repaired)
        {
            return;
        }

        Repaired = true;
        RecoveredCount = Scan().RecoveredCount;
        guard.Aggregator?.Report(
            DiagnosticDescriptors.PdfXrefRepaired,
            [new KeyValuePair<string, string>("objects", RecoveredCount.ToString(CultureInfo.InvariantCulture))]);
    }
}
