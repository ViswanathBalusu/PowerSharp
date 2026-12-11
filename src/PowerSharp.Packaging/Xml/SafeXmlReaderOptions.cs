// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.ComponentModel;

namespace PowerSharp.Packaging.Xml;

/// <summary>What a reader of <see cref="SafeXml.CreateReader(System.IO.Stream, SafeXmlReaderOptions, PowerSharp.Primitives.Operations.OperationScope)"/> does with a document type declaration (FR-PKG-440).</summary>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public enum XmlDtdPolicy
{
    /// <summary>A document type declaration is an XML error. The default, and the only policy for OOXML parts.</summary>
    Prohibit,

    /// <summary>
    /// A document type declaration is skipped without being processed, for formats whose chapter allows it (ODF, imported HTML). Its
    /// entities are not declared, so a reference to one is still an XML error, and nothing it names is ever fetched.
    /// </summary>
    Ignore,
}

/// <summary>The options of the safe XML reader factory (spec 06 section 3.6, FR-PKG-440 to FR-PKG-445).</summary>
/// <param name="Dtd">What the reader does with a document type declaration.</param>
/// <param name="RecoverInvalidCharacters">
/// Whether a part with characters that XML 1.0 forbids is re-read with them replaced (FR-PKG-444). The reader that
/// <see cref="SafeXml"/> creates always checks characters; the recovery that uses this flag rebuilds the reader stack.
/// </param>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public sealed record SafeXmlReaderOptions(XmlDtdPolicy Dtd = XmlDtdPolicy.Prohibit, bool RecoverInvalidCharacters = true)
{
    /// <summary>Gets the default options: DTDs prohibited, invalid-character recovery on, PS0690 reported.</summary>
    public static SafeXmlReaderOptions Default { get; } = new();

    /// <summary>
    /// Gets a value indicating whether a part that declares an encoding other than UTF-8 or UTF-16 is reported with PS0690
    /// (<c>NonUtfXmlEncoding</c>). It is <see langword="true"/> by default, for OOXML parts (FR-PKG-442); readers of formats that allow
    /// other encodings turn it off. The part is read leniently either way.
    /// </summary>
    public bool ReportNonUtfEncoding { get; init; } = true;
}
