// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.IO;
using System.Text;
using System.Xml;
using PowerSharp.Packaging.Xml;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Formats.Pptx.Vml;

/// <summary>
/// A VML drawing part of a slide (ECMA-376 Part 4 section 8.1), which holds the shapes that show embedded objects and controls to consumers of PowerPoint 2007. The part is not modeled: a changed frame is put
/// into the <c>style</c> attribute of its shape, and every other byte stays.
/// </summary>
internal sealed class VmlDrawingPart
{
    private const string VmlNamespace = "urn:schemas-microsoft-com:vml";

    private static readonly UTF8Encoding s_utf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    private readonly OperationScope _scope;
    private readonly string _name;
    private string? _text;

    /// <summary>Opens a part.</summary>
    /// <param name="scope">The operation, whose limits apply to the XML.</param>
    /// <param name="name">The name of the part.</param>
    /// <param name="content">The bytes. A part that is not UTF-8 has no shapes that can be moved.</param>
    public VmlDrawingPart(OperationScope scope, string name, byte[] content)
    {
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(content);
        _scope = scope;
        _name = name;
        try
        {
            _text = s_utf8.GetString(content);
        }
        catch (DecoderFallbackException)
        {
            _text = null;
        }
    }

    /// <summary>Gets a value indicating whether a shape was moved.</summary>
    public bool IsChanged { get; private set; }

    /// <summary>Gives a shape another position and size.</summary>
    /// <param name="shapeId">The identifier (<c>id</c>).</param>
    /// <param name="frame">The frame on the slide.</param>
    /// <returns><see langword="false"/> when the part has no such shape with a style, or is not well-formed XML; nothing changes then.</returns>
    public bool TrySetFrame(string shapeId, Rect2D frame)
    {
        ArgumentException.ThrowIfNullOrEmpty(shapeId);
        if (_text is not { } text || FindStyle(text, shapeId) is not (int start, int end, string style))
        {
            return false;
        }

        // The value is written in the quotes that are there; a new value of numbers and units needs no escapes, and the declarations that stay keep theirs.
        _text = string.Concat(text.AsSpan(0, start), SetFrame(style, frame), text.AsSpan(end));
        IsChanged = true;
        return true;
    }

    /// <summary>Reads the position and size of a shape from its style.</summary>
    /// <param name="shapeId">The identifier (<c>id</c> or <c>o:spid</c>).</param>
    /// <param name="frame">The frame.</param>
    /// <returns><see langword="false"/> when the part has no such shape with a position and size.</returns>
    public bool TryGetFrame(string shapeId, out Rect2D frame)
    {
        ArgumentException.ThrowIfNullOrEmpty(shapeId);
        frame = default;
        return _text is { } text && FindStyle(text, shapeId) is (_, _, string style) && VmlValues.TryReadFrame(VmlValues.ReadStyle(style), out frame);
    }

    /// <summary>Removes a shape with everything in it; every other byte stays.</summary>
    /// <param name="shapeId">The identifier.</param>
    /// <returns><see langword="false"/> when the part has no such shape, or is not well-formed XML.</returns>
    public bool TryRemoveShape(string shapeId)
    {
        ArgumentException.ThrowIfNullOrEmpty(shapeId);
        if (_text is not { } text || FindElement(text, shapeId) is not (int start, int end))
        {
            return false;
        }

        _text = text.Remove(start, end - start);
        IsChanged = true;
        return true;
    }

    /// <summary>Gets the bytes of the part as it is now.</summary>
    /// <returns>The bytes.</returns>
    public byte[] ToArray()
    {
        return s_utf8.GetBytes(_text ?? string.Empty);
    }

    /// <summary>Sets the position and size in a VML style, which has the form of a CSS declaration list; the other declarations and their order stay.</summary>
    /// <param name="style">The style.</param>
    /// <param name="frame">The frame.</param>
    /// <returns>The style.</returns>
    internal static string SetFrame(string style, Rect2D frame)
    {
        ArgumentNullException.ThrowIfNull(style);
        string[] declarations = style.Split(';');

        // The position is the sum of left and margin-left, and Office uses either.
        bool hasLeft = Has(declarations, "left");
        bool hasTop = Has(declarations, "top");
        bool usesMarginLeft = !hasLeft && Has(declarations, "margin-left");
        bool usesMarginTop = !hasTop && Has(declarations, "margin-top");
        ReadOnlySpan<(string Name, string Value)> values =
        [
            (usesMarginLeft ? "margin-left" : "left", Points(frame.X)),
            (usesMarginTop ? "margin-top" : "top", Points(frame.Y)),
            ("width", Points(frame.Width)),
            ("height", Points(frame.Height)),
        ];
        var result = new StringBuilder(style.Length + 32);
        Span<bool> written = stackalloc bool[values.Length];
        for (int i = 0; i < declarations.Length; i++)
        {
            string declaration = declarations[i];
            for (int j = 0; j < values.Length; j++)
            {
                if (Is(declaration, values[j].Name))
                {
                    declaration = string.Concat(declaration.AsSpan(0, declaration.IndexOf(':', StringComparison.Ordinal) + 1), values[j].Value);
                    written[j] = true;
                }
            }

            if ((hasLeft && Is(declaration, "margin-left")) || (hasTop && Is(declaration, "margin-top")))
            {
                declaration = string.Concat(declaration.AsSpan(0, declaration.IndexOf(':', StringComparison.Ordinal) + 1), "0");
            }

            _ = result.Append(i == 0 ? string.Empty : ";").Append(declaration);
        }

        for (int j = 0; j < values.Length; j++)
        {
            if (!written[j])
            {
                _ = result.Append(result.Length == 0 || result[^1] == ';' ? string.Empty : ";").Append(values[j].Name).Append(':').Append(values[j].Value);
            }
        }

        return result.ToString();
    }

    private static bool Has(string[] declarations, string name)
    {
        return Array.Exists(declarations, declaration => Is(declaration, name));
    }

    private static bool Is(string declaration, string name)
    {
        int colon = declaration.IndexOf(':', StringComparison.Ordinal);
        return colon > 0 && declaration.AsSpan(0, colon).Trim().Equals(name, StringComparison.OrdinalIgnoreCase);
    }

    private static string Points(Primitives.Length length)
    {
        return (length.Emu / 12_700m).ToString("0.####", CultureInfo.InvariantCulture) + "pt";
    }

    private static bool IsShape(XmlReader reader, string shapeId)
    {
        return reader.NodeType == XmlNodeType.Element
            && reader.NamespaceURI == VmlNamespace
            && (string.Equals(reader.GetAttribute("id"), shapeId, StringComparison.Ordinal) || string.Equals(reader.GetAttribute("spid", VmlValues.OfficeNamespace), shapeId, StringComparison.Ordinal));
    }

    // Where the element of a shape starts and ends.
    private (int Start, int End)? FindElement(string text, string shapeId)
    {
        try
        {
            using var content = new MemoryStream(s_utf8.GetBytes(text));
            using XmlReader reader = SafeXml.CreateReader(content, SafeXmlReaderOptions.Default, _scope, _name);
            while (reader.Read())
            {
                if (!IsShape(reader, shapeId) || reader is not IXmlLineInfo info || !info.HasLineInfo())
                {
                    continue;
                }

                int start = OffsetOf(text, info.LineNumber, info.LinePosition) - 1;
                if (!reader.IsEmptyElement)
                {
                    int depth = reader.Depth;
                    while (reader.Read() && !(reader.NodeType == XmlNodeType.EndElement && reader.Depth == depth))
                    {
                    }

                    int name = OffsetOf(text, info.LineNumber, info.LinePosition);
                    return (start, text.IndexOf('>', name) + 1);
                }

                // The end of an empty element is the first > that is not in an attribute value.
                char quote = '\0';
                for (int i = start; i < text.Length; i++)
                {
                    if (quote == '\0' && text[i] == '>')
                    {
                        return (start, i + 1);
                    }

                    if (text[i] is '"' or '\'')
                    {
                        quote = quote == '\0' ? text[i] : quote == text[i] ? '\0' : quote;
                    }
                }

                return null;
            }
        }
        catch (XmlException)
        {
            // VML of HTML-like form is kept as it is.
        }

        return null;
    }

    // Where the value of the style attribute of a shape is in the text.
    private (int Start, int End, string Style)? FindStyle(string text, string shapeId)
    {
        try
        {
            using var content = new MemoryStream(s_utf8.GetBytes(text));
            using XmlReader reader = SafeXml.CreateReader(content, SafeXmlReaderOptions.Default, _scope, _name);
            while (reader.Read())
            {
                if (IsShape(reader, shapeId) && reader.MoveToAttribute("style"))
                {
                    if (reader is not IXmlLineInfo info || !info.HasLineInfo())
                    {
                        return null;
                    }

                    int name = OffsetOf(text, info.LineNumber, info.LinePosition);
                    int start = text.AsSpan(name).IndexOfAny('"', '\'') + name + 1;
                    int end = text.IndexOf(text[start - 1], start);
                    return (start, end, text[start..end]);
                }
            }
        }
        catch (XmlException)
        {
            // VML of HTML-like form is kept as it is.
        }

        return null;
    }

    // The offset of a position of XmlReader, which counts lines and columns from 1 and a byte order mark not at all.
    private static int OffsetOf(string text, int line, int column)
    {
        int offset = text.StartsWith('\uFEFF') ? 1 : 0;
        for (; line > 1; line--)
        {
            offset += text.AsSpan(offset).IndexOfAny('\r', '\n');
            offset += text.AsSpan(offset).StartsWith("\r\n") ? 2 : 1;
        }

        return offset + column - 1;
    }
}
