// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Text.Json;
using PowerSharp.AgentInterface.Operations.Media;
using PowerSharp.Animation;
using PowerSharp.Media;
using PowerSharp.Shapes;
using static PowerSharp.AgentInterface.Operations.Animations.AnimationErrorCodes;

namespace PowerSharp.AgentInterface.Operations.Animations;

/// <summary>Where the trigger of an effect of an operation leads: the trigger of the effect and the sequence that it is in.</summary>
internal sealed record TriggerChoice(EffectTrigger Trigger, Shape? Shape, MediaBookmark? Bookmark);

/// <summary>What the animation operations share: names of the catalog, triggers, sounds and the refs of effects.</summary>
internal static class AnimationOperationSupport
{
    private static readonly string[] s_triggers = ["onClick", "withPrevious", "afterPrevious"];

    public static string CamelCase<T>(T value)
        where T : struct, Enum
    {
        string name = value.ToString();
        return char.ToLowerInvariant(name[0]) + name[1..];
    }

    public static bool TryEnum<T>(string? text, out T value)
        where T : struct, Enum
    {
        return Enum.TryParse(text, ignoreCase: true, out value) && Enum.IsDefined(value) && !char.IsAsciiDigit(text![0]);
    }

    /// <summary>The preset that <c>effect</c> names: a name or alias, or <c>{ class, presetId, subtype }</c> (FR-ANI-921).</summary>
    public static bool TryPreset(ValidationContext context, JsonElement effect, string? effectClass, string pointer, [NotNullWhen(true)] out EffectPreset? preset, out int? subtype)
    {
        preset = null;
        subtype = null;
        EffectClass? wanted = null;
        if (effectClass is not null)
        {
            wanted = ClassOf(effectClass);
            if (wanted is null)
            {
                Report(context, UnknownPreset, "/class", "The class is not known.", ["entrance", "exit", "emphasis", "path"], effectClass);
                return false;
            }
        }

        if (effect.ValueKind == JsonValueKind.Object)
        {
            EffectClass? of = effect.TryGetProperty("class", out JsonElement name) && name.ValueKind == JsonValueKind.String ? ClassOf(name.GetString()!) : null;
            if (of is null || !effect.TryGetProperty("presetId", out JsonElement id) || !id.TryGetInt32(out int number) || EffectPresets.Find(of.Value, number) is not { } found)
            {
                Report(context, UnknownPreset, pointer, "No preset has this class and number.", ["{ class, presetId, subtype }"], effect.GetRawText());
                return false;
            }

            preset = found;
            subtype = effect.TryGetProperty("subtype", out JsonElement of2) && of2.TryGetInt32(out int asked) ? asked : null;
            return true;
        }

        string? text = effect.ValueKind == JsonValueKind.String ? effect.GetString() : null;
        EffectPreset[] candidates = [.. EffectPresets.All.Where(one => (wanted is null || one.Key.Class == wanted) && text is not null
            && (string.Equals(one.Name, text, StringComparison.OrdinalIgnoreCase) || one.Aliases.Contains(text, StringComparer.OrdinalIgnoreCase)))];
        if (candidates.Length == 1)
        {
            preset = candidates[0];
            return true;
        }

        if (candidates.Length == 0)
        {
            Report(context, UnknownPreset, pointer, "No preset has this name.", Closest(text, wanted), text, "The names are in the description of effect in the schema of setAnimation.");
            return false;
        }

        Report(context, UnknownPreset, "/class", "The name belongs to presets of several classes.", [.. candidates.Select(static one => ClassName(one.Key.Class))], text, "Give class.");
        return false;
    }

    // The names that start like the one asked for, or else the usual ones of the class.
    private static string[] Closest(string? text, EffectClass? wanted)
    {
        string start = text is { Length: > 2 } ? text[..3] : text ?? string.Empty;
        string[] names = [.. EffectPresets.All.Where(one => one.Template is not null && (wanted is null || one.Key.Class == wanted)).Select(static one => one.Name).Distinct(StringComparer.Ordinal)];
        string[] alike = [.. names.Where(name => start.Length > 0 && name.StartsWith(start, StringComparison.OrdinalIgnoreCase))];
        return [.. (alike.Length > 0 ? alike : names).Take(8)];
    }

    public static string ClassName(EffectClass effectClass)
    {
        return effectClass == EffectClass.MotionPath ? "path" : CamelCase(effectClass);
    }

    public static EffectClass? ClassOf(string name)
    {
        return name switch
        {
            "entrance" => EffectClass.Entrance,
            "exit" => EffectClass.Exit,
            "emphasis" => EffectClass.Emphasis,
            "path" or "motionPath" => EffectClass.MotionPath,
            "media" or "mediaCall" => EffectClass.MediaCall,
            "verb" or "oleVerb" => EffectClass.OleVerb,
            _ => null,
        };
    }

    /// <summary>The key of a preset with a subtype given by name or number; <see langword="null"/> takes the usual one.</summary>
    public static bool TryKey(ValidationContext context, EffectPreset preset, string? subtype, int? number, string pointer, out EffectPresetKey key)
    {
        key = preset.Key;
        EffectSubtypeInfo? info = null;
        if (subtype is not null)
        {
            info = preset.Subtypes.FirstOrDefault(one => one.HasTemplate && string.Equals(one.Name.ToString(), subtype, StringComparison.OrdinalIgnoreCase));
        }
        else if (number is { } asked)
        {
            info = preset.FindSubtype(asked);
        }

        if (subtype is null && number is null)
        {
            if (preset.Template is null)
            {
                Report(context, UnknownPreset, "/effect", "The effect " + preset.Name + " cannot be created yet.", null, preset.Name);
                return false;
            }

            return true;
        }

        if (info is not { HasTemplate: true })
        {
            Report(context, InvalidSubtype, pointer, "The preset " + preset.Name + " has no such option.",
                [.. preset.Subtypes.Where(static one => one.HasTemplate && one.Name != EffectSubtype.None).Select(static one => CamelCase(one.Name))],
                subtype ?? Say(number!.Value));
            return false;
        }

        key = new EffectPresetKey(preset.Key.Class, preset.Key.PresetId, info.Id);
        return true;
    }

    /// <summary>Reads <c>trigger</c>: a name, <c>{ onShapeClick: ref }</c> or <c>{ onBookmark: { media, name } }</c>.</summary>
    public static TriggerChoice? Trigger(ValidationContext context, Slide slide, JsonElement? trigger, string pointer)
    {
        if (trigger is not { } value || value.ValueKind == JsonValueKind.Null)
        {
            return new TriggerChoice(EffectTrigger.OnClick, null, null);
        }

        if (value.ValueKind == JsonValueKind.String && TryEnum(value.GetString(), out EffectTrigger named))
        {
            return new TriggerChoice(named, null, null);
        }

        if (value.ValueKind == JsonValueKind.Object && value.TryGetProperty("onShapeClick", out JsonElement shape) && shape.ValueKind == JsonValueKind.String)
        {
            return ShapeOn(context, slide, shape.GetString()!, pointer + "/onShapeClick", TriggerNotFound) is { } found
                ? new TriggerChoice(EffectTrigger.OnClick, found, null)
                : null;
        }

        if (value.ValueKind == JsonValueKind.Object && value.TryGetProperty("onBookmark", out JsonElement mark) && mark.ValueKind == JsonValueKind.Object
            && mark.TryGetProperty("media", out JsonElement media) && media.ValueKind == JsonValueKind.String
            && mark.TryGetProperty("name", out JsonElement name) && name.ValueKind == JsonValueKind.String)
        {
            Shape? frame = ShapeOn(context, slide, media.GetString()!, pointer + "/onBookmark/media", TriggerNotFound);
            if (frame is null)
            {
                return null;
            }

            MediaBookmark? bookmark = (frame as MediaFrame)?.Bookmarks.FirstOrDefault(one => one.Name == name.GetString());
            if (bookmark is null)
            {
                Report(context, InvalidBookmark, pointer + "/onBookmark/name", "The shape is not media with this bookmark.",
                    frame is MediaFrame clip ? [.. clip.Bookmarks.Select(static one => one.Name)] : ["a media frame"], name.GetString());
                return null;
            }

            return new TriggerChoice(EffectTrigger.OnClick, frame, bookmark);
        }

        Report(context, TriggerNotFound, pointer, "The trigger is not known.", [.. s_triggers, "{ onShapeClick }", "{ onBookmark }"], value.GetRawText());
        return null;
    }

    public static Shape? ShapeOn(ValidationContext context, Slide slide, string reference, string pointer, string code)
    {
        if (!TryCanonical(context, reference, pointer, out ElementRef? canonical))
        {
            return null;
        }

        if (canonical is not null && context.Resolver.Resolve(context.Presentation, canonical).Node is Shape shape
            && shape.FindAncestor<SlideBase>() == slide)
        {
            return shape;
        }

        Report(context, code, pointer, "The slide has no shape with this ref.", null, reference, "Give a shape ref of the slide of the effect.", reference);
        return null;
    }

    /// <summary>The sequence of the trigger, made when the slide has none for it.</summary>
    public static AnimationSequence Sequence(SlideTiming timing, TriggerChoice choice)
    {
        if (choice.Shape is not { } shape)
        {
            return timing.MainSequence;
        }

        if (choice.Bookmark is { } bookmark)
        {
            return timing.InteractiveSequences.FirstOrDefault(one => one.TriggerShape == shape && one.TriggerBookmark == bookmark.Name)
                ?? timing.AddBookmarkSequence((MediaFrame)shape, bookmark);
        }

        return timing.InteractiveSequences.FirstOrDefault(one => one.TriggerShape == shape && one.TriggerBookmark is null)
            ?? timing.AddInteractiveSequence(shape);
    }

    /// <summary>Reads <c>sound</c>: a source of audio with a name, or <c>stopPrevious</c>.</summary>
    public static bool CheckSound(ValidationContext context, AnimationSoundJson? sound, string pointer, bool loops, out bool stop)
    {
        stop = sound?.StopPrevious == true;
        if (sound is null)
        {
            return true;
        }

        if (sound.BuiltInName is not null)
        {
            Report(context, InvalidSound, pointer + "/builtInName", "PowerSharp holds no audio of the built-in sounds.", ["blob", "dataUri", "path"], sound.BuiltInName, "Give the audio itself.");
            return false;
        }

        if (sound.Loop == true && !loops)
        {
            Report(context, InvalidSound, pointer + "/loop", "The sound of an effect does not loop.");
            return false;
        }

        var source = new MediaSourceSpecJson { Blob = sound.Blob, DataUri = sound.DataUri, Path = sound.Path };
        int given = new[] { sound.Blob, sound.DataUri, sound.Path }.Count(static one => one is not null);
        if (stop)
        {
            if (given == 0)
            {
                return true;
            }

            Report(context, InvalidSound, pointer, "A sound stops the previous one or plays a new one, not both.");
            return false;
        }

        if (given != 1)
        {
            Report(context, InvalidSound, pointer, "A sound has exactly one of blob, dataUri and path.", ["blob", "dataUri", "path", "stopPrevious"]);
            return false;
        }

        if (MediaSources.Resolve(context, source, pointer, SourceUse.Audio) is not { } resolved
            || MediaSources.MediaTypeOf(context, resolved, MediaKind.Audio, pointer) is null)
        {
            return false;
        }

        sound.Source = source;
        return true;
    }

    public static EffectSound? EffectSoundOf(AnimationSoundJson? sound)
    {
        return sound switch
        {
            null => null,
            { StopPrevious: true } => new StopPreviousEffectSound(),
            _ => new StartEffectSound(MediaSources.Take(sound.Source!).Blob, sound.Name ?? "sound"),
        };
    }

    public static Slide SlideOf(AnimationEffect effect)
    {
        return effect.Sequence.Timing.FindAncestor<Slide>() ?? throw new InvalidOperationException("The effect is not on a slide.");
    }

    /// <summary>The ref of an effect that is in a sequence.</summary>
    public static ElementRef RefOf(AnimationEffect effect)
    {
        return AnimationRefSteps.Of(effect, effect.Sequence.Timing);
    }

    public static List<ElementRef> AllEffectRefs(SlideTiming timing)
    {
        var refs = new List<ElementRef>();
        foreach (AnimationSequence sequence in timing.InteractiveSequences.Prepend<AnimationSequence>(timing.MainSequence))
        {
            for (int i = 0; i < sequence.Effects.Count; i++)
            {
                refs.Add(AnimationRefSteps.Of(sequence, timing, i));
            }
        }

        return refs;
    }
}
