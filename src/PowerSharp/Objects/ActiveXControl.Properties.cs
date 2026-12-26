// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using PowerSharp.Objects.Forms;
using PowerSharp.Primitives.Blobs;

namespace PowerSharp.Objects;

/// <summary>What a property of a control holds.</summary>
/// <remarks>Maps to <c>ax:ocxPr</c> ([MS-OFFMACRO]).</remarks>
public enum ActiveXPropertyKind
{
    /// <summary>Text (<c>ax:value</c>).</summary>
    Text = 0,

    /// <summary>A font (<c>ax:font</c>).</summary>
    Font = 1,

    /// <summary>A picture (<c>ax:picture</c>).</summary>
    Picture = 2,
}

/// <summary>One property of a control (<c>ax:ocxPr</c>).</summary>
/// <param name="Name">The <c>ax:name</c>.</param>
/// <param name="Value">The <c>ax:value</c>, or <see langword="null"/> for a property without one (a nested font or picture).</param>
/// <param name="IsReadOnly">Whether <see cref="ActiveXControl.SetProperty"/> refuses the property.</param>
public sealed record ActiveXProperty(string Name, string? Value, bool IsReadOnly)
{
    /// <summary>Gets what the property holds.</summary>
    /// <remarks>Maps to <c>ax:ocxPr</c> ([MS-OFFMACRO]).</remarks>
    public ActiveXPropertyKind Kind { get; init; }

    /// <summary>
    /// Gets what a font or picture property holds in short, or <see langword="null"/>: the properties of a font as <c>name=value</c> with semicolons between them, the part or the size of a picture.
    /// </summary>
    /// <remarks>Maps to <c>ax:font</c> and <c>ax:picture</c> ([MS-OFFMACRO]).</remarks>
    public string? Summary { get; init; }
}

public sealed partial class ActiveXControl
{
    private readonly Lazy<ImmutableArray<ActiveXProperty>>? _decoded;
    private ImmutableArray<ActiveXProperty> _properties;

    /// <summary>
    /// Gets the properties: the <c>ax:ocxPr</c> elements in file order for a property-bag control (FR-MED-131), the persisted properties for a Microsoft Forms 2.0 control with binary persistence, all
    /// read-only (FR-MED-132, [MS-OFORMS]), and none for another control.
    /// </summary>
    public IReadOnlyList<ActiveXProperty> Properties => _decoded is null ? _properties : _decoded.Value;

    /// <summary>Gets the properties that are elements of the control part.</summary>
    internal ImmutableArray<ActiveXProperty> WrittenProperties => _properties;

    /// <summary>Sets, adds or (with a <see langword="null"/> value) removes a property of a property-bag control (FR-MED-131).</summary>
    /// <param name="name">The name, compared ordinally.</param>
    /// <param name="value">The value, or <see langword="null"/> to remove the property.</param>
    /// <exception cref="ArgumentException"><paramref name="name"/> is empty.</exception>
    /// <exception cref="InvalidOperationException">The control is not a property-bag control, or the property is read-only.</exception>
    /// <remarks>Maps to <c>ax:ocxPr</c> ([MS-OFFMACRO]).</remarks>
    public void SetProperty(string name, string? value)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        if (Persistence != ActiveXPersistence.PropertyBag)
        {
            throw new InvalidOperationException("Only the properties of a property-bag control can be edited; this control has " + Persistence + " persistence.");
        }

        int index = 0;
        while (index < _properties.Length && !string.Equals(_properties[index].Name, name, StringComparison.Ordinal))
        {
            index++;
        }

        if (index == _properties.Length)
        {
            if (value is not null)
            {
                ModelProperty.Set(this, ref _properties, _properties.Add(new ActiveXProperty(name, value, false)));
            }

            return;
        }

        ActiveXProperty existing = _properties[index];
        if (existing.IsReadOnly)
        {
            throw new InvalidOperationException("The property " + name + " is read-only.");
        }

        if (value is null)
        {
            ModelProperty.Set(this, ref _properties, _properties.RemoveAt(index));
        }
        else if (!string.Equals(existing.Value, value, StringComparison.Ordinal))
        {
            ModelProperty.Set(this, ref _properties, _properties.SetItem(index, existing with { Value = value }));
        }
    }

    // The binary part is opened when the properties are asked for, not before.
    private Lazy<ImmutableArray<ActiveXProperty>>? CreateDecoder(Func<BlobId, Stream>? open)
    {
        if (_binaryData is null || open is null || Persistence is ActiveXPersistence.PropertyBag or ActiveXPersistence.Unknown || !FormsControlDecoder.IsKnown(ClassId))
        {
            return null;
        }

        return new Lazy<ImmutableArray<ActiveXProperty>>(() =>
        {
            using Stream content = open(_binaryData.Value);
            return FormsControlDecoder.Decode(ClassId, Persistence, content);
        });
    }
}
