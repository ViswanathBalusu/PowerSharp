// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Formatting;

/// <summary>
/// The formatting that PowerPoint keeps in a shape when the user switches a fill, line, effect or 3D setting off, so that switching it
/// on again restores the old values: the extensions <c>a14:hiddenFill</c>, <c>a14:hiddenLine</c>, <c>a14:hiddenEffects</c>,
/// <c>a14:hiddenScene3d</c> and <c>a14:hiddenSp3d</c> of <c>p:spPr/a:extLst</c> (MS-ODRAWXML; spec 10 FR-FMT-004, SR-FMT-110).
/// </summary>
/// <remarks>
/// <para>
/// Hidden formatting is preserved-only (spec 10 section 3.4 invariant 5): this type exposes each extension as the
/// <see cref="PreservedPayload"/> the reader kept, with its extension URI, its XML text and its position among the other
/// extensions, and offers no way to edit it but <see cref="Restore"/>. The payloads are the very objects of <see cref="ModelNode.Preserved"/> of the
/// <see cref="ShapeFormat"/>, which is why the writer re-emits them in the order of the file with everything else that the model
/// does not understand. An instance is a snapshot taken when <see cref="ShapeFormat.Hidden"/> was read.
/// </para>
/// <para>
/// An extension is recognized by the name and namespace of its first child element, not by its URI, so that an extension whose URI
/// differs in case or braces, or that PowerPoint writes under a URI this library does not list, is still found. When a file holds
/// the same kind twice, the first one is the member and every one is in <see cref="Payloads"/>.
/// </para>
/// </remarks>
public sealed partial class HiddenFormatting
{
    /// <summary>The namespace of the Office 2010 drawing extensions (<c>a14</c>) that the hidden-formatting elements live in.</summary>
    /// <remarks>Part of the mapping of the DrawingML formatting of <c>p:spPr</c> (ECMA-376 Part 1).</remarks>
    internal const string Namespace = "http://schemas.microsoft.com/office/drawing/2010/main";

    private readonly ShapeFormat _owner;
    private readonly PreservedPayload? _fill;
    private readonly PreservedPayload? _line;
    private readonly PreservedPayload? _effects;
    private readonly PreservedPayload? _scene3D;
    private readonly PreservedPayload? _shape3D;
    private readonly PreservedPayload[] _payloads;

    private HiddenFormatting(ShapeFormat owner, PreservedPayload[] payloads, PreservedPayload?[] firsts)
    {
        _owner = owner;
        _payloads = payloads;
        _fill = firsts[(int)HiddenKind.Fill];
        _line = firsts[(int)HiddenKind.Line];
        _effects = firsts[(int)HiddenKind.Effects];
        _scene3D = firsts[(int)HiddenKind.Scene3D];
        _shape3D = firsts[(int)HiddenKind.Shape3D];
    }

    /// <summary>Gets the <c>a14:hiddenFill</c> extension, or <see langword="null"/> when the shape has none.</summary>
    /// <remarks>Part of the mapping of the DrawingML formatting of <c>p:spPr</c> (ECMA-376 Part 1).</remarks>
    public PreservedPayload? Fill => _fill;

    /// <summary>Gets the <c>a14:hiddenLine</c> extension, or <see langword="null"/> when the shape has none.</summary>
    /// <remarks>Part of the mapping of the DrawingML formatting of <c>p:spPr</c> (ECMA-376 Part 1).</remarks>
    public PreservedPayload? Line => _line;

    /// <summary>Gets the <c>a14:hiddenEffects</c> extension, or <see langword="null"/> when the shape has none.</summary>
    /// <remarks>Part of the mapping of the DrawingML formatting of <c>p:spPr</c> (ECMA-376 Part 1).</remarks>
    public PreservedPayload? Effects => _effects;

    /// <summary>Gets the <c>a14:hiddenScene3d</c> extension, or <see langword="null"/> when the shape has none.</summary>
    /// <remarks>Part of the mapping of the DrawingML formatting of <c>p:spPr</c> (ECMA-376 Part 1).</remarks>
    public PreservedPayload? Scene3D => _scene3D;

    /// <summary>Gets the <c>a14:hiddenSp3d</c> extension, or <see langword="null"/> when the shape has none.</summary>
    /// <remarks>Part of the mapping of the DrawingML formatting of <c>p:spPr</c> (ECMA-376 Part 1).</remarks>
    public PreservedPayload? Shape3D => _shape3D;

    /// <summary>Gets every hidden-formatting extension in file order; never empty.</summary>
    /// <remarks>Part of the mapping of the DrawingML formatting of <c>p:spPr</c> (ECMA-376 Part 1).</remarks>
    public IReadOnlyList<PreservedPayload> Payloads => _payloads;

    /// <summary>Gets the formatting that the extensions belong to.</summary>
    /// <remarks>Part of the mapping of the DrawingML formatting of <c>p:spPr</c> (ECMA-376 Part 1).</remarks>
    internal ShapeFormat Owner => _owner;

    /// <summary>
    /// Reads the hidden-formatting extensions out of the preserved content of <paramref name="owner"/>.
    /// </summary>
    /// <param name="owner">The formatting to look at.</param>
    /// <returns>The snapshot, or <see langword="null"/> when there is none.</returns>
    /// <remarks>Part of the mapping of the DrawingML formatting of <c>p:spPr</c> (ECMA-376 Part 1).</remarks>
    internal static HiddenFormatting? Find(ShapeFormat owner)
    {
        PreservedContent? preserved = owner.PreservedOrNull;
        if (preserved is null || preserved.Count == 0)
        {
            return null;
        }

        List<PreservedPayload>? found = null;
        PreservedPayload?[]? firsts = null;
        foreach (PreservedPayload payload in preserved)
        {
            HiddenKind kind = HiddenExtensionScanner.Classify(payload);
            if (kind == HiddenKind.None)
            {
                continue;
            }

            found ??= [];
            firsts ??= new PreservedPayload?[HiddenKind.Shape3D - HiddenKind.None + 1];
            found.Add(payload);
            firsts[(int)kind] ??= payload;
        }

        return found is null ? null : new HiddenFormatting(owner, [.. found], firsts!);
    }
}

/// <summary>The kind of a hidden-formatting extension.</summary>
/// <remarks>Maps to the DrawingML formatting of <c>p:spPr</c> (ECMA-376 Part 1, DrawingML and PresentationML).</remarks>
internal enum HiddenKind
{
    /// <summary>Not a hidden-formatting extension.</summary>
    /// <remarks>A value of the DrawingML formatting of <c>p:spPr</c> (ECMA-376 Part 1).</remarks>
    None = 0,

    /// <summary><c>a14:hiddenFill</c>.</summary>
    /// <remarks>A value of the DrawingML formatting of <c>p:spPr</c> (ECMA-376 Part 1).</remarks>
    Fill,

    /// <summary><c>a14:hiddenLine</c>.</summary>
    /// <remarks>A value of the DrawingML formatting of <c>p:spPr</c> (ECMA-376 Part 1).</remarks>
    Line,

    /// <summary><c>a14:hiddenEffects</c>.</summary>
    /// <remarks>A value of the DrawingML formatting of <c>p:spPr</c> (ECMA-376 Part 1).</remarks>
    Effects,

    /// <summary><c>a14:hiddenScene3d</c>.</summary>
    /// <remarks>A value of the DrawingML formatting of <c>p:spPr</c> (ECMA-376 Part 1).</remarks>
    Scene3D,

    /// <summary><c>a14:hiddenSp3d</c>.</summary>
    /// <remarks>A value of the DrawingML formatting of <c>p:spPr</c> (ECMA-376 Part 1).</remarks>
    Shape3D,
}

/// <summary>
/// Finds out which hidden-formatting element an extension payload holds by reading the start tags of its <c>ext</c> element and of the
/// first child, without parsing the rest. The text of a payload is XML as an XML reader found it, so the scan only has to follow
/// quotes, comments and processing instructions; a text that does not look like <c>&lt;ext …&gt;&lt;child …&gt;</c> is not hidden
/// formatting.
/// </summary>
/// <remarks>Maps to the DrawingML formatting of <c>p:spPr</c> (ECMA-376 Part 1, DrawingML and PresentationML).</remarks>
internal static class HiddenExtensionScanner
{
    /// <summary>Classifies a preserved payload.</summary>
    /// <param name="payload">The payload.</param>
    /// <returns>The kind of hidden formatting it holds, or <see cref="HiddenKind.None"/>.</returns>
    /// <remarks>Part of the mapping of the DrawingML formatting of <c>p:spPr</c> (ECMA-376 Part 1).</remarks>
    internal static HiddenKind Classify(PreservedPayload payload)
    {
        if (payload.Kind != PreservedKind.Extension || payload.Format != PreservedFormat.Ooxml || payload.Text is not { } text)
        {
            return HiddenKind.None;
        }

        ReadOnlySpan<char> span = text;
        int position = SkipWhiteSpace(span, 0);
        if (position >= span.Length || span[position] != '<')
        {
            return HiddenKind.None;
        }

        int extEnd = FindTagEnd(span, position);
        if (extEnd < 0 || span[extEnd - 1] == '/')
        {
            return HiddenKind.None;
        }

        ReadOnlySpan<char> extTag = span[position..(extEnd + 1)];
        position = extEnd + 1;
        while (true)
        {
            position = SkipWhiteSpace(span, position);
            if (position + 1 >= span.Length || span[position] != '<')
            {
                return HiddenKind.None;
            }

            ReadOnlySpan<char> rest = span[position..];
            if (rest.StartsWith("<!--", StringComparison.Ordinal))
            {
                int end = rest.IndexOf("-->", StringComparison.Ordinal);
                if (end < 0)
                {
                    return HiddenKind.None;
                }

                position += end + 3;
            }
            else if (rest[1] == '?')
            {
                int end = rest.IndexOf("?>", StringComparison.Ordinal);
                if (end < 0)
                {
                    return HiddenKind.None;
                }

                position += end + 2;
            }
            else
            {
                break;
            }
        }

        if (!IsNameStart(span[position + 1]))
        {
            return HiddenKind.None;
        }

        int childEnd = FindTagEnd(span, position);
        if (childEnd < 0)
        {
            return HiddenKind.None;
        }

        ReadOnlySpan<char> childTag = span[position..(childEnd + 1)];
        ReadOnlySpan<char> name = ReadName(childTag);
        int colon = name.IndexOf(':');
        ReadOnlySpan<char> prefix = colon < 0 ? default : name[..colon];
        ReadOnlySpan<char> local = colon < 0 ? name : name[(colon + 1)..];
        HiddenKind kind = local switch
        {
            "hiddenFill" => HiddenKind.Fill,
            "hiddenLine" => HiddenKind.Line,
            "hiddenEffects" => HiddenKind.Effects,
            "hiddenScene3d" => HiddenKind.Scene3D,
            "hiddenSp3d" => HiddenKind.Shape3D,
            _ => HiddenKind.None,
        };
        if (kind == HiddenKind.None)
        {
            return kind;
        }

        ReadOnlySpan<char> uri;
        if (!TryFindDeclaration(childTag, prefix, out uri) && !TryFindDeclaration(extTag, prefix, out uri) && !TryFindOuterDeclaration(payload, prefix, out uri))
        {
            return HiddenKind.None;
        }

        return uri.SequenceEqual(HiddenFormatting.Namespace) ? kind : HiddenKind.None;
    }

    private static int SkipWhiteSpace(ReadOnlySpan<char> text, int position)
    {
        while (position < text.Length && char.IsWhiteSpace(text[position]))
        {
            position++;
        }

        return position;
    }

    private static bool IsNameStart(char c)
    {
        return char.IsLetter(c) || c == '_' || c == ':';
    }

    private static bool IsNameEnd(char c)
    {
        return c is '/' or '>' || char.IsWhiteSpace(c);
    }

    // The qualified name that follows the '<' of a start tag.
    private static ReadOnlySpan<char> ReadName(ReadOnlySpan<char> tag)
    {
        int end = 1;
        while (end < tag.Length && !IsNameEnd(tag[end]))
        {
            end++;
        }

        return tag[1..end];
    }

    // The index of the '>' that ends the start tag beginning at 'start', or -1; a '>' inside an attribute value does not count.
    private static int FindTagEnd(ReadOnlySpan<char> text, int start)
    {
        char quote = '\0';
        for (int i = start + 1; i < text.Length; i++)
        {
            char c = text[i];
            if (quote != '\0')
            {
                if (c == quote)
                {
                    quote = '\0';
                }
            }
            else if (c is '"' or '\'')
            {
                quote = c;
            }
            else if (c == '>')
            {
                return i;
            }
        }

        return -1;
    }

    // Looks for xmlns (prefix empty) or xmlns:prefix among the attributes of a start tag.
    private static bool TryFindDeclaration(ReadOnlySpan<char> tag, ReadOnlySpan<char> prefix, out ReadOnlySpan<char> uri)
    {
        uri = default;
        int i = 1 + ReadName(tag).Length;
        while (i < tag.Length)
        {
            i = SkipWhiteSpace(tag, i);
            if (i >= tag.Length || tag[i] is '>' or '/')
            {
                return false;
            }

            int nameStart = i;
            while (i < tag.Length && tag[i] != '=' && !char.IsWhiteSpace(tag[i]) && tag[i] is not ('>' or '/'))
            {
                i++;
            }

            ReadOnlySpan<char> attribute = tag[nameStart..i];
            i = SkipWhiteSpace(tag, i);
            if (i >= tag.Length || tag[i] != '=')
            {
                return false;
            }

            i = SkipWhiteSpace(tag, i + 1);
            if (i >= tag.Length || tag[i] is not ('"' or '\''))
            {
                return false;
            }

            char quote = tag[i];
            int valueStart = i + 1;
            int valueEnd = tag[valueStart..].IndexOf(quote);
            if (valueEnd < 0)
            {
                return false;
            }

            i = valueStart + valueEnd + 1;
            bool declares = prefix.IsEmpty
                ? attribute.SequenceEqual("xmlns")
                : attribute.StartsWith("xmlns:", StringComparison.Ordinal) && attribute[6..].SequenceEqual(prefix);
            if (declares)
            {
                uri = tag.Slice(valueStart, valueEnd);
                return true;
            }
        }

        return false;
    }

    // The declarations that the payload relies on and that were made further out.
    private static bool TryFindOuterDeclaration(PreservedPayload payload, ReadOnlySpan<char> prefix, out ReadOnlySpan<char> uri)
    {
        foreach (PreservedNamespace declaration in payload.Namespaces)
        {
            if (prefix.SequenceEqual(declaration.Prefix))
            {
                uri = declaration.NamespaceUri;
                return true;
            }
        }

        uri = default;
        return false;
    }
}
