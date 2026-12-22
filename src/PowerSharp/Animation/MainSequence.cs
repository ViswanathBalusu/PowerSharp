// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;

namespace PowerSharp.Animation;

/// <summary>The effects that play when someone clicks to go on.</summary>
public sealed class MainSequence : AnimationSequence
{
    internal MainSequence(SlideTiming timing)
        : base(timing)
    {
    }

    /// <inheritdoc/>
    public override SequenceTimeNode? Node => CanonicalNodes.FindMainSequence(Timing);

    /// <summary>Gets how many clicks it takes to play every effect.</summary>
    public int ClickCount => Node?.ChildrenOrNull?.Count(static click => click.Timing.StartConditionsOrNull?.Any(static condition => condition.Event == TriggerEvent.OnBegin) != true) ?? 0;

    private protected override object Identity => Timing;

    internal override SequenceTimeNode GetOrAddNode()
    {
        return CanonicalNodes.MainSequence(Timing);
    }
}

// The effects of the main sequence (T20.11.01, FR-ANI-140).
public sealed partial class SlideTiming
{
    /// <summary>Gets the effects that play on clicks. The timing gets the sequence with the first effect that is added.</summary>
    public MainSequence MainSequence => new(this);

    /// <summary>Throws when the effects cannot be changed through the sequences (FR-ANI-153).</summary>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.FeatureNotSupportedException">The structure is not canonical.</exception>
    internal void ThrowIfNotCanonical()
    {
        ThrowIfReadOnly();
        CanonicalReport report = GetCanonicalReport();
        if (report.IsCanonical)
        {
            return;
        }

        string node = report.Node is { } first ? "The time node " + first.Timing.Id.ToString(System.Globalization.CultureInfo.InvariantCulture) + " is the first that differs: " : string.Empty;
        throw new PowerSharp.Primitives.Diagnostics.FeatureNotSupportedException(
            PowerSharp.Diagnostics.DiagnosticDescriptors.TimingTreeIsNotCanonical.Code,
            "The effects of " + DiagnosticName + " are not in the structure of PowerPoint, so that they can only be read. " + node + report.Reason + " Call Normalize() first, or change the nodes under Root.");
    }
}
