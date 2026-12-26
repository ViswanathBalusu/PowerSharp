// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using PowerSharp.Diagnostics;
using PowerSharp.Formats;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Security.Encryption;
using PowerSharp.Spreadsheet.Package;

namespace PowerSharp.Spreadsheet.Import;

/// <summary>
/// A workbook that is opened to be read: its worksheets, cells, names, tables and charts, for importing ranges and charts into a presentation (spec 31 section 3.7).
/// </summary>
/// <remarks>
/// <para>
/// Read are packages of the kinds xlsx, xlsm, xltx and xltm, encrypted ones with a password. Macros and links to other workbooks are ignored. Nothing in the workbook can be
/// changed; the workbook of a chart, which can be edited, is <see cref="ChartWorkbook"/>.
/// </para>
/// <para>
/// The parts are read when they are first needed, so a damaged worksheet or a limit is reported at the first use of its cells. All members can be used from several threads at
/// the same time. What a member returned stays valid after the workbook was disposed.
/// </para>
/// </remarks>
public sealed partial class Workbook : IDisposable
{
    private readonly Lock _gate = new();
    private readonly WorkbookOpenOptions _options;
    private readonly BlobStore _blobs;
    private readonly OperationScope _scope;
    private readonly List<IDisposable> _owned = [];
    private readonly List<WorkbookSheet> _sheets = [];
    private readonly List<DefinedName> _names = [];
    private CellStyleTable? _styles;
    private WorkbookPalette? _palette;
    private bool _disposed;

    private Workbook(WorkbookOpenOptions options, CancellationToken cancellationToken)
    {
        _options = options;
        _scope = new OperationScope(ResourceLimits.Server, options.Diagnostics.CreateReporter(), cancellation: cancellationToken);
        _blobs = new BlobStore(BlobStoreOptions.Default, _scope.Diagnostics);
        Worksheets = _sheets.AsReadOnly();
        DefinedNames = _names.AsReadOnly();
    }

    /// <summary>Gets the worksheets and the chart sheets in the order of the workbook. Dialog sheets and macro sheets are not listed.</summary>
    public IReadOnlyList<WorkbookSheet> Worksheets { get; }

    /// <summary>
    /// Gets the defined names. The built-in ones, such as <c>Print_Area</c>, have their name without the prefix <c>_xlnm.</c> of the file, and
    /// <see cref="DefinedName.LocalSheetIndex"/> is an index into <see cref="Worksheets"/>.
    /// </summary>
    public IReadOnlyList<DefinedName> DefinedNames { get; }

    /// <summary>Gets how the workbook counts days.</summary>
    public DateSystem DateSystem => Book.DateSystem;

    /// <summary>Gets the model that the view reads. It is not safe for concurrent use: read it inside <see cref="Read{T}"/>.</summary>
    internal ChartWorkbook Book { get; private set; } = null!;

    /// <summary>Gets the SHA-256 of the file as it was given, or of the text of a CSV source.</summary>
    internal string SourceHash { get; private set; } = string.Empty;

    /// <summary>Gets a value that tells whether the source is CSV text.</summary>
    internal bool IsCsv { get; private set; }

    /// <summary>Gets a value that tells whether the file was encrypted.</summary>
    internal bool WasEncrypted { get; private set; }

    /// <summary>Gets the reporter of the workbook.</summary>
    internal DiagnosticsReporter Diagnostics => _scope.Diagnostics;

    /// <summary>Gets the width of the widest digit of the default font in pixels.</summary>
    internal int DigitWidth => _options.MaximumDigitWidth ?? ColumnWidths.DefaultDigitWidth;

    /// <summary>Gets the limits.</summary>
    internal WorkbookLimits Limits => _options.Limits;

    /// <summary>Gets the operation in which the parts of the workbook are read.</summary>
    internal OperationScope Scope => _scope;

    /// <summary>Gets the fonts, fills, borders and alignments of the cell formats. Read it inside <see cref="Read{T}"/>.</summary>
    internal CellStyleTable Styles => _styles ??= CellStyleTable.Load(Book.Source);

    /// <summary>Gets the colors of the theme and the palette of the workbook. Read it inside <see cref="Read{T}"/>.</summary>
    internal WorkbookPalette Palette => _palette ??= WorkbookPalette.Load(Book.Source);

    /// <summary>Opens the workbook of a stream.</summary>
    /// <param name="stream">The stream, which is read from its position to its end and not closed.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <param name="cancellationToken">Stops the reading, also that of cells that are read later: a workbook whose token was cancelled can only be disposed.</param>
    /// <returns>The workbook, which the caller disposes.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="stream"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="stream"/> cannot be read, or an option is invalid.</exception>
    /// <exception cref="UnsupportedFormatException">The source is not a workbook, or is one of the binary formats xls and xlsb.</exception>
    /// <exception cref="CorruptDocumentException">The package is damaged or has no workbook part.</exception>
    /// <exception cref="EncryptedDocumentException">The workbook is encrypted and no password was given.</exception>
    /// <exception cref="InvalidPasswordException">The password is wrong.</exception>
    /// <exception cref="ResourceLimitExceededException">A limit is exceeded.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
#pragma warning disable RS0026 // The overloads differ in the type of the first parameter, so no call is ambiguous, and all of them are new.
    public static Workbook Open(Stream stream, WorkbookOpenOptions? options = null, CancellationToken cancellationToken = default)
#pragma warning restore RS0026
    {
        ArgumentNullException.ThrowIfNull(stream);
        return Create(options, blobs => ImportSource.FromStream(stream, blobs), cancellationToken);
    }

    /// <summary>Opens a workbook file.</summary>
    /// <param name="path">The path of the file.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <param name="cancellationToken">Stops the reading, also that of cells that are read later: a workbook whose token was cancelled can only be disposed.</param>
    /// <returns>The workbook, which the caller disposes.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="path"/> is empty, or an option is invalid.</exception>
    /// <exception cref="IOException">The file cannot be read.</exception>
    /// <exception cref="UnsupportedFormatException">The source is not a workbook, or is one of the binary formats xls and xlsb.</exception>
    /// <exception cref="CorruptDocumentException">The package is damaged or has no workbook part.</exception>
    /// <exception cref="EncryptedDocumentException">The workbook is encrypted and no password was given.</exception>
    /// <exception cref="InvalidPasswordException">The password is wrong.</exception>
    /// <exception cref="ResourceLimitExceededException">A limit is exceeded.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
#pragma warning disable RS0026 // The overloads differ in the type of the first parameter, so no call is ambiguous, and all of them are new.
    public static Workbook Open(string path, WorkbookOpenOptions? options = null, CancellationToken cancellationToken = default)
#pragma warning restore RS0026
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        return Create(options, blobs => ImportSource.FromPath(path, blobs), cancellationToken);
    }

    /// <summary>Finds a worksheet or chart sheet by its name, without regard to case.</summary>
    /// <param name="name">The name.</param>
    /// <returns>The sheet, or <see langword="null"/> when the workbook has none with the name.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
    public WorkbookSheet? FindWorksheet(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        foreach (WorkbookSheet sheet in _sheets)
        {
            if (string.Equals(sheet.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                return sheet;
            }
        }

        return null;
    }

    /// <summary>Releases the source of the workbook.</summary>
    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _scope.Dispose();
            for (int i = _owned.Count - 1; i >= 0; i--)
            {
                _owned[i].Dispose();
            }

            _blobs.Dispose();
        }
    }

    /// <summary>Runs a read of the model, one at a time.</summary>
    /// <exception cref="ObjectDisposedException">The workbook was disposed.</exception>
    internal T Read<T>(Func<T> read)
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            return read();
        }
    }

    /// <summary>Gets the sheet of the view that shows a worksheet of the model.</summary>
    internal WorkbookSheet SheetOf(Worksheet worksheet)
    {
        return _sheets.Find(sheet => ReferenceEquals(sheet.Cells, worksheet))!;
    }

    private static Workbook Create(WorkbookOpenOptions? options, Func<BlobStore, ImportSource> source, CancellationToken cancellationToken)
    {
        options ??= WorkbookOpenOptions.Default;
        options.Validate();
        var workbook = new Workbook(options, cancellationToken);
        try
        {
            workbook.Load(source(workbook._blobs));
            return workbook;
        }
        catch
        {
            workbook.Dispose();
            throw;
        }
    }

    private void Load(ImportSource source)
    {
        SourceHash = source.Sha256;
        Stream file = Own(source.OpenRead());
        bool compound = EncryptedPackageOpener.IsCompoundFile(file);
        file.Position = 0;
        if (compound)
        {
            using DecryptedPackage? decrypted = EncryptedPackageOpener.TryDecrypt(
                file, new LoadOptions { Password = _options.Password }, DocumentFormat.Unknown, _blobs, _scope);
            if (decrypted is not null)
            {
                WasEncrypted = true;
                file = Own(_blobs.Get(decrypted.Package).OpenRead());
                compound = false;
            }
        }

        bool archive = StartsWithArchive(file);
        WorkbookReadResult result = WorkbookPackageReader.Read(file, ModelOptions(), _scope);
        if (result.Workbook is not { Source: { } package } book)
        {
            throw Refuse(result, archive || compound);
        }

        package.KeepLayout = true;
        package.CellBudget = new WorkbookCellBudget(_options.Limits[WorkbookLimitKind.MaxCellsRead].Id, _options.Limits.MaxCellsRead, _scope);
        package.SharedStringLimit = _options.Limits[WorkbookLimitKind.MaxSharedStrings];
        package.StyleLimit = _options.Limits[WorkbookLimitKind.MaxStyles];
        Book = book;
        AddSheets(package);
    }

    private ChartWorkbookOptions ModelOptions()
    {
        return new ChartWorkbookOptions
        {
            Calculation = _options.RecalculateMissing ? CalculationMode.OnRefresh : CalculationMode.Manual,
            ThrowOnCircularReference = false,
        };
    }

    private void AddSheets(WorkbookPackageSource package)
    {
        // The model counts worksheets only, the view also counts chart sheets.
        var indexes = new Dictionary<int, int>();
        foreach (WorkbookSheetEntry entry in package.Sheets)
        {
            if (entry.Kind is not (WorkbookSheetKind.Worksheet or WorkbookSheetKind.ChartSheet))
            {
                continue;
            }

            Worksheet? cells = entry.WorksheetIndex >= 0 ? Book.Worksheets[entry.WorksheetIndex] : null;
            if (cells is not null)
            {
                indexes[entry.WorksheetIndex] = _sheets.Count;
            }

            _sheets.Add(new WorkbookSheet(this, _sheets.Count, entry, cells));
        }

        foreach (DefinedName name in Book.DefinedNames)
        {
            _names.Add(name with { Name = WorkbookReferences.DisplayName(name.Name), LocalSheetIndex = name.LocalSheetIndex is { } index ? indexes[index] : null });
        }
    }

    private T Own<T>(T resource)
        where T : IDisposable
    {
        _owned.Add(resource);
        return resource;
    }

    private static bool StartsWithArchive(Stream stream)
    {
        Span<byte> head = stackalloc byte[2];
        int read = stream.ReadAtLeast(head, head.Length, throwOnEndOfStream: false);
        stream.Position = 0;
        return read == 2 && head[0] == (byte)'P' && head[1] == (byte)'K';
    }

    // The reader reported PS1607 or PS1608 already; at the same place it is the same report, which is delivered once.
    private PowerSharpException Refuse(WorkbookReadResult result, bool isContainer)
    {
        DiagnosticDescriptor descriptor = DiagnosticDescriptors.WorkbookMissingOrCorrupt;
        PowerSharpException exception;
        if (result.Status == WorkbookReadStatus.NotEditable)
        {
            descriptor = DiagnosticDescriptors.WorkbookNotEditable;
            exception = new UnsupportedFormatException(descriptor.Code, "The workbook has a binary format (xls or xlsb) that is not read. Save it as xlsx first.");
        }
        else if (!isContainer || result.IsOtherDocument)
        {
            exception = new UnsupportedFormatException(descriptor.Code, "The source is not a workbook of the kinds xlsx, xlsm, xltx and xltm.");
        }
        else
        {
            exception = new CorruptDocumentException(descriptor.Code, "The package is damaged or has no workbook part that can be read.", result.Location?.PartName);
        }

        Diagnostics.ReportAndThrow(descriptor, exception, result.Location);
        return exception;
    }
}
