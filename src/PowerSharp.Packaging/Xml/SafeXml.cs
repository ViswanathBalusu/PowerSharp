// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.ComponentModel;
using System.IO;
using System.Xml;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Packaging.Xml;

/// <summary>
/// The factories of every <see cref="XmlReader"/> and <see cref="XmlWriter"/> that PowerSharp uses on document parts (spec 06 section 3.6
/// and section 6.15, FR-PKG-440 to FR-PKG-448, FR-PKG-523).
/// </summary>
/// <remarks>
/// <para>
/// A reader is the bottom of the XML reader stack of spec 06 section 6.15. From the bottom: the part stream, a byte limit of
/// <see cref="ResourceLimits.MaxXmlPartBytes"/>, the encoding policy (UTF-8 and UTF-16 as they are, other declared encodings decoded
/// leniently with PS0690, XML 1.1 read as XML 1.0 with PS0691), the <see cref="XmlReader"/> of the framework with DTDs prohibited (or
/// ignored), no resolver and character checking, and a wrapper that enforces <see cref="ResourceLimits.MaxXmlDepth"/>,
/// <see cref="ResourceLimits.MaxXmlAttributesPerElement"/>, <see cref="ResourceLimits.MaxXmlNameLength"/> and
/// <see cref="ResourceLimits.MaxXmlAttributeValueLength"/> and checks cancellation every 1,024 nodes.
/// </para>
/// <para>
/// A limit failure is a <see cref="ResourceLimitExceededException"/> with PS0511, reported through the operation's diagnostics first.
/// Malformed XML, a document type declaration under <see cref="XmlDtdPolicy.Prohibit"/> and a reference to an undeclared entity are
/// the <see cref="XmlException"/> of the framework reader; format readers turn it into their own error. Nothing is ever fetched: the
/// reader has no <see cref="XmlResolver"/>, and the library opens no file and no connection.
/// </para>
/// <para>
/// A part with characters that XML 1.0 forbids is read again with them replaced by U+FFFD and reported with PS0692 when
/// <see cref="SafeXmlReaderOptions.RecoverInvalidCharacters"/> is set and the input can be read again, which a seekable stream can
/// (FR-PKG-444, <see cref="InvalidCharacterRecovery"/>). Otherwise such a part fails with
/// <see cref="CorruptDocumentException"/>.
/// </para>
/// </remarks>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public static partial class SafeXml
{
    /// <summary>
    /// The number of characters that entity expansion may produce. The framework reads 0 as no limit, so the smallest positive value is
    /// used: with DTDs prohibited or ignored no entity can be declared, and the predefined entities and character references do not
    /// count.
    /// </summary>
    private const long MaxCharactersFromEntities = 1;

    /// <summary>Creates a safe reader over an XML part (FR-PKG-440 to FR-PKG-443, FR-PKG-445).</summary>
    /// <param name="input">The part's bytes. The reader does not close it.</param>
    /// <param name="options">The options.</param>
    /// <param name="scope">The operation, which gives the limits, the diagnostics and the cancellation.</param>
    /// <returns>A reader positioned before the first node.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="input"/> cannot be read.</exception>
    /// <exception cref="ResourceLimitExceededException">The part is longer than <see cref="ResourceLimits.MaxXmlPartBytes"/>, at the first read that sees it.</exception>
    public static XmlReader CreateReader(Stream input, SafeXmlReaderOptions options, OperationScope scope)
    {
        return CreateReader(input, options, scope, null);
    }

    /// <summary>Creates a safe reader over an XML part whose name is given for diagnostics and limit failures (FR-PKG-527).</summary>
    /// <param name="input">The part's bytes. The reader does not close it.</param>
    /// <param name="options">The options.</param>
    /// <param name="scope">The operation, which gives the limits, the diagnostics and the cancellation.</param>
    /// <param name="partName">The part name (<c>/ppt/slides/slide1.xml</c>) that diagnostics and limit failures name, or <see langword="null"/>.</param>
    /// <returns>A reader positioned before the first node.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="input"/>, <paramref name="options"/> or <paramref name="scope"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="input"/> cannot be read.</exception>
    /// <exception cref="ResourceLimitExceededException">The part is longer than <see cref="ResourceLimits.MaxXmlPartBytes"/>, at the first read that sees it.</exception>
    /// <exception cref="CorruptDocumentException">At a read: the part has a character that XML 1.0 forbids and it is not recovered (PS0692).</exception>
    public static XmlReader CreateReader(Stream input, SafeXmlReaderOptions options, OperationScope scope, string? partName)
    {
        return CreateReader(input, options, scope, partName, null, null);
    }

    /// <summary>
    /// Creates a safe reader over an XML part that shares the name table and the settings of the readers of one load and sizes its buffers to a
    /// short part (NFR-PPTX-005).
    /// </summary>
    /// <param name="input">The part's bytes. The reader does not close it.</param>
    /// <param name="options">The options.</param>
    /// <param name="scope">The operation, which gives the limits, the diagnostics and the cancellation.</param>
    /// <param name="partName">The part name (<c>/ppt/slides/slide1.xml</c>) that diagnostics and limit failures name, or <see langword="null"/>.</param>
    /// <param name="resources">What the readers of the load share, or <see langword="null"/> for a reader that shares nothing. The reader must be used on the thread that uses <paramref name="resources"/>.</param>
    /// <param name="length">
    /// How many bytes the part has, when the caller knows (the uncompressed size of a ZIP entry), or <see langword="null"/>. The framework reader
    /// allocates a byte buffer and a character buffer of 4,096 for a stream whose length it does not know and of the length for a seekable stream
    /// shorter than that, so a part that is shorter than 4,096 bytes says so and reads with buffers of its own size. The value only sizes buffers: a
    /// part that proves longer reads as it would without it, and nothing a reader reads or reports changes.
    /// </param>
    /// <returns>A reader positioned before the first node, which reads what a reader without resources reads.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="input"/>, <paramref name="options"/> or <paramref name="scope"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="input"/> cannot be read.</exception>
    /// <exception cref="ResourceLimitExceededException">The part is longer than <see cref="ResourceLimits.MaxXmlPartBytes"/>, at the first read that sees it.</exception>
    /// <exception cref="CorruptDocumentException">At a read: the part has a character that XML 1.0 forbids and it is not recovered (PS0692).</exception>
    public static XmlReader CreateReader(Stream input, SafeXmlReaderOptions options, OperationScope scope, string? partName, SafeXmlReaderResources? resources, long? length)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(scope);
        if (!input.CanRead)
        {
            throw new ArgumentException("The stream cannot be read.", nameof(input));
        }

        // A seekable input is read again from where it is now when characters have to be replaced (FR-PKG-444); another input cannot be.
        InvalidCharacterRecovery? recovery = options.RecoverInvalidCharacters && input.CanSeek
            ? InvalidCharacterRecovery.ForSeekable(input, options, scope, partName)
            : null;
        return Create(input, options, scope, partName, recovery, resources, length);
    }

    /// <summary>
    /// Creates a safe reader over an XML part that it can open again, so that a part with characters that XML 1.0 forbids is recovered
    /// whatever kind of stream the part has (FR-PKG-444, spec 06 section 6.15).
    /// </summary>
    /// <param name="open">Opens the part. It is called once now and once more when characters have to be replaced. The reader disposes every stream it returns.</param>
    /// <param name="options">The options.</param>
    /// <param name="scope">The operation, which gives the limits, the diagnostics and the cancellation.</param>
    /// <param name="partName">The part name that diagnostics and limit failures name, or <see langword="null"/>.</param>
    /// <returns>A reader positioned before the first node; disposing it disposes the streams of the part.</returns>
    /// <exception cref="ArgumentNullException">An argument other than <paramref name="partName"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="open"/> returned a stream that cannot be read.</exception>
    internal static XmlReader CreateReader(Func<Stream> open, SafeXmlReaderOptions options, OperationScope scope, string? partName)
    {
        ArgumentNullException.ThrowIfNull(open);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(scope);
        Stream first = open();
        var recovery = InvalidCharacterRecovery.ForOpener(open, first, options, scope, partName);
        try
        {
            if (!first.CanRead)
            {
                throw new ArgumentException("The stream cannot be read.", nameof(open));
            }

            return Create(first, options, scope, partName, recovery, null, null);
        }
        catch
        {
            recovery.Dispose();
            throw;
        }
    }

    private static LimitedXmlReader Create(Stream input, SafeXmlReaderOptions options, OperationScope scope, string? partName, InvalidCharacterRecovery? recovery, SafeXmlReaderResources? resources, long? length)
    {
        DiagnosticLocation? location = partName is null ? null : new DiagnosticLocation(PartName: partName);
        var limited = new LimitedReadStream(input, scope.Budget, LimitIds.MaxXmlPartBytes, location, leaveOpen: true);
        XmlEncodingPolicy.PreparedInput prepared = XmlEncodingPolicy.Prepare(limited, options, scope.Diagnostics, location, length ?? -1, pooled: true);
        XmlReaderSettings settings = resources is null ? CreateReaderSettings(options, scope.Limits) : resources.GetSettings(options, scope.Limits);
        XmlReader inner = prepared.Text is { } text ? XmlReader.Create(text, settings) : XmlReader.Create(prepared.Stream!, settings);
        return new LimitedXmlReader(inner, scope, partName, recovery, prepared.Replay);
    }

    /// <summary>The settings of the framework reader (FR-PKG-440, FR-PKG-445).</summary>
    internal static XmlReaderSettings CreateReaderSettings(SafeXmlReaderOptions options, ResourceLimits limits)
    {
        var settings = new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            MaxCharactersFromEntities = MaxCharactersFromEntities,
            MaxCharactersInDocument = limits.MaxXmlPartBytes,
            CheckCharacters = true,
            IgnoreWhitespace = false,
            IgnoreComments = false,
            IgnoreProcessingInstructions = false,
            ConformanceLevel = ConformanceLevel.Document,
            ValidationType = ValidationType.None,
            CloseInput = false,
            Async = false,
        };
        if (options.Dtd == XmlDtdPolicy.Ignore)
        {
            // PS-XML-DTD-IGNORE: only for formats whose chapter allows it (FR-PKG-440: ODF, imported HTML); the declaration is skipped
            // unprocessed, its entities stay undeclared and nothing it names is fetched.
            settings.DtdProcessing = DtdProcessing.Ignore;
        }

        return settings;
    }
}
