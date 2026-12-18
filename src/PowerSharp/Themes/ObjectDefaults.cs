// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Themes;

/// <summary>
/// The default formatting that new objects get from a theme (<c>a:objectDefaults</c>, ECMA-376 part 1 section 20.1.4.1.24, spec 08
/// sections 3.3 and 4.5, FR-THM-080): the defaults for shapes (<c>a:spDef</c>), lines (<c>a:lnDef</c>) and text boxes
/// (<c>a:txDef</c>), each of which is absent unless the theme declares it.
/// </summary>
/// <remarks>
/// <para>
/// Until the shape, text body and style types of chapters 09 to 11 can be used here (S08.05), each default is held as preserved XML:
/// a <see cref="PreservedPayload"/> that holds the element exactly as the file wrote it, including the transform that a default
/// carries and that is preserved but ignored. The members are the final ones; only the type of the three values changes. A payload
/// must be an OOXML element of the DrawingML namespace with the local name of its slot (<c>spDef</c>, <c>lnDef</c>, <c>txDef</c>);
/// the anchor of the payload carries no meaning.
/// </para>
/// <para>
/// A theme owns its defaults for its whole life: <see cref="Theme.ObjectDefaults"/> is never <see langword="null"/> and never
/// replaced, and a new object has no default. Content of <c>a:objectDefaults</c> that is not modelled, such as its extension list,
/// is in <see cref="ModelNode.Preserved"/>.
/// </para>
/// </remarks>
public sealed class ObjectDefaults : ModelNode
{
    private PreservedPayload? _shape;
    private PreservedPayload? _line;
    private PreservedPayload? _text;

    /// <summary>Initializes an object defaults node that declares no default.</summary>
    public ObjectDefaults()
    {
    }

    /// <summary>Gets or sets the default for shapes (<c>a:spDef</c>), or <see langword="null"/> when the theme declares none.</summary>
    /// <exception cref="ArgumentException">The value is not an OOXML <c>spDef</c> element payload.</exception>
    public PreservedPayload? Shape
    {
        get => _shape;
        set
        {
            Validate(value, "spDef");
            if (ModelProperty.Set(this, ref _shape, value))
            {
                ThemeEdits.Note(this);
            }
        }
    }

    /// <summary>Gets or sets the default for lines (<c>a:lnDef</c>), or <see langword="null"/> when the theme declares none.</summary>
    /// <exception cref="ArgumentException">The value is not an OOXML <c>lnDef</c> element payload.</exception>
    public PreservedPayload? Line
    {
        get => _line;
        set
        {
            Validate(value, "lnDef");
            if (ModelProperty.Set(this, ref _line, value))
            {
                ThemeEdits.Note(this);
            }
        }
    }

    /// <summary>Gets or sets the default for text boxes (<c>a:txDef</c>), or <see langword="null"/> when the theme declares none.</summary>
    /// <exception cref="ArgumentException">The value is not an OOXML <c>txDef</c> element payload.</exception>
    public PreservedPayload? Text
    {
        get => _text;
        set
        {
            Validate(value, "txDef");
            if (ModelProperty.Set(this, ref _text, value))
            {
                ThemeEdits.Note(this);
            }
        }
    }

    /// <inheritdoc/>
    internal override string DiagnosticName => "the object defaults of a theme";

    /// <summary>
    /// Creates a detached node with the same defaults and the same preserved content (FR-THM-002). Payloads are immutable, so the copy
    /// shares them without being coupled to this node.
    /// </summary>
    /// <returns>The copy, which has no owner.</returns>
    public ObjectDefaults Clone()
    {
        var copy = new ObjectDefaults
        {
            _shape = _shape,
            _line = _line,
            _text = _text,
        };
        ThemeCloning.CopyPreserved(this, copy);
        return copy;
    }

    private static void Validate(PreservedPayload? value, string localName)
    {
        if (value is null)
        {
            return;
        }

        if (value.IsBinary
            || value.Format != PreservedFormat.Ooxml
            || value.Kind != PreservedKind.Element
            || !string.Equals(value.LocalName, localName, StringComparison.Ordinal)
            || !string.Equals(value.NamespaceUri, ThemeXml.DrawingMlNamespace, StringComparison.Ordinal))
        {
            throw new ArgumentException(
                "An object default is the XML of an OOXML element a:" + localName + " of the DrawingML namespace, but this payload is " + value + ".",
                nameof(value));
        }
    }
}
