// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.ComponentModel;
using PowerSharp.Formatting;
using PowerSharp.Themes;

namespace PowerSharp.SmartArt;

/// <summary>The property set of a point (<c>dgm:prSet</c>, SR-SMA-023 to SR-SMA-025). A member is <see langword="null"/> when the file does not declare it.</summary>
/// <remarks>Attributes and children the model does not know are in <see cref="ModelNode.Preserved"/>.</remarks>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public sealed class PointPropertySet : ModelNode
{
    private string? _presentationAssociationId;
    private string? _presentationName;
    private string? _styleLabel;
    private int? _styleIndex;
    private int? _styleCount;
    private string? _layoutTypeId;
    private string? _layoutCategoryId;
    private string? _quickStyleTypeId;
    private string? _quickStyleCategoryId;
    private string? _colorsTypeId;
    private string? _colorsCategoryId;
    private bool? _coherent3DOff;
    private string? _placeholderText;
    private bool? _isPlaceholder;
    private PointCustomPlacement? _customPlacement;
    private PointLayoutVariables? _layoutVariables;
    private ShapeStyleReference? _style;

    internal PointPropertySet()
    {
    }

    /// <summary>Gets the model ID of the data point that a presentation point belongs to (<c>presAssocID</c>).</summary>
    public string? PresentationAssociationId
    {
        get => _presentationAssociationId;
        internal set => SmartArtDataModel.SetIndexed(this, ref _presentationAssociationId, value);
    }

    /// <summary>Gets the name of the layout node that a presentation point is an instance of (<c>presName</c>).</summary>
    public string? PresentationName
    {
        get => _presentationName;
        internal set => ModelProperty.Set(this, ref _presentationName, value);
    }

    /// <summary>Gets the style label of a presentation point (<c>presStyleLbl</c>).</summary>
    public string? StyleLabel
    {
        get => _styleLabel;
        internal set => ModelProperty.Set(this, ref _styleLabel, value);
    }

    /// <summary>Gets the position of a presentation point among those with its style label (<c>presStyleIdx</c>); an absent value means -1.</summary>
    public int? StyleIndex
    {
        get => _styleIndex;
        internal set => ModelProperty.Set(this, ref _styleIndex, value);
    }

    /// <summary>Gets the number of presentation points with the style label (<c>presStyleCnt</c>); an absent value means -1.</summary>
    public int? StyleCount
    {
        get => _styleCount;
        internal set => ModelProperty.Set(this, ref _styleCount, value);
    }

    /// <summary>Gets the unique ID of the layout definition in use (<c>loTypeId</c>, on the document point).</summary>
    public string? LayoutTypeId
    {
        get => _layoutTypeId;
        internal set => ModelProperty.Set(this, ref _layoutTypeId, value);
    }

    /// <summary>Gets the category of the layout definition (<c>loCatId</c>).</summary>
    public string? LayoutCategoryId
    {
        get => _layoutCategoryId;
        internal set => ModelProperty.Set(this, ref _layoutCategoryId, value);
    }

    /// <summary>Gets the unique ID of the quick style in use (<c>qsTypeId</c>, on the document point).</summary>
    public string? QuickStyleTypeId
    {
        get => _quickStyleTypeId;
        internal set => ModelProperty.Set(this, ref _quickStyleTypeId, value);
    }

    /// <summary>Gets the category of the quick style (<c>qsCatId</c>).</summary>
    public string? QuickStyleCategoryId
    {
        get => _quickStyleCategoryId;
        internal set => ModelProperty.Set(this, ref _quickStyleCategoryId, value);
    }

    /// <summary>Gets the unique ID of the colors definition in use (<c>csTypeId</c>, on the document point).</summary>
    public string? ColorsTypeId
    {
        get => _colorsTypeId;
        internal set => ModelProperty.Set(this, ref _colorsTypeId, value);
    }

    /// <summary>Gets the category of the colors definition (<c>csCatId</c>).</summary>
    public string? ColorsCategoryId
    {
        get => _colorsCategoryId;
        internal set => ModelProperty.Set(this, ref _colorsCategoryId, value);
    }

    /// <summary>Gets whether the shape leaves the 3D scene that the diagram shares (<c>coherent3DOff</c>).</summary>
    public bool? Coherent3DOff
    {
        get => _coherent3DOff;
        internal set => ModelProperty.Set(this, ref _coherent3DOff, value);
    }

    /// <summary>Gets the prompt that an empty node shows (<c>phldrT</c>).</summary>
    public string? PlaceholderText
    {
        get => _placeholderText;
        internal set => ModelProperty.Set(this, ref _placeholderText, value);
    }

    /// <summary>Gets whether the point is a placeholder without content of its own (<c>phldr</c>).</summary>
    public bool? IsPlaceholder
    {
        get => _isPlaceholder;
        internal set => ModelProperty.Set(this, ref _isPlaceholder, value);
    }

    /// <summary>Gets the <c>cust*</c> attributes, or <see langword="null"/> when none is declared.</summary>
    public PointCustomPlacement? CustomPlacement
    {
        get => _customPlacement;
        internal set => ModelProperty.Set(this, ref _customPlacement, value == PointCustomPlacement.Empty ? null : value);
    }

    /// <summary>Gets the layout variables of the point (<c>dgm:presLayoutVars</c>), or <see langword="null"/> when the element is absent.</summary>
    public PointLayoutVariables? LayoutVariables
    {
        get => _layoutVariables;
        internal set => SetChild(ref _layoutVariables, value);
    }

    /// <summary>Gets the shape style reference of the point (<c>dgm:style</c>), or <see langword="null"/> when the element is absent.</summary>
    public ShapeStyleReference? Style
    {
        get => _style;
        internal set => SetChild(ref _style, value);
    }

    internal PointPropertySet Copy()
    {
        var copy = new PointPropertySet
        {
            _presentationAssociationId = _presentationAssociationId,
            _presentationName = _presentationName,
            _styleLabel = _styleLabel,
            _styleIndex = _styleIndex,
            _styleCount = _styleCount,
            _layoutTypeId = _layoutTypeId,
            _layoutCategoryId = _layoutCategoryId,
            _quickStyleTypeId = _quickStyleTypeId,
            _quickStyleCategoryId = _quickStyleCategoryId,
            _colorsTypeId = _colorsTypeId,
            _colorsCategoryId = _colorsCategoryId,
            _coherent3DOff = _coherent3DOff,
            _placeholderText = _placeholderText,
            _isPlaceholder = _isPlaceholder,
            _customPlacement = _customPlacement,
            LayoutVariables = _layoutVariables?.Copy(),
            Style = _style?.Copy(),
        };
        ShapeFormat.CopyPreserved(this, copy);
        return copy;
    }
}

/// <summary>
/// The <c>cust*</c> attributes of a <see cref="PointPropertySet"/> as the integers of the file (SR-SMA-024). A member is
/// <see langword="null"/> when the attribute is absent.
/// </summary>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public sealed record PointCustomPlacement
{
    internal static PointCustomPlacement Empty { get; } = new();

    /// <summary>Gets the rotation (<c>custAng</c>).</summary>
    public int? Angle { get; init; }

    /// <summary>Gets whether the shape is flipped vertically (<c>custFlipVert</c>).</summary>
    public bool? FlipVertical { get; init; }

    /// <summary>Gets whether the shape is flipped horizontally (<c>custFlipHor</c>).</summary>
    public bool? FlipHorizontal { get; init; }

    /// <summary>Gets the fixed width (<c>custSzX</c>).</summary>
    public int? SizeX { get; init; }

    /// <summary>Gets the fixed height (<c>custSzY</c>).</summary>
    public int? SizeY { get; init; }

    /// <summary>Gets the scale of the width (<c>custScaleX</c>).</summary>
    public int? ScaleX { get; init; }

    /// <summary>Gets the scale of the height (<c>custScaleY</c>).</summary>
    public int? ScaleY { get; init; }

    /// <summary>Gets whether the user fixed the text size (<c>custT</c>).</summary>
    public bool? CustomText { get; init; }

    /// <summary>Gets the horizontal offset in proportion to the shape (<c>custLinFactX</c>).</summary>
    public int? LinearFactorX { get; init; }

    /// <summary>Gets the vertical offset in proportion to the shape (<c>custLinFactY</c>).</summary>
    public int? LinearFactorY { get; init; }

    /// <summary>Gets the horizontal offset in proportion to the neighbor spacing (<c>custLinFactNeighborX</c>).</summary>
    public int? NeighborFactorX { get; init; }

    /// <summary>Gets the vertical offset in proportion to the neighbor spacing (<c>custLinFactNeighborY</c>).</summary>
    public int? NeighborFactorY { get; init; }

    /// <summary>Gets the scale of the radius in a cycle (<c>custRadScaleRad</c>).</summary>
    public int? RadialScale { get; init; }

    /// <summary>Gets the change of the angle in a cycle (<c>custRadScaleInc</c>).</summary>
    public int? RadialIncrement { get; init; }
}

/// <summary>The layout variables that a point declares (<c>dgm:presLayoutVars</c>, SR-SMA-025), in the order of the file.</summary>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public sealed class PointLayoutVariables : ModelNode
{
    private readonly VariableList _variables;

    internal PointLayoutVariables()
    {
        _variables = new VariableList(this);
    }

    /// <summary>Gets the declared variables.</summary>
    public IReadOnlyList<PointLayoutVariable> Variables => _variables;

    /// <summary>Returns the first variable with a name.</summary>
    /// <param name="name">The local name of the element, such as <c>dir</c> or <c>hierBranch</c>.</param>
    /// <returns>The variable, or <see langword="null"/> when the point does not declare it.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
    public PointLayoutVariable? Find(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        foreach (PointLayoutVariable variable in _variables)
        {
            if (string.Equals(variable.Name, name, StringComparison.Ordinal))
            {
                return variable;
            }
        }

        return null;
    }

    internal void Add(PointLayoutVariable variable)
    {
        _variables.AttachLast(variable);
    }

    // Puts a variable where the sequence of the schema has it.
    internal void Insert(PointLayoutVariable variable)
    {
        int index = 0;
        while (index < _variables.Count && VariableResolver.OrderOf(_variables[index].Name) <= VariableResolver.OrderOf(variable.Name))
        {
            index++;
        }

        _variables.AttachAt(index, variable);
    }

    internal bool Remove(PointLayoutVariable variable)
    {
        return _variables.DetachItem(variable);
    }

    internal PointLayoutVariables Copy()
    {
        var copy = new PointLayoutVariables();
        foreach (PointLayoutVariable variable in _variables)
        {
            copy.Add(variable.Copy());
        }

        ShapeFormat.CopyPreserved(this, copy);
        return copy;
    }

    private sealed class VariableList(PointLayoutVariables owner) : ModelCollection<PointLayoutVariable>(owner);
}

/// <summary>One layout variable of a point: an element of <c>dgm:presLayoutVars</c> with its <c>@val</c>.</summary>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public sealed class PointLayoutVariable : ModelNode
{
    private string? _value;

    internal PointLayoutVariable(string name, string? value)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        Name = name;
        _value = value;
    }

    /// <summary>Gets the local name of the element, such as <c>dir</c>.</summary>
    public string Name { get; }

    /// <summary>Gets the value as written, or <see langword="null"/> when the element has no <c>@val</c> and the schema default applies.</summary>
    public string? Value
    {
        get => _value;
        internal set => ModelProperty.Set(this, ref _value, value);
    }

    internal PointLayoutVariable Copy()
    {
        var copy = new PointLayoutVariable(Name, _value);
        ShapeFormat.CopyPreserved(this, copy);
        return copy;
    }
}
