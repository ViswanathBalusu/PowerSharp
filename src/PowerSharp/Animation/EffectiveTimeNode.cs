// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives;

namespace PowerSharp.Animation;

/// <summary>
/// The value of one property of a time node with the default of spec 20 section 6.1 applied, and whether the node declares it
/// (<see cref="CommonTimeNode.GetEffective"/>, FR-ANI-030).
/// </summary>
/// <typeparam name="T">The type of the value.</typeparam>
/// <param name="Value">The declared value, or the default when the node does not declare the property.</param>
/// <param name="IsDeclared"><see langword="true"/> when the node declares the property, <see langword="false"/> when <paramref name="Value"/> is the default.</param>
public readonly record struct EffectiveProperty<T>(T Value, bool IsDeclared);

/// <summary>
/// The properties of a time node that have a default, with the defaults of spec 20 section 6.1 applied (FR-ANI-030): a snapshot
/// of the node at the time of <see cref="CommonTimeNode.GetEffective"/>.
/// </summary>
/// <remarks>
/// <para>
/// The defaults are the schema defaults except where section 6.1 says otherwise. <see cref="Restart"/> is
/// <see cref="TimeNodeRestart.Never"/> for the root of the timing (PowerPoint writes <c>restart="never"</c> on <c>tmRoot</c>) and
/// <see cref="TimeNodeRestart.Always"/> for every other node. <see cref="Duration"/> has no value (<see langword="null"/>) for a
/// container without <c>dur</c>, whose duration is implicit from its children (section 6.5); a leaf node without <c>dur</c> is
/// indefinite, except where its kind says otherwise.
/// </para>
/// <para>
/// A property that the file declares with an unknown token has the value <c>Unknown</c> and counts as declared.
/// </para>
/// </remarks>
/// <param name="Duration">The simple duration; <see langword="null"/> when the node has no <c>dur</c> and takes its duration from its children.</param>
/// <param name="RepeatCount">The number of repetitions; one when absent.</param>
/// <param name="RepeatDuration">The time during which the node repeats; <see langword="null"/> when absent, which means none.</param>
/// <param name="Speed">The speed of the local time; 100% when absent.</param>
/// <param name="Accelerate">The acceleration fraction; 0 when absent.</param>
/// <param name="Decelerate">The deceleration fraction; 0 when absent.</param>
/// <param name="AutoReverse">Whether the node plays backwards after it played forwards; <see langword="false"/> when absent.</param>
/// <param name="Restart">What the node does when it is started while active; <see cref="TimeNodeRestart.Never"/> for the root, otherwise <see cref="TimeNodeRestart.Always"/>.</param>
/// <param name="Fill">What the node does after its active duration; <see cref="TimeNodeFill.Remove"/> when absent.</param>
/// <param name="SyncBehavior">How the node is synchronized with its parent; <see cref="TimeNodeSync.CanSlip"/> when absent.</param>
/// <param name="MasterRelation">The click the node is related to; <see langword="null"/> when absent, which means none.</param>
/// <param name="Display">Whether the target is displayed while the node is active; <see langword="true"/> when absent.</param>
public sealed record EffectiveTimeNode(
    EffectiveProperty<TimeValue?> Duration,
    EffectiveProperty<RepeatCount> RepeatCount,
    EffectiveProperty<TimeValue?> RepeatDuration,
    EffectiveProperty<Ratio> Speed,
    EffectiveProperty<Ratio> Accelerate,
    EffectiveProperty<Ratio> Decelerate,
    EffectiveProperty<bool> AutoReverse,
    EffectiveProperty<TimeNodeRestart> Restart,
    EffectiveProperty<TimeNodeFill> Fill,
    EffectiveProperty<TimeNodeSync> SyncBehavior,
    EffectiveProperty<MasterRelation?> MasterRelation,
    EffectiveProperty<bool> Display);
