// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Primitives;

namespace PowerSharp.Animation;

/// <summary>
/// When an effect starts and how it runs (T20.11.05, FR-ANI-151, FR-ANI-270 to FR-ANI-273). It is a view of the node of the effect. Each change is one change of the presentation, and moves
/// the groups after the effect. A change throws <see cref="PowerSharp.Primitives.Diagnostics.FeatureNotSupportedException"/> while the structure of the timing is not canonical.
/// </summary>
public sealed class EffectTiming
{
    private readonly AnimationEffect _effect;

    internal EffectTiming(AnimationEffect effect)
    {
        _effect = effect;
    }

    /// <summary>Gets or sets how long the effect waits after its trigger.</summary>
    public TimeSpan Delay
    {
        get => TimeSpan.FromMilliseconds(EffectNodes.DelayOf(_effect.Node));
        set
        {
            uint delay = TemplateExpander.TimeOf(value, nameof(value)).Milliseconds!.Value;
            if (delay != EffectNodes.DelayOf(_effect.Node))
            {
                _effect.Edit(() => EffectNodes.SetDelay(_effect.Node, delay));
            }
        }
    }

    /// <summary>
    /// Gets or sets how long the effect takes to play once; <see langword="null"/> is without an end. What the effect consists of keeps its proportions. An effect that sets a value at once, such
    /// as Appear, does so at the end of the time.
    /// </summary>
    public TimeSpan? Duration
    {
        get => EffectDurations.Of(_effect.Node) is { } duration ? TimeSpan.FromMilliseconds(duration) : null;
        set
        {
            if (value is { } time && time <= TimeSpan.Zero)
            {
                throw new ArgumentOutOfRangeException(nameof(value), value, "The duration of an effect must be more than 0.");
            }

            long? duration = value is { } length ? Math.Max(1, TemplateExpander.TimeOf(length, nameof(value)).Milliseconds!.Value) : null;
            if (duration != EffectDurations.Of(_effect.Node))
            {
                _effect.Edit(() => EffectDurations.Set(_effect.Node, duration));
            }
        }
    }

    /// <summary>Gets or sets how often the effect plays.</summary>
    public EffectRepeat Repeat
    {
        get
        {
            RepeatCount? count = Get(static timing => timing.RepeatCount);
            TimeValue? time = Get(static timing => timing.RepeatDuration);
            if (time?.Time is { } limit && limit > TimeSpan.Zero)
            {
                return EffectRepeat.For(limit);
            }

            if (count?.IsIndefinite == true || time?.IsIndefinite == true)
            {
                return _effect.Node.Timing.EndConditionsOrNull?.Any(IsNextClick) == true ? EffectRepeat.UntilNextClick : EffectRepeat.UntilEndOfSlide;
            }

            return count?.Count is { } times && times > 0 && times != 1 ? EffectRepeat.Count(times) : EffectRepeat.None;
        }

        set
        {
            if (value == Repeat)
            {
                return;
            }

            Set(
                timing =>
                {
                    timing.RepeatCount = value.Kind switch
                    {
                        EffectRepeatKind.Count when value.Times != 1 => RepeatCount.FromCount(value.Times),
                        EffectRepeatKind.UntilNextClick or EffectRepeatKind.UntilEndOfSlide => RepeatCount.Indefinite,
                        _ => null,
                    };
                    timing.RepeatDuration = value.Kind == EffectRepeatKind.Time ? TimeValue.FromTimeSpan(value.Time) : null;
                    SetNextClick(timing, value.Kind == EffectRepeatKind.UntilNextClick);
                },
                static timing => timing.RepeatCount is not null || timing.RepeatDuration is not null,
                static timing =>
                {
                    timing.RepeatCount = null;
                    timing.RepeatDuration = null;
                });
        }
    }

    /// <summary>Gets or sets whether the shape goes back to how it was when the effect is done.</summary>
    public bool Rewind
    {
        get => _effect.Node.Timing.Fill == TimeNodeFill.Remove;
        set
        {
            if (value != Rewind)
            {
                _effect.Edit(() => _effect.Node.Timing.Fill = value ? TimeNodeFill.Remove : TimeNodeFill.Hold);
            }
        }
    }

    /// <summary>Gets or sets whether the effect plays backwards after it has played.</summary>
    public bool AutoReverse
    {
        get => Get(static timing => timing.AutoReverse) == true;
        set
        {
            if (value != AutoReverse)
            {
                Set(timing => timing.AutoReverse = value ? true : null, static timing => timing.AutoReverse is not null, static timing => timing.AutoReverse = null);
            }
        }
    }

    /// <summary>Gets or sets when the effect can start again.</summary>
    public TimeNodeRestart Restart
    {
        get => Get(static timing => timing.Restart) ?? TimeNodeRestart.Always;
        set
        {
            ModelProperty.ThrowIfUndefined(value, nameof(value));
            if (value == TimeNodeRestart.Unknown)
            {
                throw new ArgumentOutOfRangeException(nameof(value), value, "Set a value that a file can have.");
            }

            if (value != Restart)
            {
                Set(timing => timing.Restart = value, static timing => timing.Restart is not null, static timing => timing.Restart = null);
            }
        }
    }

    /// <summary>Gets or sets the speed; 200% is twice as fast.</summary>
    public Ratio Speed
    {
        get => Get(static timing => timing.Speed) ?? Ratio.FromPercent(100);
        set
        {
            if (value.Units <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(value), value, "The speed must be more than 0%.");
            }

            if (value != Speed)
            {
                Set(timing => timing.Speed = value.Units == Ratio.UnitsPerWhole ? null : value, static timing => timing.Speed is not null, static timing => timing.Speed = null);
            }
        }
    }

    /// <summary>Gets or sets in which part of the duration the effect gets faster. With <see cref="Decelerate"/> it is at most 100%.</summary>
    public Ratio Accelerate
    {
        get => Get(static timing => timing.Accelerate) ?? new Ratio(0);
        set
        {
            ThrowIfTooMuch(value, Decelerate);
            if (value != Accelerate)
            {
                Set(timing => timing.Accelerate = value.Units == 0 ? null : value, static timing => timing.Accelerate is not null, static timing => timing.Accelerate = null);
            }
        }
    }

    /// <summary>Gets or sets in which part of the duration the effect gets slower. With <see cref="Accelerate"/> it is at most 100%.</summary>
    public Ratio Decelerate
    {
        get => Get(static timing => timing.Decelerate) ?? new Ratio(0);
        set
        {
            ThrowIfTooMuch(value, Accelerate);
            if (value != Decelerate)
            {
                Set(timing => timing.Decelerate = value.Units == 0 ? null : value, static timing => timing.Decelerate is not null, static timing => timing.Decelerate = null);
            }
        }
    }

    /// <summary>
    /// Gets whether the behaviors of the effect differ in a value that the effect itself does not have, so that no single value describes it. What belongs to the look of a preset of the catalog,
    /// for example the way back of a pulse, does not count.
    /// </summary>
    public bool IsMixed
    {
        get
        {
            CommonTimeNode own = _effect.Node.Timing;
            CommonTimeNode[] inner = Inner();
            return Differs(own.RepeatCount, static timing => timing.RepeatCount)
                || Differs(own.RepeatDuration, static timing => timing.RepeatDuration)
                || Differs(own.AutoReverse, static timing => timing.AutoReverse)
                || Differs(own.Restart, static timing => timing.Restart)
                || Differs(own.Speed, static timing => timing.Speed)
                || Differs(own.Accelerate, static timing => timing.Accelerate)
                || Differs(own.Decelerate, static timing => timing.Decelerate);

            bool Differs<T>(T? value, Func<CommonTimeNode, T?> get)
                where T : struct
            {
                return value is null && inner.Select(get).Distinct().Skip(1).Any();
            }
        }
    }

    private static bool IsNextClick(TimeCondition condition)
    {
        return condition.Event == TriggerEvent.OnNext;
    }

    private static void SetNextClick(CommonTimeNode timing, bool isSet)
    {
        if (timing.EndConditionsOrNull is { } conditions)
        {
            for (int i = conditions.Count - 1; i >= 0; i--)
            {
                if (IsNextClick(conditions[i]))
                {
                    conditions.RemoveAt(i);
                }
            }
        }

        if (isSet)
        {
            timing.EndConditions.Add(new TimeCondition(TriggerEvent.OnNext, TimeValue.Zero, ElementReference.ForSlide()));
        }
    }

    private static void ThrowIfTooMuch(Ratio value, Ratio other)
    {
        if (value.Units < 0 || (long)value.Units + other.Units > Ratio.UnitsPerWhole)
        {
            throw new ArgumentOutOfRangeException(nameof(value), value, "The parts in which an effect gets faster and slower are at least 0% and together at most 100%; the other one is " + other + ".");
        }
    }

    // The behaviors, when their timing says something about the effect as a whole. That of a preset is part of its look.
    private CommonTimeNode[] Inner()
    {
        return TemplateExpander.Matches(_effect.Node) ? [] : [.. ((IEnumerable<TimeNode>?)_effect.Node.ChildrenOrNull ?? []).OfType<BehaviorNode>().Select(static behavior => behavior.Timing)];
    }

    // The value of the effect, or the one that all of its behaviors have (FR-ANI-273).
    private T? Get<T>(Func<CommonTimeNode, T?> get)
        where T : struct
    {
        if (get(_effect.Node.Timing) is { } own)
        {
            return own;
        }

        // Without a value on a behavior there is nothing to compare.
        if (_effect.Node.ChildrenOrNull?.Any(child => get(child.Timing) is not null) != true)
        {
            return null;
        }

        T?[] values = [.. Inner().Select(get).Distinct()];
        return values.Length == 1 ? values[0] : null;
    }

    // Sets a value on the effect (FR-ANI-272), and takes it from its behaviors, which would add to it.
    private void Set(Action<CommonTimeNode> set, Func<CommonTimeNode, bool> has, Action<CommonTimeNode> clear)
    {
        CommonTimeNode[] inner = [.. Inner().Where(has)];
        _effect.Edit(() =>
        {
            set(_effect.Node.Timing);
            foreach (CommonTimeNode timing in inner)
            {
                clear(timing);
            }
        });
    }
}
