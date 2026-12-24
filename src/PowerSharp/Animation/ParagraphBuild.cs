// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Animation;

/// <summary>How the text of a shape is built (<c>p:bldP@build</c>).</summary>
public enum ParagraphBuildKind
{
    /// <summary>The text comes with the shape.</summary>
    Whole,

    /// <summary>All paragraphs come at once.</summary>
    AllAtOnce,

    /// <summary>The paragraphs come one after another, down to <see cref="ParagraphBuild.Level"/>.</summary>
    Paragraph,

    /// <summary>The effects have been changed one by one.</summary>
    Custom,
}

/// <summary>How the text of a shape is built (<c>p:bldP</c>, FR-ANI-121).</summary>
public sealed class ParagraphBuild : BuildEntry
{
    private ParagraphBuildKind? _build;
    private uint? _level;
    private bool? _animateBackground;
    private bool? _autoUpdateBackground;
    private bool? _reverse;
    private TimeValue? _autoAdvance;

    /// <summary>Initializes an entry that is not part of a timing yet.</summary>
    /// <param name="shapeId">The ID of the shape.</param>
    /// <param name="groupId">The number of the group of effects.</param>
    public ParagraphBuild(uint shapeId, uint groupId = 0)
        : base(shapeId, groupId)
    {
        Templates = new ParagraphBuildTemplateList(this);
    }

    /// <summary>Gets or sets how the text is built (<c>build</c>); <see langword="null"/> means not declared, which is <see cref="ParagraphBuildKind.Whole"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a member of the enumeration.</exception>
    public ParagraphBuildKind? Build
    {
        get => _build;
        set
        {
            if (value is { } kind)
            {
                ModelProperty.ThrowIfUndefined(kind, nameof(value));
            }

            ModelProperty.Set(this, ref _build, value);
        }
    }

    /// <summary>Gets or sets the deepest level whose paragraphs come one after another, from 1 (<c>bldLvl</c>); <see langword="null"/> means not declared, which is 1.</summary>
    public uint? Level
    {
        get => _level;
        set => ModelProperty.Set(this, ref _level, value);
    }

    /// <summary>Gets or sets a value indicating whether the shape behind the text is animated too (<c>animBg</c>); <see langword="null"/> means not declared, which is <see langword="false"/>.</summary>
    public bool? AnimateBackground
    {
        get => _animateBackground;
        set => ModelProperty.Set(this, ref _animateBackground, value);
    }

    /// <summary>Gets or sets a value indicating whether <see cref="AnimateBackground"/> follows the fill of the shape (<c>autoUpdateAnimBg</c>); <see langword="null"/> means not declared, which is <see langword="true"/>.</summary>
    public bool? AutoUpdateBackground
    {
        get => _autoUpdateBackground;
        set => ModelProperty.Set(this, ref _autoUpdateBackground, value);
    }

    /// <summary>Gets or sets a value indicating whether the last paragraph comes first (<c>rev</c>); <see langword="null"/> means not declared, which is <see langword="false"/>.</summary>
    public bool? Reverse
    {
        get => _reverse;
        set => ModelProperty.Set(this, ref _reverse, value);
    }

    /// <summary>Gets or sets the time after which the next paragraph comes on its own (<c>advAuto</c>); <see langword="null"/> means not declared, which is <see cref="TimeValue.Indefinite"/>: on a click.</summary>
    public TimeValue? AutoAdvance
    {
        get => _autoAdvance;
        set => ModelProperty.Set(this, ref _autoAdvance, value);
    }

    /// <summary>Gets the effects for the paragraphs of each level that are added later (<c>p:tmplLst</c>), as layouts and masters have them.</summary>
    public ParagraphBuildTemplateList Templates { get; }
}

/// <summary>The templates of a <see cref="ParagraphBuild"/> (<c>p:tmplLst</c>).</summary>
public sealed class ParagraphBuildTemplateList : ModelCollection<ParagraphBuildTemplate>
{
    internal ParagraphBuildTemplateList(ParagraphBuild owner)
        : base(owner)
    {
    }

    /// <summary>Adds a template as the last one.</summary>
    /// <param name="template">The template, which no other list has.</param>
    /// <exception cref="ArgumentNullException"><paramref name="template"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException"><paramref name="template"/> is part of another list.</exception>
    public void Add(ParagraphBuildTemplate template)
    {
        ArgumentNullException.ThrowIfNull(template);
        AttachLast(template);
    }

    /// <summary>Removes a template.</summary>
    /// <param name="template">The template.</param>
    /// <returns><see langword="true"/> when the list had it.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="template"/> is <see langword="null"/>.</exception>
    public bool Remove(ParagraphBuildTemplate template)
    {
        ArgumentNullException.ThrowIfNull(template);
        return DetachItem(template);
    }
}

/// <summary>The effect that new paragraphs of one level get (<c>p:tmpl</c>).</summary>
public sealed class ParagraphBuildTemplate : ModelNode
{
    private uint? _level;

    /// <summary>Initializes a template that is not part of a list yet.</summary>
    /// <param name="effect">The effect, which is not part of a timing. Its nodes have no IDs.</param>
    /// <param name="level">The level of the paragraphs, from 1, or <see langword="null"/> when it is not declared: every level without a template of its own.</param>
    /// <exception cref="ArgumentNullException"><paramref name="effect"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException"><paramref name="effect"/> is part of a timing or of another template.</exception>
    public ParagraphBuildTemplate(TimeNode effect, uint? level = null)
    {
        ArgumentNullException.ThrowIfNull(effect);
        effect.ThrowIfCannotAttachTo(this);
        Effect = Adopt(effect);
        _level = level;
    }

    /// <summary>Gets the effect (the node of <c>p:tnLst</c>).</summary>
    public TimeNode Effect { get; }

    /// <summary>Gets or sets the level of the paragraphs (<c>lvl</c>); <see langword="null"/> means not declared, which is 0: every level without a template of its own.</summary>
    public uint? Level
    {
        get => _level;
        set => ModelProperty.Set(this, ref _level, value);
    }

    /// <summary>Gets or sets the element that the template was read from, or <see langword="null"/>. It is never changed.</summary>
    internal System.Xml.Linq.XElement? ReadFrom => ReadSource.Source;

    /// <summary>Gets or sets where the item was read from; the default value for one that was made.</summary>
    internal Formats.Pptx.Animation.TimingElement ReadSource { get; set; }
}
