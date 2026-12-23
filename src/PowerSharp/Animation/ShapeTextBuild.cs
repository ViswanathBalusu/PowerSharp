// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.RichText;
using PowerSharp.Shapes;

namespace PowerSharp.Animation;

/// <summary>How the text of a shape comes in (FR-ANI-190).</summary>
public enum TextBuildKind
{
    /// <summary>With the shape, as one object.</summary>
    AsOneObject,

    /// <summary>Each paragraph has an effect, and all start together.</summary>
    AllParagraphsAtOnce,

    /// <summary>One paragraph after the other, the deeper ones with the paragraph that they belong to.</summary>
    ByLevel,

    /// <summary>Single paragraphs have effects of their own, or the file has a build that is none of the others.</summary>
    Custom,
}

/// <summary>
/// The effects of a shape that make up one build of its text (FR-ANI-190 to FR-ANI-195). It is a view of a <see cref="ParagraphBuild"/> and of the effects with its group ID; two views of the same entry
/// are equal. A shape can have several, for example one that comes in and one that goes out.
/// </summary>
public sealed partial class ShapeTextBuild
{
    /// <summary>The deepest level by which the paragraphs can come in.</summary>
    public const int MaxLevel = 5;

    private readonly SlideTiming _timing;

    internal ShapeTextBuild(SlideTiming timing, ParagraphBuild entry)
    {
        _timing = timing;
        Entry = entry;
    }

    /// <summary>Gets the entry of the build list.</summary>
    public ParagraphBuild Entry { get; }

    /// <summary>Gets the shape, or <see langword="null"/> when the page has none with the ID.</summary>
    public AutoShape? Shape => _timing.FindAncestor<SlideBase>()?.Shapes.FindById(Entry.ShapeId) as AutoShape;

    /// <summary>Gets the effects in document order.</summary>
    public IReadOnlyList<AnimationEffect> Effects => [.. Nodes().Select(node => new AnimationEffect(_timing, node))];

    /// <summary>Gets how the text comes in.</summary>
    public TextBuildKind Kind => Entry.Build switch
    {
        ParagraphBuildKind.AllAtOnce => TextBuildKind.AllParagraphsAtOnce,
        ParagraphBuildKind.Paragraph => IsWhole() ? TextBuildKind.ByLevel : TextBuildKind.Custom,
        ParagraphBuildKind.Custom => TextBuildKind.Custom,
        _ => Nodes().TrueForAll(static node => BehaviorTargets.Resolve(node) is ShapeTarget target && (target.Sub is null || target.Sub == TextTargets.WholeText)) ? TextBuildKind.AsOneObject : TextBuildKind.Custom,
    };

    /// <summary>Gets the level, from 1, up to which each paragraph comes in by itself, or <see langword="null"/> when <see cref="Kind"/> is not <see cref="TextBuildKind.ByLevel"/>.</summary>
    public int? Level => Kind == TextBuildKind.ByLevel ? (int)Math.Clamp(Entry.Level ?? 1, 1, 9) : null;

    /// <summary>Gets or sets whether the fill and the line of the shape are animated too (FR-ANI-193). In a build by paragraph they have an effect of their own, before the paragraphs or, when the text goes out, after them.</summary>
    /// <exception cref="InvalidOperationException">The shape has neither a fill nor a line, the effect changes the text only, or the build is <see cref="TextBuildKind.Custom"/>.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.FeatureNotSupportedException">The structure of the timing is not canonical.</exception>
    public bool AnimateBackground
    {
        get => Entry.AnimateBackground == true;
        set
        {
            if (value != AnimateBackground)
            {
                SetBackground(value);
            }
        }
    }

    /// <summary>Gets or sets whether the last paragraph comes first (FR-ANI-194).</summary>
    /// <exception cref="InvalidOperationException">The build is <see cref="TextBuildKind.Custom"/>.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.FeatureNotSupportedException">The structure of the timing is not canonical.</exception>
    public bool Reverse
    {
        get => Entry.Reverse == true;
        set
        {
            if (value != Reverse)
            {
                ThrowIfCustom();
                Rebuild(Kind, Level ?? 1, keepsEffects: true, () => Entry.Reverse = value ? true : null);
            }
        }
    }

    /// <summary>Gets or sets the time after which each part comes by itself, or <see langword="null"/> when the parts wait for a click (FR-ANI-195).</summary>
    /// <exception cref="ArgumentOutOfRangeException">The time is negative or too long.</exception>
    /// <exception cref="InvalidOperationException">The build is <see cref="TextBuildKind.Custom"/>.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.FeatureNotSupportedException">The structure of the timing is not canonical.</exception>
    public TimeSpan? AutoAdvance
    {
        get => Entry.AutoAdvance?.Milliseconds is { } milliseconds ? TimeSpan.FromMilliseconds(milliseconds) : null;
        set
        {
            TimeValue? time = value is { } span ? TemplateExpander.TimeOf(span, nameof(value)) : null;
            if (time == Entry.AutoAdvance)
            {
                return;
            }

            ThrowIfCustom();
            Rebuild(Kind, Level ?? 1, keepsEffects: true, () =>
            {
                Entry.AutoAdvance = time;
                Entry.AutoUpdateBackground = false;
            });
        }
    }

    /// <summary>Animates the shape with its text as one object. The effect is the first one of the build.</summary>
    /// <exception cref="InvalidOperationException">The effects or the shape were removed.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.FeatureNotSupportedException">The structure of the timing is not canonical.</exception>
    public void ShowAsOneObject()
    {
        Rebuild(TextBuildKind.AsOneObject, 1, keepsEffects: false, null);
    }

    /// <summary>Gives each paragraph an effect as the first one of the build; all start together.</summary>
    /// <exception cref="InvalidOperationException">The shape has no text, or it or the effects were removed.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.FeatureNotSupportedException">The structure of the timing is not canonical.</exception>
    public void ShowAllParagraphsAtOnce()
    {
        Rebuild(TextBuildKind.AllParagraphsAtOnce, 1, keepsEffects: false, null);
    }

    /// <summary>Gives each paragraph an effect as the first one of the build. Paragraphs up to a level start on a click, and the deeper ones with the paragraph before them.</summary>
    /// <param name="level">The level, from 1 to <see cref="MaxLevel"/>.</param>
    /// <exception cref="ArgumentOutOfRangeException">There is no such level.</exception>
    /// <exception cref="InvalidOperationException">The shape has no text, or it or the effects were removed.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.FeatureNotSupportedException">The structure of the timing is not canonical.</exception>
    public void ShowByLevel(int level = 1)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(level, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(level, MaxLevel);
        Rebuild(TextBuildKind.ByLevel, level, keepsEffects: false, null);
    }

    /// <inheritdoc/>
    public override bool Equals(object? obj)
    {
        return obj is ShapeTextBuild other && ReferenceEquals(Entry, other.Entry);
    }

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        return System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(Entry);
    }

    private List<ParallelTimeNode> Nodes()
    {
        return EffectNodes.OfGroup(_timing, Entry.ShapeId, Entry.GroupId);
    }

    // A build by paragraph in which only some paragraphs have an effect is one of single paragraphs: PowerPoint writes the same kind for both.
    private bool IsWhole()
    {
        if (Shape is not { } shape)
        {
            return true;
        }

        ParagraphRangeSubTarget[] ranges = [.. Nodes().Select(static node => (BehaviorTargets.Resolve(node) as ShapeTarget)?.Sub).OfType<ParagraphRangeSubTarget>()];
        return Plan(shape, TextBuildKind.ByLevel, 1, isReverse: false, hasBackground: false, isExit: false).TrueForAll(part => part.Sub is not ParagraphRangeSubTarget wanted || Array.Exists(ranges, range => range.Start <= wanted.Start && range.End >= wanted.End));
    }

    private void ThrowIfCustom()
    {
        if (Kind == TextBuildKind.Custom)
        {
            throw new InvalidOperationException("The paragraphs have effects of their own. Choose a build first, for example with ShowByLevel.");
        }
    }
}

// The text builds of a page (FR-ANI-190).
public sealed partial class SlideTiming
{
    /// <summary>Gets the builds of the text of shapes, in the order of the build list.</summary>
    public IReadOnlyList<ShapeTextBuild> TextBuilds => [.. (BuildsOrNull ?? Enumerable.Empty<BuildEntry>()).OfType<ParagraphBuild>().Select(entry => new ShapeTextBuild(this, entry))];

    /// <summary>Gets the builds of the text of a shape.</summary>
    /// <param name="shape">The shape.</param>
    /// <returns>The builds; there is none when no effect animates the shape.</returns>
    public IReadOnlyList<ShapeTextBuild> GetTextBuilds(Shape shape)
    {
        ArgumentNullException.ThrowIfNull(shape);
        return shape.HasId && ReferenceEquals(shape.FindAncestor<SlideBase>(), FindAncestor<SlideBase>()) ? [.. TextBuilds.Where(build => build.Entry.ShapeId == shape.Id)] : [];
    }
}

// The text build that an effect belongs to (FR-ANI-190).
public sealed partial class AnimationEffect
{
    /// <summary>Gets the build of the text that the effect is a part of, or <see langword="null"/> for an effect of a shape that has no text or of a part of a graphic.</summary>
    public ShapeTextBuild? TextBuild =>
        Node.Timing.GroupId is { } group && EffectNodes.ShapeOf(Node) is { } shape && _timing.BuildsOrNull?.Find(shape, group) is ParagraphBuild entry ? new ShapeTextBuild(_timing, entry) : null;
}
