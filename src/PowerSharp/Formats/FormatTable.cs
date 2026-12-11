// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Formats;

/// <summary>
/// The readers and writers that the entry points of <see cref="Presentation"/> route to (spec 01 section 5, IR-ARC-007).
/// </summary>
/// <remarks>
/// <para>
/// The built-in table, <see cref="BuiltIn"/>, is two static arrays that name every reader and writer of the core
/// assembly directly; nothing is discovered by reflection, so the table is NativeAOT and trimming safe. A format epic
/// registers its reader and writer by replacing the stub entry of its formats in those arrays (E21 for the PPTX
/// family, E22 for the binary formats, E23 for the OpenDocument formats). Until then the stub of a format throws
/// <see cref="FeatureNotSupportedException"/> when it is asked to read or write.
/// </para>
/// <para>
/// A format that no entry lists, such as <see cref="DocumentFormat.Unknown"/> or <see cref="DocumentFormat.Ppt95"/>,
/// has no reader or writer: asking for one throws <see cref="UnsupportedFormatException"/>. Tests build their own
/// table with the constructor and pass it to the internal overloads of the entry points; there is no mutable static
/// state.
/// </para>
/// </remarks>
internal sealed class FormatTable
{
    private static readonly PendingFormat s_pptx = new(
        [
            DocumentFormat.Pptx, DocumentFormat.Pptm, DocumentFormat.Ppsx, DocumentFormat.Ppsm,
            DocumentFormat.Potx, DocumentFormat.Potm, DocumentFormat.PptxFlatXml,
        ],
        "E21 (spec 21)");

    private static readonly PendingFormat s_ppt = new([DocumentFormat.Ppt, DocumentFormat.Pps, DocumentFormat.Pot], "E22 (spec 22)");

    private static readonly PendingFormat s_odf = new([DocumentFormat.Odp, DocumentFormat.Otp, DocumentFormat.Fodp], "E23 (spec 23)");

    private static readonly IPresentationReader[] s_builtInReaders = [s_pptx, s_ppt, s_odf];

    private static readonly IPresentationWriter[] s_builtInWriters = [s_pptx, s_ppt, s_odf];

    // The file extensions of the native formats (spec 00 section 5, spec 21 FR-PPTX-003, spec 22, spec 23).
    private static readonly (string Extension, DocumentFormat Format)[] s_extensions =
    [
        (".pptx", DocumentFormat.Pptx), (".pptm", DocumentFormat.Pptm), (".ppsx", DocumentFormat.Ppsx),
        (".ppsm", DocumentFormat.Ppsm), (".potx", DocumentFormat.Potx), (".potm", DocumentFormat.Potm),
        (".xml", DocumentFormat.PptxFlatXml), (".ppt", DocumentFormat.Ppt), (".pps", DocumentFormat.Pps),
        (".pot", DocumentFormat.Pot), (".odp", DocumentFormat.Odp), (".otp", DocumentFormat.Otp),
        (".fodp", DocumentFormat.Fodp),
    ];

    private readonly IPresentationReader[] _readers;
    private readonly IPresentationWriter[] _writers;

    /// <summary>Initializes a table of the given readers and writers; the first entry that lists a format serves it.</summary>
    /// <param name="readers">The readers, in lookup order.</param>
    /// <param name="writers">The writers, in lookup order.</param>
    /// <exception cref="ArgumentNullException"><paramref name="readers"/>, <paramref name="writers"/> or an entry is <see langword="null"/>.</exception>
    internal FormatTable(IReadOnlyList<IPresentationReader> readers, IReadOnlyList<IPresentationWriter> writers)
    {
        ArgumentNullException.ThrowIfNull(readers);
        ArgumentNullException.ThrowIfNull(writers);
        _readers = [.. readers];
        _writers = [.. writers];
        foreach (IPresentationReader reader in _readers)
        {
            ArgumentNullException.ThrowIfNull(reader, nameof(readers));
        }

        foreach (IPresentationWriter writer in _writers)
        {
            ArgumentNullException.ThrowIfNull(writer, nameof(writers));
        }
    }

    /// <summary>Gets the table of the readers and writers built into the core assembly.</summary>
    internal static FormatTable BuiltIn { get; } = new(s_builtInReaders, s_builtInWriters);

    /// <summary>Gets the readers of the table, in lookup order.</summary>
    internal IReadOnlyList<IPresentationReader> Readers => _readers;

    /// <summary>Gets the writers of the table, in lookup order.</summary>
    internal IReadOnlyList<IPresentationWriter> Writers => _writers;

    /// <summary>
    /// Returns the native format that the extension of <paramref name="path"/> names, compared without regard to case,
    /// or <see cref="DocumentFormat.Unknown"/> when the extension names none. The file is not opened.
    /// </summary>
    /// <param name="path">The file path or name.</param>
    /// <returns>The format; <see cref="DocumentFormat.Unknown"/> for an unknown or missing extension.</returns>
    /// <remarks>
    /// <c>.xml</c> maps to <see cref="DocumentFormat.PptxFlatXml"/> (spec 21 FR-PPTX-003). <see cref="DocumentFormat.Ppt95"/>
    /// has no extension of its own; it is only found by content detection.
    /// </remarks>
    internal static DocumentFormat FromExtension(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        ReadOnlySpan<char> extension = Path.GetExtension(path.AsSpan());
        foreach ((string name, DocumentFormat format) in s_extensions)
        {
            if (extension.Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                return format;
            }
        }

        return DocumentFormat.Unknown;
    }

    /// <summary>Returns the reader of <paramref name="format"/>.</summary>
    /// <param name="format">The format to read.</param>
    /// <returns>The first reader of the table that lists the format.</returns>
    /// <exception cref="UnsupportedFormatException">No reader of the table lists the format.</exception>
    internal IPresentationReader GetReader(DocumentFormat format)
    {
        foreach (IPresentationReader reader in _readers)
        {
            if (Lists(reader.Formats, format))
            {
                return reader;
            }
        }

        throw new UnsupportedFormatException(FormatErrorCodes.Read, FormattableString.Invariant($"PowerSharp cannot read the format {format}: no reader is registered for it."));
    }

    /// <summary>Returns the writer of <paramref name="format"/>.</summary>
    /// <param name="format">The format to write.</param>
    /// <returns>The first writer of the table that lists the format.</returns>
    /// <exception cref="UnsupportedFormatException">No writer of the table lists the format.</exception>
    internal IPresentationWriter GetWriter(DocumentFormat format)
    {
        foreach (IPresentationWriter writer in _writers)
        {
            if (Lists(writer.Formats, format))
            {
                return writer;
            }
        }

        throw new UnsupportedFormatException(FormatErrorCodes.Write, FormattableString.Invariant($"PowerSharp cannot write the format {format}: no writer is registered for it."));
    }

    private static bool Lists(IReadOnlyList<DocumentFormat> formats, DocumentFormat format)
    {
        if (format == DocumentFormat.Unknown)
        {
            return false;
        }

        for (int i = 0; i < formats.Count; i++)
        {
            if (formats[i] == format)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// The stub reader and writer of a format family whose implementation has not landed yet: every read and write
    /// throws <see cref="FeatureNotSupportedException"/> naming the epic that brings it.
    /// </summary>
    private sealed class PendingFormat : IPresentationReader, IPresentationWriter
    {
        private readonly DocumentFormat[] _formats;
        private readonly string _owner;

        internal PendingFormat(DocumentFormat[] formats, string owner)
        {
            _formats = formats;
            _owner = owner;
        }

        public IReadOnlyList<DocumentFormat> Formats => _formats;

        public Presentation Read(Stream stream, DocumentFormat format, LoadOptions options)
        {
            throw NotYet("Reading", format);
        }

        public ValueTask<Presentation> ReadAsync(Stream stream, DocumentFormat format, LoadOptions options, CancellationToken cancellationToken)
        {
            return ValueTask.FromException<Presentation>(NotYet("Reading", format));
        }

        public void Write(Presentation presentation, Stream stream, DocumentFormat format, SaveOptions options)
        {
            throw NotYet("Writing", format);
        }

        public ValueTask WriteAsync(Presentation presentation, Stream stream, DocumentFormat format, SaveOptions options, CancellationToken cancellationToken)
        {
            return ValueTask.FromException(NotYet("Writing", format));
        }

        private FeatureNotSupportedException NotYet(string operation, DocumentFormat format)
        {
            return new FeatureNotSupportedException(
                operation == "Reading" ? FormatErrorCodes.Read : FormatErrorCodes.Write,
                FormattableString.Invariant(
                $"{operation} the format {format} is not implemented yet; its reader and writer are registered by {_owner}."));
        }
    }
}
