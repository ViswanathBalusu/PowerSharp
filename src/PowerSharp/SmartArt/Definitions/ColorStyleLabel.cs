// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.ComponentModel;

namespace PowerSharp.SmartArt;

/// <summary>The colors of the shapes with one style label (<c>dgm:styleLbl</c> of a colors definition; SR-SMA-081).</summary>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public sealed class ColorStyleLabel
{
    internal ColorStyleLabel()
    {
    }

    /// <summary>Gets the name (<c>@name</c>), such as <c>node1</c>.</summary>
    public string Name { get; internal init; } = string.Empty;

    /// <summary>Gets the fill colors (<c>dgm:fillClrLst</c>).</summary>
    public ColorList Fill { get; internal init; } = ColorList.Absent;

    /// <summary>Gets the line colors (<c>dgm:linClrLst</c>).</summary>
    public ColorList Line { get; internal init; } = ColorList.Absent;

    /// <summary>Gets the effect colors (<c>dgm:effectClrLst</c>).</summary>
    public ColorList Effect { get; internal init; } = ColorList.Absent;

    /// <summary>Gets the line colors of the text (<c>dgm:txLinClrLst</c>).</summary>
    public ColorList TextLine { get; internal init; } = ColorList.Absent;

    /// <summary>Gets the fill colors of the text (<c>dgm:txFillClrLst</c>).</summary>
    public ColorList TextFill { get; internal init; } = ColorList.Absent;

    /// <summary>Gets the effect colors of the text (<c>dgm:txEffectClrLst</c>).</summary>
    public ColorList TextEffect { get; internal init; } = ColorList.Absent;

    /// <summary>Gets what the element keeps only to be written back.</summary>
    public DefinitionPreservation Preservation { get; internal init; } = DefinitionPreservation.None;
}
