// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives;

namespace PowerSharp.Animation;

// The effective values of the common time node (T20.04.06, FR-ANI-030, spec 20 section 6.1).
public sealed partial class CommonTimeNode
{
    /// <summary>
    /// Returns the properties of the node that have a default with the defaults of spec 20 section 6.1 applied, and for each whether the
    /// node declares it (FR-ANI-030). The result is a snapshot; it does not change when the node does.
    /// </summary>
    /// <returns>The effective values.</returns>
    public EffectiveTimeNode GetEffective()
    {
        TimeValue? duration = _duration ?? Node.DefaultDuration;
        return new EffectiveTimeNode(
            new EffectiveProperty<TimeValue?>(duration, _duration is not null),
            new EffectiveProperty<RepeatCount>(RepeatCount ?? Animation.RepeatCount.One, RepeatCount is not null),
            new EffectiveProperty<TimeValue?>(RepeatDuration, RepeatDuration is not null),
            new EffectiveProperty<Ratio>(Speed ?? Ratio.One, Speed is not null),
            new EffectiveProperty<Ratio>(Accelerate ?? Ratio.Zero, Accelerate is not null),
            new EffectiveProperty<Ratio>(_decelerate ?? Ratio.Zero, _decelerate is not null),
            new EffectiveProperty<bool>(AutoReverse ?? false, AutoReverse is not null),
            new EffectiveProperty<TimeNodeRestart>(Restart ?? (IsRoot ? TimeNodeRestart.Never : TimeNodeRestart.Always), Restart is not null),
            new EffectiveProperty<TimeNodeFill>(Fill ?? TimeNodeFill.Remove, Fill is not null),
            new EffectiveProperty<TimeNodeSync>(SyncBehavior ?? TimeNodeSync.CanSlip, SyncBehavior is not null),
            new EffectiveProperty<MasterRelation?>(MasterRelation, MasterRelation is not null),
            new EffectiveProperty<bool>(Display ?? true, Display is not null));
    }

    // The root of the timing: the node that holds the root slot, or one that declares nodeType tmRoot (PowerPoint writes
    // restart="never" on it).
    private bool IsRoot => NodeType == TimeNodeType.TimingRoot || ReferenceEquals(Node.FindTiming()?.RootOrNull, Node);
}
