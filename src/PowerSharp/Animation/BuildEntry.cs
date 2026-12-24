// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Animation;

/// <summary>How the text, the chart or the diagram of a shape is built up by the effects of one group (an entry of <c>p:bldLst</c>, FR-ANI-120).</summary>
[ModelHierarchy]
public abstract class BuildEntry : ModelNode
{
    private bool? _uiExpand;

    private protected BuildEntry(uint shapeId, uint groupId)
    {
        ShapeId = shapeId;
        GroupId = groupId;
    }

    /// <summary>Gets the ID of the shape (<c>spid</c>).</summary>
    public uint ShapeId { get; }

    /// <summary>Gets the number of the group of effects (<c>grpId</c>): the effects with the same <see cref="CommonTimeNode.GroupId"/> on the shape belong to the entry.</summary>
    public uint GroupId { get; }

    /// <summary>Gets or sets a value indicating whether the animation pane shows the effects one by one (<c>uiExpand</c>); <see langword="null"/> means not declared, which is <see langword="false"/>.</summary>
    public bool? UiExpand
    {
        get => _uiExpand;
        set => ModelProperty.Set(this, ref _uiExpand, value);
    }

    /// <summary>Gets or sets the element that the entry was read from, or <see langword="null"/>. It is never changed.</summary>
    internal System.Xml.Linq.XElement? ReadFrom => ReadSource.Source;

    /// <summary>Gets or sets where the item was read from; the default value for one that was made.</summary>
    internal Formats.Pptx.Animation.TimingElement ReadSource { get; set; }

    /// <inheritdoc />
    internal override void BeforeChangeRecorded()
    {
        ReadSource.MarkChanged();
    }
}
