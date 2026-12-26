// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Text;
using System.Threading;
using PowerSharp.Formats;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Spreadsheet.Import;

/// <content>Workbooks of CSV text.</content>
public sealed partial class Workbook
{
    /// <summary>
    /// Reads CSV text into a workbook with one worksheet. The text follows RFC 4180: fields in quotation marks may have delimiters, line breaks and doubled quotation marks.
    /// A field that is a number of <see cref="CsvOptions.Culture"/> becomes a number, except a code with zeros in front and a number with more digits than a cell holds.
    /// </summary>
    /// <param name="csv">The text, which is read to its end and not closed.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <param name="cancellationToken">Stops the reading, also that of cells that are read later: a workbook whose token was cancelled can only be disposed.</param>
    /// <returns>The workbook, which the caller disposes.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="csv"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">An option is invalid.</exception>
    /// <exception cref="CorruptDocumentException">A quoted field has no end.</exception>
    /// <exception cref="ResourceLimitExceededException">The text has more cells than <see cref="WorkbookLimits.MaxCellsRead"/>, or is too long.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
#pragma warning disable RS0026 // The overloads differ in the type of the first parameter, so no call is ambiguous, and all of them are new.
    public static Workbook FromCsv(TextReader csv, CsvOptions? options = null, CancellationToken cancellationToken = default)
#pragma warning restore RS0026
    {
        ArgumentNullException.ThrowIfNull(csv);
        return CreateFromCsv(options, workbook =>
        {
            string text = workbook.ReadText(csv);
            workbook.SourceHash = ImportSource.FromMemory(Encoding.UTF8.GetBytes(text), workbook._blobs).Sha256;
            return text;
        }, cancellationToken);
    }

    /// <summary>
    /// Reads a CSV file into a workbook with one worksheet, as <see cref="FromCsv(TextReader, CsvOptions?, CancellationToken)"/> does. A byte order mark tells the encoding; without one the file is
    /// UTF-8.
    /// </summary>
    /// <param name="csv">The file, which is read from its position to its end and not closed.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <param name="cancellationToken">Stops the reading, also that of cells that are read later: a workbook whose token was cancelled can only be disposed.</param>
    /// <returns>The workbook, which the caller disposes.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="csv"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">An option is invalid.</exception>
    /// <exception cref="CorruptDocumentException">A quoted field has no end.</exception>
    /// <exception cref="ResourceLimitExceededException">The text has more cells than <see cref="WorkbookLimits.MaxCellsRead"/>, or is too long.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
#pragma warning disable RS0026 // The overloads differ in the type of the first parameter, so no call is ambiguous, and all of them are new.
    public static Workbook FromCsv(Stream csv, CsvOptions? options = null, CancellationToken cancellationToken = default)
#pragma warning restore RS0026
    {
        ArgumentNullException.ThrowIfNull(csv);
        return CreateFromCsv(options, workbook =>
        {
            var source = ImportSource.FromStream(csv, workbook._blobs);
            workbook.SourceHash = source.Sha256;
            using var reader = new StreamReader(source.OpenRead(), Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
            return workbook.ReadText(reader);
        }, cancellationToken);
    }

    private static Workbook CreateFromCsv(CsvOptions? options, Func<Workbook, string> read, CancellationToken cancellationToken)
    {
        options ??= CsvOptions.Default;
        options.Validate();
        var workbook = new Workbook(new WorkbookOpenOptions { Limits = options.Limits, Diagnostics = options.Diagnostics }, cancellationToken) { IsCsv = true };
        try
        {
            string text = read(workbook);
            workbook.Book = new ChartWorkbook(workbook.ModelOptions());
            CsvReader.Read(text, options, workbook.Book, options.Limits, workbook.Diagnostics);
            workbook._sheets.Add(new WorkbookSheet(workbook, 0, null, workbook.Book.Worksheets[0]));
            return workbook;
        }
        catch
        {
            workbook.Dispose();
            throw;
        }
    }

    private string ReadText(TextReader reader)
    {
        var text = new StringBuilder();
        char[] buffer = new char[4_096];
        long most = _scope.Limits.MaxInputBytes;
        int read;
        while ((read = reader.Read(buffer, 0, buffer.Length)) > 0)
        {
            _scope.Cancellation.ThrowIfCancellationRequested();
            text.Append(buffer, 0, read);
            if (text.Length > most)
            {
                Diagnostics.ThrowLimitExceeded(LimitIds.MaxInputBytes, most, text.Length);
            }
        }

        return text.ToString();
    }
}
