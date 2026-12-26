// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;

namespace PowerSharp.Animation;

/// <summary>
/// The catalog of the effects that PowerPoint has (spec 20 section 6.4). <c>tools/PresetCompiler</c> compiles it from the XML files of this folder. An entry has a template when effects can be
/// created with it; the others give a name to effects of files.
/// </summary>
public static partial class EffectPresets
{
    private static readonly EffectClass[] s_classes = [EffectClass.Entrance, EffectClass.Exit, EffectClass.Emphasis, EffectClass.MotionPath, EffectClass.MediaCall, EffectClass.OleVerb];

    private static readonly Lazy<EffectPreset[]> s_all = new(static () =>
        [.. CreateEntrance(), .. CreateExit(), .. CreateEmphasis(), .. CreateMotionPath(), .. CreateMediaCall(), .. CreateOleVerb()]);

    private static readonly Lazy<IReadOnlyList<EffectPreset>> s_view = new(static () => Array.AsReadOnly(s_all.Value));

    private static readonly Lazy<Dictionary<(EffectClass Class, int Id), EffectPreset>> s_byKey = new(static () => s_all.Value.ToDictionary(static preset => (preset.Key.Class, preset.Key.PresetId)));

    /// <summary>Gets the version of the catalog. It grows with each change of its content.</summary>
    public static int CatalogVersion => Version;

    /// <summary>Gets every preset, ordered by class and number.</summary>
    public static IReadOnlyList<EffectPreset> All => s_view.Value;

    /// <summary>Finds a preset by its number.</summary>
    /// <param name="effectClass">The class.</param>
    /// <param name="presetId">The number.</param>
    /// <returns>The preset, or <see langword="null"/>.</returns>
    public static EffectPreset? Find(EffectClass effectClass, int presetId)
    {
        return s_byKey.Value.GetValueOrDefault((effectClass, presetId));
    }

    /// <summary>Finds a preset by its name or an alias, without regard to case.</summary>
    /// <param name="nameOrAlias">The name, for example <c>fade</c> or <c>flyOut</c>.</param>
    /// <param name="effectClass">The class. Without it, a name that several classes have stands for the first of entrance, exit, emphasis, motion path, media command and OLE verb.</param>
    /// <returns>The preset, or <see langword="null"/>.</returns>
    public static EffectPreset? FindByName(string nameOrAlias, EffectClass? effectClass = null)
    {
        ArgumentNullException.ThrowIfNull(nameOrAlias);
        EffectPreset? byAlias = null;
        foreach (EffectPreset preset in s_all.Value)
        {
            if (effectClass is { } wanted && preset.Key.Class != wanted)
            {
                continue;
            }

            if (string.Equals(preset.Name, nameOrAlias, StringComparison.OrdinalIgnoreCase))
            {
                return preset;
            }

            if (byAlias is null && preset.Aliases.Contains(nameOrAlias, StringComparer.OrdinalIgnoreCase))
            {
                byAlias = preset;
            }
        }

        return byAlias;
    }

    /// <summary>Gets the key of a named effect with a named option.</summary>
    /// <param name="type">The effect.</param>
    /// <param name="subtype">The option; <see cref="EffectSubtype.None"/> takes the one that the preset has by default.</param>
    /// <param name="effectClass">The class. Without it, an effect that is an entrance as well as an exit is the entrance.</param>
    /// <returns>The key.</returns>
    /// <exception cref="ArgumentException">The class has no such effect, or the preset has no such option; the message lists the options that it has.</exception>
    public static EffectPresetKey Resolve(EffectType type, EffectSubtype subtype = EffectSubtype.None, EffectClass? effectClass = null)
    {
        ModelProperty.ThrowIfUndefined(type, nameof(type));
        ModelProperty.ThrowIfUndefined(subtype, nameof(subtype));
        EffectPreset preset = Array.Find(s_all.Value, candidate => (effectClass is null || candidate.Key.Class == effectClass) && Array.IndexOf(candidate.Types, type) >= 0)
            ?? throw new ArgumentException(
                "The class " + effectClass + " has no effect " + type + ". These classes have it: " + string.Join(", ", s_classes.Where(known => Array.Exists(s_all.Value, candidate => candidate.Key.Class == known && Array.IndexOf(candidate.Types, type) >= 0))) + ".",
                nameof(effectClass));
        if (subtype == EffectSubtype.None)
        {
            return preset.Key;
        }

        return preset.Subtypes.FirstOrDefault(info => info.Name == subtype) is { } found
            ? preset.Key with { Subtype = found.Id }
            : throw new ArgumentException("The effect " + type + " has no option " + subtype + ". Its options are: " + NamesOf(preset) + ".", nameof(subtype));
    }

    internal static string NamesOf(EffectPreset preset)
    {
        return string.Join(", ", preset.Subtypes.Select(static info => info.Name));
    }
}
