// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Pptx.Themes;
using PowerSharp.Formatting;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.RichText;

namespace PowerSharp.Themes;

/// <summary>
/// One object default of a theme (<c>a:spDef</c>, <c>a:lnDef</c> or <c>a:txDef</c>, ECMA-376 part 1 section 20.1.4.1.20, spec 08 section 4.5,
/// FR-THM-080): the shape properties, the body properties, the list style and the style reference that a new object gets.
/// </summary>
/// <remarks>
/// <para>
/// The transform and the geometry that a file wrote inside the shape properties of a default are preserved and ignored, like its other content that
/// has no member here. A default that was read and not changed is written back as it was read.
/// </para>
/// <para>
/// An edit of a member of <see cref="Format"/>, <see cref="BodyProperties"/>, <see cref="ListStyle"/> or <see cref="Style"/> is an edit of the
/// presentation that the theme belongs to, but it does not clear <see cref="Theme.Family"/>.
/// </para>
/// </remarks>
public sealed class ShapeDefaults : ModelNode
{
    private readonly Lock _gate = new();
    private PreservedPayload? _source;
    private PreservedPayload? _written;
    private ObjectDefaultContent? _content;
    private ShapeStyleReference? _style;

    /// <summary>Initializes a default that declares nothing.</summary>
    public ShapeDefaults()
    {
    }

    private ShapeDefaults(PreservedPayload source)
    {
        _source = source;
        ElementName = source.LocalName!;
    }

    /// <summary>Gets the shape properties (<c>a:spPr</c>): fill, line, effects and 3D.</summary>
    public ShapeFormat Format => Content.Format;

    /// <summary>Gets the text body properties (<c>a:bodyPr</c>).</summary>
    public TextBodyProperties BodyProperties => Content.Body;

    /// <summary>Gets the list style (<c>a:lstStyle</c>).</summary>
    public ListStyle ListStyle => Content.ListStyle;

    /// <summary>Gets or sets the style reference (<c>a:style</c>), or <see langword="null"/> when the default has none.</summary>
    public ShapeStyleReference? Style
    {
        get
        {
            _ = Content;
            return _style;
        }

        set
        {
            _ = Content;
            _ = SetChild(ref _style, value);
        }
    }

    /// <summary>Gets the local name of the element that the default is written as.</summary>
    internal string ElementName { get; private set; } = "spDef";

    /// <inheritdoc/>
    internal override string DiagnosticName => "an object default of a theme";

    private ObjectDefaultContent Content
    {
        get
        {
            if (Volatile.Read(ref _content) is { } loaded)
            {
                return loaded;
            }

            lock (_gate)
            {
                if (_content is null)
                {
                    var content = new ObjectDefaultContent(Adopt(new ShapeFormat()), Adopt(new TextBodyProperties()), Adopt(new ListStyle()));
                    if (_source is not null)
                    {
                        ShapeStyleReference? style = ObjectDefaultsSerializer.Read(this, content, _source);
                        _style = style is null ? null : Adopt(style);
                        content.Baseline = ObjectDefaultsSerializer.Write(this, content, _style, ElementName).Text;
                    }

                    Volatile.Write(ref _content, content);
                }

                return _content;
            }
        }
    }

    /// <summary>Creates a detached default with the same content.</summary>
    /// <returns>The copy, which has no owner.</returns>
    public ShapeDefaults Clone()
    {
        var copy = new ShapeDefaults(ToPayload(ElementName));
        ThemeRelationshipTargets.Copy(ObjectDefaultsSerializer.TargetNode(this), copy);
        return copy;
    }

    /// <summary>Wraps the element of a file; it is parsed when a member is first read.</summary>
    /// <param name="payload">The element <c>spDef</c>, <c>lnDef</c> or <c>txDef</c> of the DrawingML namespace.</param>
    /// <returns>The default.</returns>
    /// <exception cref="ArgumentException">The payload is not such an element.</exception>
    internal static ShapeDefaults FromPayload(PreservedPayload payload)
    {
        ArgumentNullException.ThrowIfNull(payload);
        if (payload.IsBinary
            || payload.Format != PreservedFormat.Ooxml
            || payload.Kind != PreservedKind.Element
            || payload.LocalName is not ("spDef" or "lnDef" or "txDef")
            || !string.Equals(payload.NamespaceUri, ThemeXml.DrawingMlNamespace, StringComparison.Ordinal))
        {
            throw new ArgumentException("An object default is the XML of a:spDef, a:lnDef or a:txDef, but this payload is " + payload + ".", nameof(payload));
        }

        return new ShapeDefaults(payload);
    }

    /// <summary>Gets the default as the element <paramref name="elementName"/>: the one that was read while nothing changed it.</summary>
    /// <param name="elementName"><c>spDef</c>, <c>lnDef</c> or <c>txDef</c>.</param>
    /// <returns>The element.</returns>
    internal PreservedPayload ToPayload(string elementName)
    {
        bool sameElement = _source is not null && string.Equals(_source.LocalName, elementName, StringComparison.Ordinal);
        if (sameElement && Volatile.Read(ref _content) is null)
        {
            return _source!;
        }

        ObjectDefaultContent content = Content;
        PreservedPayload current = ObjectDefaultsSerializer.Write(this, content, _style, elementName);
        if (sameElement && string.Equals(current.Text, content.Baseline, StringComparison.Ordinal))
        {
            return _source!;
        }

        if (_written is { } written && string.Equals(written.Text, current.Text, StringComparison.Ordinal))
        {
            return written;
        }

        if (_source is not null && FormatStyleSerializer.LosesBranches(_source, current))
        {
            ThemeRelationshipTargets.PresentationOf(this)?.EditDiagnostics?.Report(
                DiagnosticDescriptors.AlternateContentFallbackDropped,
                new DiagnosticLocation(),
                deduplicationKey: "PS2112:a:objectDefaults");
        }

        return _written = current;
    }

    /// <summary>Records the slot of <see cref="ObjectDefaults"/> that the default was put in.</summary>
    /// <param name="elementName">The element name of the slot.</param>
    internal void Bind(string elementName)
    {
        ElementName = elementName;
    }

    /// <summary>Renames the relationship identifiers of the element that was read, before any member was read.</summary>
    /// <param name="rewrite">Maps an identifier to its new name, or gives <see langword="null"/> to keep it.</param>
    internal void RenameRelationships(Func<string, string?> rewrite)
    {
        if (_source is not null && _content is null)
        {
            _source = ObjectDefaultsSerializer.Rename(_source, rewrite);
        }
    }
}
