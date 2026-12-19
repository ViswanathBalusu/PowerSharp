// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.IO;
using System.Xml;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Ppt;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Formats.Pptx;

/// <summary>
/// The front of the PPTX reader and the exceptions of its unrecoverable failures (spec 21 sections 3.2 and 8.1, FR-PPTX-222, FR-PPTX-223): it opens the package, finds the
/// main part, checks that the main part is a presentation and builds the <see cref="CorruptDocumentException"/> and
/// <see cref="UnsupportedFormatException"/> that say where reading stopped and why.
/// </summary>
/// <remarks>
/// <para>
/// <b>What is unrecoverable.</b> Everything else in the PPTX reader is repaired and reported (the catalog of section 6.10). Five conditions are not, and each one ends the
/// load with a <see cref="CorruptDocumentException"/> that carries the part, the line or the byte offset, the reason and the registered code of the failure:
/// </para>
/// <list type="number">
/// <item><description><b>Broken ZIP structure</b>: the package layer's own failure, for example PS0610 for end records that cannot be read. <see cref="OpenPackage(Stream, PackageReadOptions, OperationScope, DocumentFormat)"/> lets it
/// through with the format on it.</description></item>
/// <item><description><b>No content types and no way to infer them</b>: PS0626 of the package layer, passed through in the same way.</description></item>
/// <item><description><b>No main part</b>: the package has no <c>officeDocument</c> relationship, the relationship is external, or its target is not a part of the package
/// (<see cref="FindMainPart"/>, <see cref="NoMainPartCode"/>).</description></item>
/// <item><description><b>A main part that is not a presentation</b>: the root element of the part is not <c>p:presentation</c> (<see cref="OpenMainPart"/>, PS2108, which section
/// 6.10 calls fatal for the main part).</description></item>
/// <item><description><b>Malformed XML in the main part</b>: the line and position of the <see cref="XmlException"/> are in the location, and the exception is the inner exception
/// (<see cref="ReadMainPart"/>, <see cref="ReadCode"/>).</description></item>
/// </list>
/// <para>
/// <b>Another kind of document</b> is not damage. A package whose main part has the content type of a word-processing document, a workbook or a diagram throws
/// <see cref="UnsupportedFormatException"/> that names the content type (<see cref="CheckMainContentType"/>, FR-PPTX-223). A main part whose content type is missing or is not
/// one of the six variants is not unsupported: dispatch by relationship type repairs it (PS2101, PS2102), and the root element decides.
/// </para>
/// <para>
/// <b>Format.</b> The exception types have no format member (spec 01 section 10), so the format that was being read travels in <see cref="Exception.Data"/> under
/// <see cref="FormatDataKey"/>, the key of <see cref="PptErrors"/>; <see cref="GetFormat"/> reads it. Before the main content type has chosen a variant it is
/// <see cref="DocumentFormat.Pptx"/>.
/// </para>
/// <para>
/// <b>Codes.</b> The registry (<c>eng/diagnostics/registry.json</c>) has no code made for a missing main part or for malformed XML in it, so these two use
/// <see cref="ReadCode"/> (PSA3102, source invalid or unsupported), as the ODF reader does; the one place to change when chapter 21 registers dedicated codes is this class.
/// Every method reports the diagnostic of the failure through the reporter of the operation before it throws (FR-DIA-112), and never reads past its buffer: all reading is
/// through the readers of chapters 05 and 06 with their limits. The content type that an <see cref="UnsupportedFormatException"/> names is cut at 128 characters, not at the 64 of
/// <see cref="MessageText.Sanitize(string?)"/>, because the content types of other documents are longer than 64 characters and naming them is the purpose of the message.
/// </para>
/// </remarks>
internal static class PptxReader
{
    /// <summary>The key of <see cref="Exception.Data"/> that holds the format of a PPTX failure (<c>PowerSharp.Format</c>), the key of <see cref="PptErrors"/>.</summary>
    internal const string FormatDataKey = PptErrors.FormatDataKey;

    // The prefixes of the content types of the main parts of other kinds of document (ECMA-376 parts 1 and 4, [MS-OE376], the Visio package format): they are listed so that
    // the exception can say "this is a document, only not a presentation". They are the media types of the main parts, not the parts that sit below them.
    private static readonly string[] s_otherDocumentPrefixes =
    [
        "application/vnd.openxmlformats-officedocument.wordprocessingml.",
        "application/vnd.openxmlformats-officedocument.spreadsheetml.",
        "application/vnd.ms-word.",
        "application/vnd.ms-excel.",
        "application/vnd.ms-visio.",
    ];

    private const int MaxContentTypeCharacters = 128;

    // The PowerPoint add-in (.ppam) is a presentation package that no variant of section 5.1 writes or reads.
    private const string PowerPointAddIn = "application/vnd.ms-powerpoint.addin.macroEnabled.main+xml";

    /// <summary>
    /// The code of a package that has no usable main part (the PS0610 of the package layer, which names a package whose structure cannot be used), the one that the ODF reader
    /// gives to a missing core part.
    /// </summary>
    internal static readonly DiagnosticCode NoMainPartCode = DiagnosticCode.Parse("PS0610", CultureInfo.InvariantCulture);

    /// <summary>The code of the other unrecoverable structures: malformed XML in the main part, and the unsupported kinds of document (PSA3102, source invalid or unsupported).</summary>
    internal static DiagnosticCode ReadCode => FormatErrorCodes.Read;

    /// <summary>Gets the format that a failure carries.</summary>
    /// <param name="exception">The exception.</param>
    /// <returns>The format that the PPTX reader recorded on the exception; otherwise <see langword="null"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="exception"/> is <see langword="null"/>.</exception>
    internal static DocumentFormat? GetFormat(Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);
        return exception.Data[FormatDataKey] is string text && Enum.TryParse(text, ignoreCase: false, out DocumentFormat format) ? format : null;
    }

    /// <summary>
    /// Records the format on an exception that came out of a lower layer (the ZIP reader, the XML reader), unless it carries a format already. It is meant for an exception
    /// filter, <c>catch (PowerSharpException e) when (PptxReader.Tag(e, format))</c>, which never catches: the result is always <see langword="false"/>, so the exception goes on
    /// unchanged apart from its <see cref="Exception.Data"/>.
    /// </summary>
    /// <param name="exception">The exception.</param>
    /// <param name="format">The format that was being read.</param>
    /// <returns>Always <see langword="false"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="exception"/> is <see langword="null"/>.</exception>
    internal static bool Tag(Exception exception, DocumentFormat format)
    {
        ArgumentNullException.ThrowIfNull(exception);
        if (!exception.Data.Contains(FormatDataKey))
        {
            exception.Data[FormatDataKey] = format.ToString();
        }

        return false;
    }

    /// <summary>
    /// Opens the package of a PPTX file. A package that cannot be opened throws the <see cref="CorruptDocumentException"/> of the package layer (PS0610 for broken ZIP
    /// structure, PS0626 for content types that are missing and cannot be inferred), which carries the part, the offset and the code (FR-PPTX-222); this method adds the format.
    /// </summary>
    /// <param name="source">The seekable stream that holds the package. It is not closed.</param>
    /// <param name="options">The read options of the package layer.</param>
    /// <param name="scope">The operation, which gives the limits, the diagnostics and the cancellation.</param>
    /// <param name="format">The format that is being read; <see cref="DocumentFormat.Pptx"/> until the main content type has chosen a variant.</param>
    /// <returns>The package, which the caller disposes.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="CorruptDocumentException">The structure of the package is broken.</exception>
    internal static OpcPackage OpenPackage(Stream source, PackageReadOptions options, OperationScope scope, DocumentFormat format = DocumentFormat.Pptx)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(scope);
        try
        {
            return OpcPackage.Open(source, options, scope);
        }
        catch (PowerSharpException exception) when (Tag(exception, format))
        {
            throw;
        }
    }

    /// <summary>Opens the package of a loaded document; exceptions name the format. See <see cref="DocumentSource.OpenPackage"/>.</summary>
    /// <param name="source">The document.</param>
    /// <param name="options">The options of the package layer.</param>
    /// <param name="scope">The operation that the streams of the package run in.</param>
    /// <param name="format">The format that is being read.</param>
    /// <returns>The package, which the caller disposes.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="CorruptDocumentException">The document is no package or is damaged beyond recovery.</exception>
    internal static OpcPackage OpenPackage(DocumentSource source, PackageReadOptions options, OperationScope scope, DocumentFormat format = DocumentFormat.Pptx)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(scope);
        try
        {
            return source.OpenPackage(options, scope);
        }
        catch (PowerSharpException exception) when (Tag(exception, format))
        {
            throw;
        }
    }

    /// <summary>
    /// Finds the main part: the target of the first package relationship of the type <c>officeDocument</c> (Transitional or Strict, section 3.1).
    /// </summary>
    /// <param name="package">The package.</param>
    /// <param name="diagnostics">The reporter of the operation.</param>
    /// <param name="format">The format that is being read.</param>
    /// <returns>The main part. Its content type and its content are not looked at.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="CorruptDocumentException">
    /// The package has no <c>officeDocument</c> relationship, the relationship is external, or its target does not name a part of the package.
    /// </exception>
    internal static OpcPart FindMainPart(OpcPackage package, DiagnosticsReporter diagnostics, DocumentFormat format = DocumentFormat.Pptx)
    {
        ArgumentNullException.ThrowIfNull(package);
        ArgumentNullException.ThrowIfNull(diagnostics);

        Relationship? found = null;
        foreach (Relationship relationship in package.Relationships)
        {
            if (PptxPartTable.TryGetByRelationshipType(relationship.Type, out PptxPartRow? row) && row.Kind == PartKind.Presentation)
            {
                found = relationship;
                break;
            }
        }

        var packageRelationships = new DiagnosticLocation(PartName: PartName.PackageRelationships.Value);
        if (found is null)
        {
            ThrowCorrupt(diagnostics, format, NoMainPartCode, "The package has no officeDocument relationship, so it has no main part.", packageRelationships);
        }

        if (found.TargetMode == TargetMode.External)
        {
            ThrowCorrupt(diagnostics, format, NoMainPartCode, "The officeDocument relationship is external, so the package has no main part.", packageRelationships);
        }

        if (!RelationshipResolver.TryResolveTarget(null, found.Target, out PartName name))
        {
            ThrowCorrupt(diagnostics, format, NoMainPartCode, "The target of the officeDocument relationship is not the name of a part of the package.", packageRelationships);
        }

        OpcPart? main = package.GetPart(name);
        if (main is null)
        {
            ThrowCorrupt(
                diagnostics,
                format,
                NoMainPartCode,
                "The main part " + MessageText.Sanitize(name.Value) + " that the officeDocument relationship names is not in the package.",
                new DiagnosticLocation(PartName: name.Value));
        }

        return main;
    }

    /// <summary>
    /// Checks the content type of the main part against the other kinds of document (FR-PPTX-223). Choosing the variant is not done here: a content type that is one of the six
    /// of section 5.1 returns its variant; a missing one or one that names no document kind returns <see langword="null"/>, and dispatch by relationship type repairs it.
    /// </summary>
    /// <param name="main">The main part.</param>
    /// <param name="diagnostics">The reporter of the operation.</param>
    /// <param name="format">The format that is being read.</param>
    /// <returns>The variant that the content type names, or <see langword="null"/> when it names none.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="UnsupportedFormatException">
    /// The content type is that of a word-processing document, a workbook or a diagram, or of the PowerPoint add-in; the message names it.
    /// </exception>
    internal static PptxVariant? CheckMainContentType(OpcPart main, DiagnosticsReporter diagnostics, DocumentFormat format = DocumentFormat.Pptx)
    {
        ArgumentNullException.ThrowIfNull(main);
        ArgumentNullException.ThrowIfNull(diagnostics);

        string contentType = main.ContentType;
        if (PptxVariants.TryGetByContentType(contentType, out PptxVariant? variant))
        {
            return variant;
        }

        ReadOnlySpan<char> mediaType = PptxVariants.MediaTypeOf(contentType);
        if (!IsOtherDocument(mediaType))
        {
            return null;
        }

        string shown = NameContentType(mediaType);
        ThrowUnsupported(
            diagnostics,
            format,
            "The package is not a presentation: its main part " + MessageText.Sanitize(main.Name.Value) + " has the content type " + shown + ".",
            new DiagnosticLocation(PartName: main.Name.Value));
        return null;
    }

    /// <summary>
    /// Chooses the format that the loaded presentation reports as <c>Presentation.SourceFormat</c> (FR-PPTX-001, FR-PPTX-004): the content decides, the extension that
    /// the caller resolved does not. A flat OPC document is <see cref="DocumentFormat.PptxFlatXml"/>; a ZIP package is the variant of its main content type; a ZIP
    /// package whose main content type names no variant (missing or generic, repaired later by dispatch, PS2101 and PS2102) keeps the variant that was asked for, or
    /// <see cref="DocumentFormat.Pptx"/> when none was. When the format that was asked for is a PPTX-family format and another one is chosen, PS2118 is reported (info).
    /// </summary>
    /// <param name="container">The container that the package was read from.</param>
    /// <param name="variant">The variant that <see cref="CheckMainContentType"/> returned, or <see langword="null"/> when the content type names none.</param>
    /// <param name="mainPartName">The name of the main part, which is the part of the PS2118 report.</param>
    /// <param name="requested">The format that the caller resolved from the file extension or from <c>LoadOptions.Format</c>; <see cref="DocumentFormat.Unknown"/> for none.</param>
    /// <param name="repairs">The repair log of the load.</param>
    /// <returns>The source format: one of the six variants or <see cref="DocumentFormat.PptxFlatXml"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="mainPartName"/> or <paramref name="repairs"/> is <see langword="null"/>.</exception>
    internal static DocumentFormat ResolveSourceFormat(
        PackageFormat container,
        PptxVariant? variant,
        string mainPartName,
        DocumentFormat requested,
        RepairLog repairs)
    {
        ArgumentNullException.ThrowIfNull(mainPartName);
        ArgumentNullException.ThrowIfNull(repairs);

        DocumentFormat source;
        if (container == PackageFormat.FlatOpc)
        {
            source = DocumentFormat.PptxFlatXml;
        }
        else if (variant is not null)
        {
            source = variant.Format;
        }
        else
        {
            source = PptxVariants.TryGetByFormat(requested, out _) ? requested : DocumentFormat.Pptx;
        }

        if (source != requested && PptxVariants.IsPptxFamily(requested))
        {
            repairs.Report(DiagnosticDescriptors.VariantMismatch, mainPartName);
        }

        return source;
    }

    /// <summary>
    /// Opens the main part and moves to its root element, which must be <c>p:presentation</c> (Strict is already translated to Transitional by the reader stack).
    /// </summary>
    /// <param name="context">The read context of the load.</param>
    /// <param name="main">The main part.</param>
    /// <param name="format">The format that is being read.</param>
    /// <returns>The reader, positioned on the root element; the caller disposes it.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="CorruptDocumentException">The part is not well-formed XML before its root element ends, or its root element is not <c>p:presentation</c> (PS2108).</exception>
    internal static PptxPartReader OpenMainPart(PptxReadContext context, OpcPart main, DocumentFormat format = DocumentFormat.Pptx)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(main);
        DiagnosticsReporter diagnostics = context.Scope.Diagnostics;

        PptxPartReader? reader = null;
        try
        {
            reader = context.OpenPart(main);
            if (reader.MoveToContent() != XmlNodeType.Element)
            {
                ThrowCorrupt(diagnostics, format, ReadCode, "The main part " + MessageText.Sanitize(main.Name.Value) + " has no root element.", reader.CurrentLocation());
            }

            if (!IsPresentationRoot(reader))
            {
                string name = MessageText.Sanitize(reader.LocalName);
                ThrowCorrupt(
                    diagnostics,
                    format,
                    DiagnosticDescriptors.UnexpectedRootElement.Code,
                    "The main part " + MessageText.Sanitize(main.Name.Value) + " is not a presentation: its root element is " + name + ", not p:presentation.",
                    reader.CurrentLocation());
            }

            return reader;
        }
        catch (XmlException exception)
        {
            reader?.Dispose();
            ThrowMalformedMainPart(diagnostics, format, main.Name.Value, exception);
            throw; // Not reached: the call above always throws. It tells the compiler that the catch block does not fall through.
        }
        catch
        {
            reader?.Dispose();
            throw;
        }
    }

    /// <summary>
    /// Reads the whole main part with a callback and turns a failure of the XML reader into the <see cref="CorruptDocumentException"/> of a main part that is not well-formed
    /// (FR-PPTX-222). The callback gets the reader on the root element, as <see cref="OpenMainPart"/> returns it.
    /// </summary>
    /// <param name="context">The read context of the load.</param>
    /// <param name="main">The main part.</param>
    /// <param name="read">The reading of the part. It reads the element it was given and may leave anything unread.</param>
    /// <param name="format">The format that is being read.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="CorruptDocumentException">As for <see cref="OpenMainPart"/>, or the part is not well-formed XML after its root element started.</exception>
    internal static void ReadMainPart(PptxReadContext context, OpcPart main, Action<PptxPartReader> read, DocumentFormat format = DocumentFormat.Pptx)
    {
        ArgumentNullException.ThrowIfNull(read);
        using PptxPartReader reader = OpenMainPart(context, main, format);
        try
        {
            read(reader);
            while (reader.Read())
            {
                // The rest of the part is read so that malformed XML anywhere in it is found, as the load would find it.
            }
        }
        catch (XmlException exception)
        {
            ThrowMalformedMainPart(context.Scope.Diagnostics, format, main.Name.Value, exception);
        }
    }

    /// <summary>
    /// Reports and throws the <see cref="CorruptDocumentException"/> of a main part that is not well-formed XML (FR-PPTX-222): the part, the line and the position are those of the
    /// <see cref="XmlException"/>, which is the inner exception. The code is <see cref="ReadCode"/>. A failure of the framework reader that has no position, such as a prohibited
    /// document type declaration, has the part and the reason but no line.
    /// </summary>
    /// <param name="diagnostics">The reporter of the operation.</param>
    /// <param name="format">The format that was being read.</param>
    /// <param name="partName">The name of the main part.</param>
    /// <param name="cause">The failure of the XML reader.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="CorruptDocumentException">Always.</exception>
    [DoesNotReturn]
    internal static void ThrowMalformedMainPart(DiagnosticsReporter diagnostics, DocumentFormat format, string partName, XmlException cause)
    {
        ArgumentNullException.ThrowIfNull(diagnostics);
        ArgumentNullException.ThrowIfNull(partName);
        ArgumentNullException.ThrowIfNull(cause);
        int? line = cause.LineNumber > 0 ? cause.LineNumber : null;
        int? column = line is not null && cause.LinePosition > 0 ? cause.LinePosition : null;
        var location = new DiagnosticLocation(PartName: partName, Line: line, Column: column);
        string where = line is { } lineNumber
            ? string.Create(CultureInfo.InvariantCulture, $" (line {lineNumber}, position {column ?? 0})")
            : string.Empty;
        ThrowCorrupt(diagnostics, format, ReadCode, "The main part " + MessageText.Sanitize(partName) + " is not well-formed XML" + where + ".", location, cause);
    }

    /// <summary>Reports and throws a <see cref="CorruptDocumentException"/> of the PPTX reader (FR-PPTX-222).</summary>
    /// <param name="diagnostics">The reporter of the operation.</param>
    /// <param name="format">The format that was being read.</param>
    /// <param name="code">The registered code of the failure.</param>
    /// <param name="reason">What is wrong with the document, in one sentence. Text taken from the document is already sanitized.</param>
    /// <param name="location">Where the problem is: the part, and the line and column or the byte offset when known.</param>
    /// <param name="inner">The exception that caused the failure, or <see langword="null"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="diagnostics"/>, <paramref name="reason"/> or <paramref name="location"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="code"/> is <c>default</c>.</exception>
    /// <exception cref="CorruptDocumentException">Always.</exception>
    [DoesNotReturn]
    internal static void ThrowCorrupt(
        DiagnosticsReporter diagnostics,
        DocumentFormat format,
        DiagnosticCode code,
        string reason,
        DiagnosticLocation location,
        Exception? inner = null)
    {
        ArgumentNullException.ThrowIfNull(diagnostics);
        ArgumentNullException.ThrowIfNull(reason);
        ArgumentNullException.ThrowIfNull(location);
        var exception = new CorruptDocumentException(code, reason, location, inner);
        exception.Data[FormatDataKey] = format.ToString();
        diagnostics.ReportAndThrow(Error(code, DiagnosticCategory.SourceCorruption, reason, location), exception);
    }

    /// <summary>
    /// Reports and throws the <see cref="UnsupportedFormatException"/> of a package whose main part is another kind of document (FR-PPTX-223). The code is <see cref="ReadCode"/>.
    /// </summary>
    /// <param name="diagnostics">The reporter of the operation.</param>
    /// <param name="format">The format that was being read.</param>
    /// <param name="message">The message, one sentence that names the content type. Text taken from the document is already sanitized.</param>
    /// <param name="location">Where it was found, or <see langword="null"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="diagnostics"/> or <paramref name="message"/> is <see langword="null"/>.</exception>
    /// <exception cref="UnsupportedFormatException">Always.</exception>
    [DoesNotReturn]
    internal static void ThrowUnsupported(DiagnosticsReporter diagnostics, DocumentFormat format, string message, DiagnosticLocation? location = null)
    {
        ArgumentNullException.ThrowIfNull(diagnostics);
        ArgumentNullException.ThrowIfNull(message);
        var exception = new UnsupportedFormatException(ReadCode, message, location);
        exception.Data[FormatDataKey] = format.ToString();
        diagnostics.ReportAndThrow(Error(ReadCode, DiagnosticCategory.Compatibility, message, location), exception);
    }

    // The content types of the main parts of other documents are longer than the 64 characters that FR-DIA-114 keeps of a document-derived value (the word-processing one has 81), and the
    // content type is the point of the message, so it is escaped as usual but cut at a larger bound.
    private static string NameContentType(ReadOnlySpan<char> mediaType)
    {
        if (mediaType.Length <= MaxContentTypeCharacters)
        {
            return MessageText.Escape(mediaType);
        }

        return MessageText.Escape(mediaType[..MaxContentTypeCharacters]) + MessageText.Ellipsis;
    }

    private static bool IsPresentationRoot(PptxPartReader reader)
    {
        return string.Equals(reader.LocalName, PptxNames.Presentation, StringComparison.Ordinal)
            && string.Equals(reader.NamespaceURI, PptxNames.PresentationMl, StringComparison.Ordinal);
    }

    private static bool IsOtherDocument(ReadOnlySpan<char> mediaType)
    {
        if (mediaType.Equals(PowerPointAddIn, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        // Only a main part: the parts below a document (styles, sheets, drawings) have content types of the same families.
        if (!mediaType.EndsWith("main+xml", StringComparison.OrdinalIgnoreCase) && !mediaType.EndsWith(".main", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        foreach (string prefix in s_otherDocumentPrefixes)
        {
            if (mediaType.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static Diagnostic Error(DiagnosticCode code, DiagnosticCategory category, string message, DiagnosticLocation? location)
    {
        return new Diagnostic
        {
            Code = code,
            Severity = DiagnosticSeverity.Error,
            Category = category,
            Message = message,
            Location = location,
        };
    }
}
