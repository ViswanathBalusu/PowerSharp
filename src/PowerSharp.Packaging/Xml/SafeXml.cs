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
    public static XmlReader CreateReader(Stream input, SafeXmlReaderOptions options, OperationScope scope, string? partName)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(scope);
        if (!input.CanRead)
        {
            throw new ArgumentException("The stream cannot be read.", nameof(input));
        }

        DiagnosticLocation? location = partName is null ? null : new DiagnosticLocation(PartName: partName);
        var limited = new LimitedReadStream(input, scope.Budget, LimitIds.MaxXmlPartBytes, location, leaveOpen: true);
        XmlEncodingPolicy.PreparedInput prepared = XmlEncodingPolicy.Prepare(limited, options, scope.Diagnostics, location);
        XmlReaderSettings settings = CreateReaderSettings(options, scope.Limits);
        XmlReader inner = prepared.Text is { } text ? XmlReader.Create(text, settings) : XmlReader.Create(prepared.Stream!, settings);
        return new LimitedXmlReader(inner, scope, partName);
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
