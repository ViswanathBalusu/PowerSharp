// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Animation;

/// <summary>How a target comes in or goes out through a filter (FR-ANI-419). The record is immutable.</summary>
/// <param name="Kind">The kind of filter; <see cref="FilterKind.Fade"/> also stands for one that is not known.</param>
/// <param name="Parameter">The direction or form, or <see langword="null"/>.</param>
/// <param name="Spokes">The number of spokes of a wheel, or <see langword="null"/>.</param>
/// <param name="Progress">How much of the target shows, from 0 for nothing to 1 for everything.</param>
/// <param name="IsOut">Whether the target goes out.</param>
/// <param name="Seed">The seed of a filter that uses random places, which is the same for every frame of an effect.</param>
public sealed record FilterState(FilterKind Kind, FilterParameter? Parameter, int? Spokes, double Progress, bool IsOut, long Seed)
{
    /// <summary>Gets the list of properties of the filter as the file has it, or <see langword="null"/>.</summary>
    public string? PropertyList { get; init; }
}

/// <summary>A behavior that puts a filter on its target.</summary>
/// <param name="kind">The kind of filter.</param>
/// <param name="parameter">The direction or form.</param>
/// <param name="spokes">The number of spokes.</param>
/// <param name="isOut">Whether the target goes out.</param>
/// <param name="progress">The progress that the file gives in place of the one of the time, or <see langword="null"/>.</param>
/// <param name="properties">The list of properties.</param>
internal sealed class FilterProgram(FilterKind kind, FilterParameter? parameter, int? spokes, bool isOut, double? progress, string? properties) : BehaviorProgram
{
    /// <inheritdoc/>
    public override bool IsConstant => progress is not null;

    /// <inheritdoc/>
    public override VisualChange Change => kind is FilterKind.Fade or FilterKind.Dissolve ? VisualChange.Fade : VisualChange.Wipe;

    /// <inheritdoc/>
    public override void Apply(ref SlotValues values, Slot slot, in BehaviorMoment moment)
    {
        double done = progress ?? moment.Progress;
        values.Filter = new FilterState(kind, parameter, spokes, isOut ? 1 - done : done, isOut, unchecked((long)moment.Random.Seed)) { PropertyList = properties };
    }
}
