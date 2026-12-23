// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Linq;
using PowerSharp.Formats.Pptx.Animation;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.Animation;

/// <summary>Makes effects from templates, and compares effects with them (T20.10.02, FR-ANI-176, FR-ANI-180, FR-ANI-282).</summary>
internal static class TemplateExpander
{
    /// <summary>Makes an effect.</summary>
    /// <param name="preset">The preset.</param>
    /// <param name="subtype">The number of the option.</param>
    /// <param name="target">What the effect animates.</param>
    /// <param name="options">What differs from the preset.</param>
    /// <returns>The effect, without a place, a node type and a group.</returns>
    public static ParallelTimeNode Expand(EffectPreset preset, int subtype, AnimationTarget target, EffectOptions options)
    {
        PresetTemplate template = preset.Template ?? throw NoTemplate(preset, nameof(preset));
        EffectSubtypeInfo info = preset.FindSubtype(subtype)
            ?? throw new ArgumentException("The effect " + preset.DisplayName + " has no option with the number " + subtype.ToString(CultureInfo.InvariantCulture) + ". Its options are: " + string.Join(", ", preset.Subtypes.Select(static known => known.Name + " " + known.Id.ToString(CultureInfo.InvariantCulture))) + ".", nameof(subtype));
        if (!info.HasTemplate)
        {
            throw new ArgumentException("An effect " + preset.DisplayName + " with the option " + info.Name + " cannot be created yet. These can: " + string.Join(", ", preset.Subtypes.Where(static known => known.HasTemplate).Select(static known => known.Name)) + ".", nameof(subtype));
        }

        Check(preset, template, options);
        var scope = new Scope(template, info, options, options.Duration is { } duration ? TimeOf(duration, nameof(options)) : preset.DefaultDuration ?? TimeValue.Indefinite);
        var effect = new ParallelTimeNode();
        CommonTimeNode timing = effect.Timing;
        timing.PresetId = preset.Key.PresetId;
        timing.PresetClass = preset.Key.Class;
        timing.PresetSubtype = subtype;
        timing.Fill = template.Fill;
        timing.Accelerate = template.Accelerate is { } accelerate ? Ratio.FromPercent(accelerate) : null;
        timing.Decelerate = template.Decelerate is { } decelerate ? Ratio.FromPercent(decelerate) : null;
        timing.Iterate = options.TextIteration ?? template.Iteration;
        timing.StartConditions.Add(new TimeCondition(delay: options.Delay is { } delay ? TimeOf(delay, nameof(options)) : TimeValue.Zero));
        foreach (TemplateBehavior behavior in template.Behaviors)
        {
            if (behavior.When is null || Array.IndexOf(behavior.When, subtype) >= 0)
            {
                effect.Children.Add(Create(behavior, scope, target));
            }
        }

        return effect;
    }

    /// <summary>Gets whether an effect consists of what its preset has. The IDs, the target and the values that can be chosen do not count, and neither do the settings of the effect itself.</summary>
    /// <param name="effect">The effect.</param>
    /// <returns>Whether it does.</returns>
    public static bool Matches(ParallelTimeNode effect)
    {
        CommonTimeNode timing = effect.Timing;
        if (timing.PresetClass is not { } effectClass || timing.PresetId is not { } id || EffectPresets.Find(effectClass, id) is not { Template: { } template } preset
            || preset.FindSubtype(timing.PresetSubtype ?? 0) is not { HasTemplate: true } info || BehaviorTargets.Resolve(effect) is not { } target
            || effect.ChildrenOrNull is not { } children)
        {
            return false;
        }

        ParallelTimeNode expected = Expand(preset, info.Id, target, OptionsOf(effect, template));
        TimeNodeList wanted = expected.Children;
        if (children.Count != wanted.Count)
        {
            return false;
        }

        var colors = new System.Collections.Generic.List<ColorSpec>();
        for (int i = 0; i < children.Count; i++)
        {
            if (children[i] is not BehaviorNode || TextOf(children[i], colors) != TextOf(wanted[i], colors))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Converts a time.</summary>
    /// <param name="time">The time.</param>
    /// <param name="parameter">The name of the parameter that has it.</param>
    /// <returns>The time in whole milliseconds.</returns>
    public static TimeValue TimeOf(TimeSpan time, string parameter)
    {
        double milliseconds = Math.Round(time.TotalMilliseconds, MidpointRounding.ToEven);
        return milliseconds is >= 0 and <= TimeValue.MaxMilliseconds
            ? TimeValue.FromMilliseconds((uint)milliseconds)
            : throw new ArgumentOutOfRangeException(parameter, time, "A time must be from 0 to " + TimeValue.MaxMilliseconds.ToString(CultureInfo.InvariantCulture) + " milliseconds.");
    }

    /// <summary>Creates the exception for a preset that the catalog knows by name only.</summary>
    /// <param name="preset">The preset.</param>
    /// <param name="parameter">The name of the parameter that has it.</param>
    /// <returns>The exception.</returns>
    public static ArgumentException NoTemplate(EffectPreset preset, string parameter)
    {
        string able = string.Join(", ", EffectPresets.All.Where(known => known.Key.Class == preset.Key.Class && known.Template is not null).Select(static known => known.Name));
        return new ArgumentException("An effect " + preset.DisplayName + " (" + preset.Key.Class + ") cannot be created yet. " + (able.Length == 0 ? "No preset of the class can." : "These presets of the class can: " + able + "."), parameter);
    }

    private static void Check(EffectPreset preset, PresetTemplate template, EffectOptions options)
    {
        string? unknown = options.Color is not null && !template.HasColor ? nameof(options.Color)
            : options.Angle is not null && !template.HasAngle ? nameof(options.Angle)
            : options.Amount is not null && !template.HasAmount ? nameof(options.Amount)
            : options.Path is not null && !template.HasPath ? nameof(options.Path)
            : options.FontName is not null && !template.HasFontName ? nameof(options.FontName)
            : null;
        if (unknown is not null)
        {
            throw new ArgumentException("The effect " + preset.DisplayName + " takes no " + unknown + ".", nameof(options));
        }

        if (options.Duration is { } duration && duration <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(options), duration, "The duration of an effect must be more than 0.");
        }

        if (options.FontName is { } font && string.IsNullOrWhiteSpace(font))
        {
            throw new ArgumentException("The name of the font of an effect cannot be empty.", nameof(options));
        }

        bool isOpacity = template.Behaviors.Any(static behavior => behavior.To.Kind == TemplateValueKind.Opacity);
        if (options.Amount is { } amount && (amount.Units < 0 || (isOpacity && amount.Units > Ratio.UnitsPerWhole)))
        {
            throw new ArgumentOutOfRangeException(nameof(options), amount, isOpacity ? "The transparency must be from 0% to 100%." : "The size cannot be negative.");
        }
    }

    private static BehaviorNode Create(TemplateBehavior source, Scope scope, AnimationTarget target)
    {
        BehaviorNode behavior;
        switch (source.Kind)
        {
            case TemplateBehaviorKind.Set:
                behavior = new SetBehavior { ToValue = source.To.Kind == TemplateValueKind.Color ? new ColorVariant(scope.Color!) : new StringVariant(scope.Text(source.To)!) };
                break;
            case TemplateBehaviorKind.Animate:
                var animate = new AnimateBehavior { CalcMode = source.CalcMode, ValueType = source.ValueType, FromValue = source.FromText, ToValue = source.ToText ?? (source.From.Kind == TemplateValueKind.None && source.To.Kind == TemplateValueKind.Amount ? scope.Fraction : null), ByValue = source.ByText };
                TemplateFrame[] frames = source.From.Kind == TemplateValueKind.None ? source.Frames : [new TemplateFrame(0, source.From), new TemplateFrame(Ratio.UnitsPerWhole, source.To)];
                foreach (TemplateFrame frame in frames)
                {
                    animate.Keyframes.Add(new AnimationKeyframe(KeyTime.FromRatio(new Ratio(frame.Time)), scope.Variant(frame.Value), frame.Formula));
                }

                behavior = animate;
                break;
            case TemplateBehaviorKind.Effect:
                behavior = new AnimateEffectBehavior { Transition = source.Transition, Filter = FilterSpec.Parse(scope.Text(source.Filter)!), PropertyList = scope.Text(source.Properties) };
                break;
            case TemplateBehaviorKind.Color:
                ColorSpec? to = source.To.Kind switch
                {
                    TemplateValueKind.Color => scope.Color,
                    TemplateValueKind.SchemeColor => ColorSpec.FromScheme((SchemeColor)source.To.Offset),
                    _ => null,
                };
                behavior = new AnimateColorBehavior { ColorSpace = source.ByColor is null ? ColorAnimationSpace.Rgb : ColorAnimationSpace.Hsl, Direction = ColorAnimationDirection.Clockwise, ToColor = to, ByOffset = source.ByColor };
                break;
            case TemplateBehaviorKind.Rotation:
                behavior = new AnimateRotationBehavior { By = source.By.Kind == TemplateValueKind.Angle ? scope.Angle : Angle.FromDegrees(source.By.Number) };
                break;
            case TemplateBehaviorKind.Scale:
                Ratio? by = source.By.Kind switch
                {
                    TemplateValueKind.None => null,
                    TemplateValueKind.Amount => scope.Amount,
                    _ => Ratio.FromPercent(source.By.Number),
                };
                behavior = new AnimateScaleBehavior { By = by is { } factor ? new ScalePoint(factor, factor) : null, From = PointOf(source.FromScale), To = PointOf(source.ToScale) };
                break;
            case TemplateBehaviorKind.Command:
                behavior = new CommandBehavior { Kind = source.Command, Command = source.CommandText };
                break;
            default:
                behavior = new AnimateMotionBehavior { Origin = MotionOrigin.Layout, Path = source.Path.Kind == TemplateValueKind.Text ? MotionPath.Parse(source.Path.Text!) : scope.Path, PathEditMode = MotionPathEditMode.Relative, PointTypes = string.Empty };
                break;
        }

        behavior.Target = target;
        behavior.Additive = source.Additive;
        behavior.Override = source.OverridesChildStyle ? BehaviorOverride.ChildStyle : null;
        behavior.RuntimeContext = source.RuntimeContext;
        foreach (string name in source.Attributes)
        {
            // Random Effects animates an attribute without a name.
            behavior.AttributeNames.AddRead(name);
        }

        CommonTimeNode timing = behavior.Timing;
        timing.Duration = scope.Time(source.Duration);
        timing.Fill = source.Fill;
        timing.AutoReverse = source.AutoReverse ? true : null;
        timing.Accelerate = source.Accelerate is { } accelerate ? Ratio.FromPercent(accelerate) : null;
        timing.Decelerate = source.Decelerate is { } decelerate ? Ratio.FromPercent(decelerate) : null;
        timing.TimeFilter = source.TimeFilter;
        if (source.Delay.Kind != TemplateValueKind.None)
        {
            timing.StartConditions.Add(new TimeCondition(delay: scope.Time(source.Delay)));
        }

        return behavior;
    }

    private static ScalePoint? PointOf((double X, double Y)? percent)
    {
        return percent is { } point ? new ScalePoint(Ratio.FromPercent(point.X), Ratio.FromPercent(point.Y)) : null;
    }

    // The values of an effect that its template lets one choose.
    private static EffectOptions OptionsOf(ParallelTimeNode effect, PresetTemplate template)
    {
        BehaviorNode[] behaviors = [.. effect.Children.OfType<BehaviorNode>()];
        Ratio? amount = null;
        if (template.HasAmount)
        {
            amount = behaviors.OfType<AnimateScaleBehavior>().FirstOrDefault()?.By?.X;
            if (behaviors.OfType<SetBehavior>().FirstOrDefault()?.ToValue is StringVariant text && double.TryParse(text.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double opacity) && opacity is >= 0 and <= 1)
            {
                amount = Ratio.FromFraction(1 - opacity);
            }

            amount = amount is { Units: < 0 } ? null : amount;
        }

        SetBehavior[] sets = [.. behaviors.OfType<SetBehavior>()];
        if (amount is null && template.HasAmount && behaviors.OfType<AnimateBehavior>().FirstOrDefault()?.ToValue is { } size
            && double.TryParse(size, NumberStyles.Float, CultureInfo.InvariantCulture, out double fraction) && fraction is >= 0 and <= 1000)
        {
            amount = Ratio.FromFraction(fraction);
        }

        return new EffectOptions
        {
            FontName = template.HasFontName ? (sets.FirstOrDefault()?.ToValue as StringVariant)?.Value : null,
            Duration = EffectDurations.Of(effect) is > 0 and { } duration ? TimeSpan.FromMilliseconds(duration) : null,
            Color = template.HasColor ? behaviors.OfType<AnimateColorBehavior>().FirstOrDefault()?.ToColor ?? sets.Select(static set => set.ToValue).OfType<ColorVariant>().FirstOrDefault()?.Value : null,
            Angle = template.HasAngle ? behaviors.OfType<AnimateRotationBehavior>().FirstOrDefault()?.By : null,
            Amount = amount,
            Path = template.HasPath ? behaviors.OfType<AnimateMotionBehavior>().FirstOrDefault()?.Path : null,
        };
    }

    private static string TextOf(TimeNode node, System.Collections.Generic.List<ColorSpec> colors)
    {
        System.Xml.Linq.XElement element = TimeNodeWriter.Write(node, hasId: false, [null, null], NumberOf);
        foreach (System.Xml.Linq.XElement target in element.Descendants(TimingXml.P + "tgtEl").ToArray())
        {
            target.Remove();
        }

        foreach (System.Xml.Linq.XElement offset in element.Descendants(TimingXml.P + "hsl").Concat(element.Descendants(TimingXml.P + "rgb")))
        {
            foreach (System.Xml.Linq.XAttribute attribute in offset.Attributes().Where(static attribute => attribute.Name.LocalName is "s" or "l" or "r" or "g" or "b").ToArray())
            {
                attribute.Value = ToStrictPrecision(attribute.Value);
            }
        }

        return element.ToString(System.Xml.Linq.SaveOptions.DisableFormatting);

        // The Strict class keeps two decimals of these percentages (ST_FixedPercentage), so the -12.549% of a preset comes back from a Strict file as -12.55%.
        static string ToStrictPrecision(string units)
        {
            return ((int)(Math.Round(int.Parse(units, CultureInfo.InvariantCulture) / 10m, MidpointRounding.AwayFromZero) * 10m)).ToString(CultureInfo.InvariantCulture);
        }

        int NumberOf(ColorSpec color)
        {
            int index = colors.IndexOf(color);
            if (index < 0)
            {
                index = colors.Count;
                colors.Add(color);
            }

            return index;
        }
    }

    // The values of the placeholders of one expansion.
    private sealed class Scope(PresetTemplate template, EffectSubtypeInfo subtype, EffectOptions options, TimeValue duration)
    {
        public ColorSpec? Color => options.Color ?? (template.Color is { } slot ? ColorSpec.FromScheme(slot) : null);

        public Angle Angle => options.Angle ?? Angle.FromDegrees(template.Angle ?? 0);

        public Ratio Amount => options.Amount ?? Ratio.FromPercent(template.Amount ?? 0);

        public MotionPath? Path => options.Path ?? (template.Path is { } text ? MotionPath.Parse(text) : null);

        public string Fraction => (Amount.Units / (decimal)Ratio.UnitsPerWhole).ToString("0.#####", CultureInfo.InvariantCulture);

        public TimeValue Time(TemplateValue value)
        {
            if (value.Kind == TemplateValueKind.Number)
            {
                return TimeValue.FromMilliseconds((uint)value.Number);
            }

            return duration.Milliseconds is { } milliseconds
                ? TimeValue.FromMilliseconds((uint)Math.Clamp(Math.Round(milliseconds * value.Number, MidpointRounding.ToEven) + value.Offset, 0, TimeValue.MaxMilliseconds))
                : TimeValue.Indefinite;
        }

        public string? Text(TemplateValue value)
        {
            return value.Kind switch
            {
                TemplateValueKind.None => null,
                TemplateValueKind.Variable => Text(subtype.Values[value.Offset]),
                TemplateValueKind.Number => value.Number.ToString(CultureInfo.InvariantCulture),
                TemplateValueKind.Font => options.FontName ?? template.FontName,
                TemplateValueKind.Opacity => value.Text + ((Ratio.UnitsPerWhole - Amount.Units) / (decimal)Ratio.UnitsPerWhole).ToString("0.#####", CultureInfo.InvariantCulture),
                _ => value.Text,
            };
        }

        public AnimVariant Variant(TemplateValue value)
        {
            TemplateValue resolved = value.Kind == TemplateValueKind.Variable ? subtype.Values[value.Offset] : value;
            return resolved.Kind switch
            {
                TemplateValueKind.Number => new FloatVariant((float)resolved.Number),
                TemplateValueKind.SchemeColor => new ColorVariant(ColorSpec.FromScheme((SchemeColor)resolved.Offset)),
                _ => new StringVariant(Text(resolved)!),
            };
        }
    }
}
