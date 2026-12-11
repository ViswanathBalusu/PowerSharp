// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Text;
using System.Xml;

namespace PowerSharp.Packaging.Xml;

/// <summary>The writer factory of <see cref="SafeXml"/> (FR-PKG-446 to FR-PKG-448).</summary>
public static partial class SafeXml
{
    private static readonly UTF8Encoding s_utf8WithoutBom = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    private static ReadOnlySpan<byte> StandaloneDeclaration => "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\r\n"u8;

    private static ReadOnlySpan<byte> PlainDeclaration => "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\r\n"u8;

    /// <summary>Creates a deterministic writer for an XML part (FR-PKG-446 to FR-PKG-448).</summary>
    /// <param name="output">The stream that receives the part. The writer does not close it.</param>
    /// <param name="options">The options.</param>
    /// <returns>A writer at the start of the document. Dispose or flush it before using <paramref name="output"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="output"/> or <paramref name="options"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="output"/> cannot be written.</exception>
    /// <remarks>
    /// <para>
    /// The output is UTF-8 without a byte order mark. With <see cref="SafeXmlWriterOptions.WriteDeclaration"/> it starts with
    /// <c>&lt;?xml version="1.0" encoding="UTF-8" standalone="yes"?&gt;</c> and CRLF, written at once (calling
    /// <see cref="XmlWriter.WriteStartDocument()"/> adds nothing). Nothing is indented. Carriage returns, line feeds and tabs in attribute
    /// values, and carriage returns in text, are written as character references, so that a reader gets them back unchanged; a line feed
    /// in text is written as it is, whatever the platform.
    /// </para>
    /// <para>
    /// A character that XML 1.0 forbids (U+0000 to U+001F other than tab, line feed and carriage return, U+FFFE, U+FFFF, an unpaired
    /// surrogate) makes the writer throw <see cref="ArgumentException"/>, so that text that was not escaped first (with chapter 04's
    /// <c>EncodeXstring</c> or the replacement rules) is caught in tests. A namespace declaration that repeats one in scope is left out;
    /// <see cref="NamespaceDeclarations"/> writes the root's declarations in their deterministic order. The writer formats nothing with
    /// the culture, so its bytes are the same on every platform and in every culture (constraint C8).
    /// </para>
    /// </remarks>
    public static XmlWriter CreateWriter(Stream output, SafeXmlWriterOptions options)
    {
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(options);
        if (!output.CanWrite)
        {
            throw new ArgumentException("The stream cannot be written.", nameof(output));
        }

        if (options.WriteDeclaration)
        {
            output.Write(options.Standalone ? StandaloneDeclaration : PlainDeclaration);
        }

        return XmlWriter.Create(output, CreateWriterSettings());
    }

    /// <summary>The settings of the framework writer (FR-PKG-446).</summary>
    internal static XmlWriterSettings CreateWriterSettings()
    {
        return new XmlWriterSettings
        {
            Encoding = s_utf8WithoutBom,
            OmitXmlDeclaration = true,
            Indent = false,
            NewLineHandling = NewLineHandling.Entitize,
            NewLineChars = "\r\n",
            NewLineOnAttributes = false,
            NamespaceHandling = NamespaceHandling.OmitDuplicates,
            CheckCharacters = true,
            ConformanceLevel = ConformanceLevel.Document,
            CloseOutput = false,
            DoNotEscapeUriAttributes = false,
            WriteEndDocumentOnClose = true,
            Async = false,
        };
    }
}
