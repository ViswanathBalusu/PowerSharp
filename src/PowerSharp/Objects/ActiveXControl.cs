

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Shapes;

namespace PowerSharp.Objects;

/// <summary>How a control keeps its properties (<c>ax:ocx@ax:persistence</c>).</summary>
public enum ActiveXPersistence
{
    /// <summary>Not recognized.</summary>
    Unknown = 0,

    /// <summary><c>persistPropertyBag</c>.</summary>
    PropertyBag = 1,

    /// <summary><c>persistStream</c>.</summary>
    Stream = 2,

    /// <summary><c>persistStreamInit</c>.</summary>
    StreamInit = 3,

    /// <summary><c>persistStorage</c>.</summary>
    Storage = 4,
}

/// <summary>One property of a control (<c>ax:ocxPr</c>).</summary>
/// <param name="Name">The <c>ax:name</c>.</param>
/// <param name="Value">The <c>ax:value</c>, or <see langword="null"/> for a property without one (a nested font or picture).</param>
/// <param name="IsReadOnly">Whether <see cref="ActiveXControl.SetProperty"/> refuses the property.</param>
public sealed record ActiveXProperty(string Name, string? Value, bool IsReadOnly);

/// <summary>Class identifiers of controls.</summary>
public static class ActiveXClassIds
{
    /// <summary>Gets the class of Windows Media Player.</summary>
    public static Guid WindowsMediaPlayer { get; } = new("6BF52A52-394A-11D3-B153-00C04F79FAA6");
}

/// <summary>A control of a slide, an item of <c>Slide.Controls</c> (<c>p:control</c>, spec 15 section 4.9, FR-MED-130).</summary>
public sealed class ActiveXControl : ModelNode, IPreviewImageOwner
{
    private string _name;
    private ImmutableArray<ActiveXProperty> _properties;
    private ShapeFrame _frame;
    private PictureFill? _fallback;
    private readonly Lazy<BlobId>? _binaryData;

    internal ActiveXControl(string name, Guid classId, ActiveXPersistence persistence, ShapeFrame frame, IEnumerable<ActiveXProperty>? properties = null, Func<BlobId>? binaryData = null)
    {
        ArgumentNullException.ThrowIfNull(name);
        _name = name;
        ClassId = classId;
        Persistence = persistence;
        _frame = frame;
        _properties = properties is null ? [] : [.. properties];
        _binaryData = binaryData is null ? null : new Lazy<BlobId>(binaryData);
    }

    /// <summary>Gets or sets the name (<c>p:control@name</c>).</summary>
    public string Name
    {
        get => _name;
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            ModelProperty.Set(this, ref _name, value);
        }
    }

    /// <summary>Gets the class of the control (<c>ax:classid</c>).</summary>
    public Guid ClassId { get; }

    /// <summary>Gets how the control keeps its properties.</summary>
    public ActiveXPersistence Persistence { get; }

    /// <summary>Gets the properties (<c>ax:ocxPr</c>) in file order.</summary>
    public IReadOnlyList<ActiveXProperty> Properties => _properties;

    /// <summary>Gets the binary persistence part, or <see langword="null"/>. It is kept byte for byte.</summary>
    public BlobId? BinaryData => _binaryData?.Value;

    /// <summary>Gets or sets the position and size.</summary>
    public ShapeFrame Frame
    {
        get => _frame;
        set => ModelProperty.Set(this, ref _frame, value);
    }

    /// <summary>Gets or sets the fallback picture.</summary>
    public PictureFill? Fallback
    {
        get => _fallback;
        set => ModelProperty.Set(this, ref _fallback, value);
    }

    PictureFill? IPreviewImageOwner.PreviewImage
    {
        get => Fallback;
        set => Fallback = value;
    }

    /// <summary>Sets, adds or (with a <see langword="null"/> value) removes a property of a property-bag control (FR-MED-131).</summary>
    /// <param name="name">The name, compared ordinally.</param>
    /// <param name="value">The value, or <see langword="null"/> to remove the property.</param>
    /// <exception cref="ArgumentException"><paramref name="name"/> is empty.</exception>
    /// <exception cref="InvalidOperationException">The control is not a property-bag control, or the property is read-only.</exception>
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
}
