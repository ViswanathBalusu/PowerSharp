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
        TimeValue? duration = _duration ?? _node.DefaultDuration;
        return new EffectiveTimeNode(
            new EffectiveProperty<TimeValue?>(duration, _duration is not null),
            new EffectiveProperty<RepeatCount>(_repeatCount ?? Animation.RepeatCount.One, _repeatCount is not null),
            new EffectiveProperty<TimeValue?>(_repeatDuration, _repeatDuration is not null),
            new EffectiveProperty<Ratio>(_speed ?? Ratio.One, _speed is not null),
            new EffectiveProperty<Ratio>(_accelerate ?? Ratio.Zero, _accelerate is not null),
            new EffectiveProperty<Ratio>(_decelerate ?? Ratio.Zero, _decelerate is not null),
            new EffectiveProperty<bool>(_autoReverse ?? false, _autoReverse is not null),
            new EffectiveProperty<TimeNodeRestart>(_restart?.Value ?? (IsRoot ? TimeNodeRestart.Never : TimeNodeRestart.Always), _restart is not null),
            new EffectiveProperty<TimeNodeFill>(_fill?.Value ?? TimeNodeFill.Remove, _fill is not null),
            new EffectiveProperty<TimeNodeSync>(_syncBehavior?.Value ?? TimeNodeSync.CanSlip, _syncBehavior is not null),
            new EffectiveProperty<MasterRelation?>(_masterRelation?.Value, _masterRelation is not null),
            new EffectiveProperty<bool>(_display ?? true, _display is not null));
    }

    // The root of the timing: the node that holds the root slot, or one that declares nodeType tmRoot (PowerPoint writes
    // restart="never" on it).
    private bool IsRoot => _nodeType is { Value: TimeNodeType.TimingRoot } || ReferenceEquals(_node.FindTiming()?.RootOrNull, _node);
}
