// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Tables;

/// <summary>
/// What a table refers to for its style (spec 13 section 3.3, FR-TBL-004, IR-TBL-003): nothing (<see cref="NoTableStyle"/>), a built-in style of PowerPoint, a
/// style of the table styles part, or a style written inside the table. An immutable value.
/// </summary>
/// <remarks>The <c>a:tableStyle</c> or <c>a:tableStyleId</c> of <c>a:tblPr</c> (ECMA-376 Part 1).</remarks>
[ModelHierarchy]
public abstract record TableStyleReference
{
    private protected TableStyleReference()
    {
    }
}

/// <summary>The table has no style: it has no <c>a:tableStyleId</c> and no <c>a:tableStyle</c>.</summary>
public sealed record NoTableStyle : TableStyleReference;

/// <summary>A built-in style of PowerPoint, referred to by its GUID in <c>a:tableStyleId</c> (SR-TBL-005).</summary>
public sealed record BuiltInTableStyleReference : TableStyleReference
{
    private readonly BuiltInTableStyle _style;

    /// <summary>Initializes a reference to a built-in style.</summary>
    /// <param name="style">The style.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="style"/> is not a member of the enumeration.</exception>
    public BuiltInTableStyleReference(BuiltInTableStyle style)
    {
        ModelProperty.ThrowIfUndefined(style, nameof(style));
        _style = style;
    }

    /// <summary>Gets the style.</summary>
    public BuiltInTableStyle Style => _style;
}

/// <summary>A style that is not built in, referred to by the GUID that <c>a:tableStyleId</c> holds; its definition is in the table styles part.</summary>
/// <param name="StyleId">The GUID of the style.</param>
public sealed record TableStyleIdReference(Guid StyleId) : TableStyleReference;

/// <summary>
/// A style written inside the table (<c>a:tblPr/a:tableStyle</c>, FR-TBL-066). The style can be edited; a table keeps the reference it was read with, and it cannot
/// be given to another table.
/// </summary>
public sealed record InlineTableStyleReference : TableStyleReference
{
    internal InlineTableStyleReference(TableStyle style)
    {
        Style = style;
    }

    /// <summary>Gets the style.</summary>
    public TableStyle Style { get; }
}

public sealed partial class Table
{
    private static readonly NoTableStyle s_noStyle = new();

    private TableStyleReference? _style;
    private TableStyleReference? _styleOfFile;

    // Whether the table has the style that its file gave it. Such a style may lack a definition there, and a save does not add one (FR-TBL-064).
    internal bool HasStyleOfFile => _styleOfFile is not null && _styleOfFile.Equals(_style);

    /// <summary>
    /// Gets or sets the style the table refers to (<c>a:tableStyleId</c> or <c>a:tableStyle</c> of <c>a:tblPr</c>, FR-TBL-004), never <see langword="null"/>.
    /// Changing it keeps the direct formatting of the cells (FR-TBL-111).
    /// </summary>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The value is an inline style and the table does not hold it already.</exception>
    public TableStyleReference Style
    {
        get => _style ?? s_noStyle;
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            if (value is InlineTableStyleReference && !value.Equals(Style))
            {
                throw new ArgumentException("An inline table style belongs to the table it was read with and cannot be assigned.", nameof(value));
            }

            _ = ModelProperty.Set(this, ref _style, value is NoTableStyle ? null : value);
        }
    }

    // The reader brings the reference of the file, the inline one too.
    internal void ReadStyle(TableStyleReference style)
    {
        LoadStyle(style);
        _styleOfFile = _style;
    }

    // Sets any style, the inline one too; a copy of a table is a new table, whose style is not that of a file.
    internal void LoadStyle(TableStyleReference style)
    {
        if (style is InlineTableStyleReference inline)
        {
            // Edits of the style are changes of the table.
            _ = Adopt(inline.Style);
        }

        _ = ModelProperty.Set(this, ref _style, style is NoTableStyle ? null : style);
    }
}
