// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Immutable;

namespace PowerSharp.Tables;

// What a style held when it was read. The XML of a part of the style goes back while the model still holds the value that was read from it.
internal sealed record TableStyleSource(
    string Name,
    TableBackgroundStyle? Background,
    string? BackgroundXml,
    ImmutableArray<TableStylePart?> Parts,
    ImmutableArray<string?> PartXml,
    ImmutableArray<string> ExtraXml,
    ImmutableArray<(string Namespace, string Name, string Value)> Attributes)
{
    // The markup-compatibility values that applied to the XML, which the root of the part that is written has to state again.
    public Packaging.Mce.MceScope? Scope { get; init; }
}

/// <summary>
/// A table style (<c>a:tblStyle</c>, or <c>a:tableStyle</c> inside a table): a background and the formatting of the 13 regions (spec 13 section 3.3,
/// FR-TBL-009). Styles of the table styles part are in <see cref="Presentation.TableStyles"/>.
/// </summary>
/// <remarks>Changing a part of a style that was read writes that part from the model: content in it that the model does not hold is not kept.</remarks>
public sealed class TableStyle : ModelNode
{
    internal const int RegionCount = 13;

    private string _name;
    private TableBackgroundStyle? _background;
    private ImmutableArray<TableStylePart?> _parts;

    internal TableStyle(Guid styleId, string name)
    {
        StyleId = styleId;
        _name = name;
        _parts = ImmutableArray.Create(new TableStylePart?[RegionCount]);
    }

    /// <summary>Gets the identifier that tables refer to (<c>styleId</c>).</summary>
    public Guid StyleId { get; }

    /// <summary>Gets or sets the name (<c>styleName</c>).</summary>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
    public string Name
    {
        get => _name;
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            _ = ModelProperty.Set(this, ref _name, value);
        }
    }

    /// <summary>Gets or sets the background (<c>a:tblBg</c>).</summary>
    /// <exception cref="ArgumentException">The value holds a picture fill, which a style cannot be given.</exception>
    public TableBackgroundStyle? Background
    {
        get => _background;
        set
        {
            ThrowIfPicture(value?.Fill, nameof(value));
            _ = ModelProperty.Set(this, ref _background, value);
        }
    }

    /// <summary>Gets the built-in style whose identifier this style has, or <see langword="null"/>.</summary>
    public BuiltInTableStyle? BuiltIn => BuiltInTableStyleIds.TryFind(StyleId, out BuiltInTableStyle style) ? style : null;

    /// <summary>Gets or sets the formatting of a region, or <see langword="null"/> when the style does not have it.</summary>
    /// <param name="region">The region.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="region"/> is not a member of the enumeration.</exception>
    /// <exception cref="ArgumentException">The value holds a picture fill, which a style cannot be given.</exception>
    public TableStylePart? this[TableRegion region]
    {
        get
        {
            ModelProperty.ThrowIfUndefined(region, nameof(region));
            return _parts[(int)region];
        }

        set
        {
            ModelProperty.ThrowIfUndefined(region, nameof(region));
            ThrowIfPicture(value?.Cell?.Fill, nameof(value));
            if (!Equals(_parts[(int)region], value))
            {
                _ = ModelProperty.Set(this, ref _parts, _parts.SetItem((int)region, value));
            }
        }
    }

    internal TableStyleSource? Source { get; private set; }

    // Whether the style is still as it was read, so that the element it was read from may go back.
    internal bool IsAsRead
    {
        get
        {
            if (Source is not { } source || !string.Equals(source.Name, _name, StringComparison.Ordinal) || !ReferenceEquals(source.Background, _background))
            {
                return false;
            }

            for (int i = 0; i < RegionCount; i++)
            {
                if (!ReferenceEquals(source.Parts[i], _parts[i]))
                {
                    return false;
                }
            }

            return true;
        }
    }

    // Brings what was read, before the style is in a presentation.
    internal void Load(TableStyleSource source)
    {
        Source = source;
        _name = source.Name;
        _background = source.Background;
        _parts = source.Parts;
    }

    internal void CopyFrom(TableStyle other)
    {
        Source = other.Source;
        _background = other._background;
        _parts = other._parts;
    }

    /// <summary>
    /// Copies the style for another presentation, with its identifier. A picture fill, which only a file can bring, is left out with the XML that names its image, because the relationship belongs to the part
    /// that was read.
    /// </summary>
    /// <returns>The detached copy.</returns>
    internal TableStyle CopyForImport()
    {
        var copy = new TableStyle(StyleId, _name);
        copy.CopyFrom(this);
        if (_background is { Fill: DirectStyledFill { Fill: Formatting.PictureFill } })
        {
            copy._background = _background with { Fill = null };
        }

        for (int i = 0; i < RegionCount; i++)
        {
            if (_parts[i] is { Cell: { Fill: DirectStyledFill { Fill: Formatting.PictureFill } } cell } part)
            {
                copy._parts = copy._parts.SetItem(i, part with { Cell = cell with { Fill = null } });
            }
        }

        return copy;
    }

    private static void ThrowIfPicture(StyledFill? fill, string name)
    {
        if (fill is DirectStyledFill { Fill: Formatting.PictureFill })
        {
            throw new ArgumentException("A table style cannot be given a picture fill.", name);
        }
    }
}
