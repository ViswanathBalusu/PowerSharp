// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.Json;
using PowerSharp.AgentInterface.Operations.Slides;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Themes;

namespace PowerSharp.AgentInterface.Operations.Themes;

/// <summary>Gives masters a theme (spec 08 section 12.2); the same as <see cref="Presentation.ApplyTheme"/>.</summary>
public sealed record ApplyThemeOperation() : DeckOperation("applyTheme")
{
    /// <summary>Gets where the theme comes from.</summary>
    public required ThemeSourceJson Theme { get; init; }

    /// <summary>Gets the refs of the masters; every slide master by default.</summary>
    public IReadOnlyList<string>? Masters { get; init; }

    /// <summary>Gets the name of a color variant of the theme.</summary>
    public string? Variant { get; init; }

    /// <summary>Gets a value indicating whether the theme overrides of the dependent pages are removed.</summary>
    public bool? ClearOverrides { get; init; }
}

/// <summary>Replaces the masters and layouts with those of a template (spec 08 section 12.2); the same as <see cref="Presentation.ApplyDesign"/>.</summary>
public sealed record ApplyDesignOperation() : DeckOperation("applyDesign")
{
    /// <summary>Gets where the design comes from.</summary>
    public required TemplateSourceJson Template { get; init; }

    /// <summary>Gets a value indicating whether the deck takes the slide size of the template.</summary>
    public bool? UseTemplateSlideSize { get; init; }
}

/// <summary>Applies a color variant of the theme of masters.</summary>
public sealed record ApplyColorVariantOperation() : DeckOperation("applyColorVariant")
{
    /// <summary>Gets the ref of the master; every slide master by default.</summary>
    public string? Master { get; init; }

    /// <summary>Gets the variant: its name or index.</summary>
    public required ThemeVariantJson Variant { get; init; }
}

/// <summary>Renames the theme of a master.</summary>
public sealed record RenameThemeOperation() : DeckOperation("renameTheme")
{
    /// <summary>Gets the ref of the master.</summary>
    public required string Master { get; init; }

    /// <summary>Gets the new name.</summary>
    public required string Name { get; init; }
}

/// <summary>What the theme operations share: their targets and the sources.</summary>
internal static class ThemeOps
{
    internal const int MaxNameLength = 255;

    private static readonly ConditionalWeakTable<ApplyThemeOperation, Theme> s_themes = [];

    /// <summary>The master of a ref, or every slide master when there is none.</summary>
    internal static bool TryMasters(ValidationContext context, string? target, List<(SlideBase Master, Theme Theme)> found)
    {
        if (target is null)
        {
            found.AddRange(context.Presentation.Masters.Select(static master => ((SlideBase)master, master.Theme)));
            return true;
        }

        if (!context.TryResolveTarget(target, "/master", out SlideBase? page))
        {
            return false;
        }

        if (ThemeOf(page) is not { } theme)
        {
            Kind(context, "/master", target, page);
            return false;
        }

        found.Add((page, theme));
        return true;
    }

    internal static IEnumerable<(SlideBase Master, Theme Theme)> Masters(ApplyContext context, string? target)
    {
        return target is null
            ? [.. context.Presentation.Masters.Select(static master => ((SlideBase)master, master.Theme))]
            : [Master(context.ResolveTarget<SlideBase>(target))];

        static (SlideBase Master, Theme Theme) Master(SlideBase page)
        {
            return (page, ThemeOf(page)!);
        }
    }

    internal static Theme? ThemeOf(SlideBase page)
    {
        return page switch
        {
            SlideMaster master => master.Theme,
            NotesMaster master => master.Theme,
            HandoutMaster master => master.Theme,
            _ => null,
        };
    }

    internal static void Kind(ValidationContext context, string pointer, string target, object found)
    {
        context.Report(
            PsaCodes.WrongTargetKind, pointer, "The target is not a master.", target, ["a slide, notes or handout master"], found.GetType().Name,
            "Give the ref of a master, such as that of DeckView masters.");
    }

    public static void ValidateApplyTheme(ApplyThemeOperation operation, ValidationContext context)
    {
        if (operation.Masters is { } masters)
        {
            _ = context.CheckRange<int>(masters.Count, 1, 1000, "/masters");
            for (int i = 0; i < masters.Count; i++)
            {
                string pointer = "/masters/" + i.ToString(CultureInfo.InvariantCulture);
                if (context.TryResolveTarget(masters[i], pointer, out SlideBase? page) && ThemeOf(page) is null)
                {
                    Kind(context, pointer, masters[i], page);
                }
            }
        }

        if (Load(operation.Theme, context) is not { } theme)
        {
            return;
        }

        if (operation.Variant is { } variant && theme.ExtraColorSchemes.FindByName(variant) is null)
        {
            UnknownVariant(context, variant, theme);
        }

        s_themes.AddOrUpdate(operation, theme);
    }

    public static void ApplyApplyTheme(ApplyThemeOperation operation, ApplyContext context)
    {
        Theme theme = s_themes.TryGetValue(operation, out Theme? loaded) ? loaded : throw new InvalidOperationException("The theme was not loaded.");
        SlideBase[] masters = operation.Masters is { } refs ? [.. refs.Select(context.ResolveTarget<SlideBase>)] : [.. context.Presentation.Masters];
        foreach (SlideBase master in masters)
        {
            context.ReportChanging(ElementRef.Of(master));
        }

        context.Presentation.ApplyTheme(theme, masters, new ApplyThemeOptions { Variant = operation.Variant, ClearOverrides = operation.ClearOverrides == true });
        foreach (SlideBase master in masters)
        {
            context.ReportChanged(ElementRef.Of(master));
        }
    }

    public static void ValidateApplyDesign(ApplyDesignOperation operation, ValidationContext context)
    {
        _ = Template(operation.Template, context.Sources, context.Presentation, out _, context);
    }

    public static void ApplyApplyDesign(ApplyDesignOperation operation, ApplyContext context)
    {
        Presentation presentation = context.Presentation;
        _ = Template(operation.Template, context.Sources, presentation, out Presentation? template, null);
        SlideMaster[] old = [.. presentation.Masters];
        ElementRef[] oldRefs = [.. old.Select(static master => ElementRef.Of(master))];
        foreach (Slide slide in presentation.Slides)
        {
            context.ReportChanging(ElementRef.Of(slide));
        }

        presentation.ApplyDesign(template!, new ApplyDesignOptions { UseTemplateSlideSize = operation.UseTemplateSlideSize == true });
        for (int i = 0; i < old.Length; i++)
        {
            if (!presentation.Masters.Contains(old[i]))
            {
                context.ReportDeleted(oldRefs[i]);
            }
        }

        foreach (SlideMaster master in presentation.Masters)
        {
            if (!old.Contains(master))
            {
                context.ReportCreated(ElementRef.Of(master));
            }
        }

        foreach (Slide slide in presentation.Slides)
        {
            context.ReportChanged(ElementRef.Of(slide));
        }
    }

    public static void ValidateVariant(ApplyColorVariantOperation operation, ValidationContext context)
    {
        var masters = new List<(SlideBase Master, Theme Theme)>();
        if (!TryMasters(context, operation.Master, masters))
        {
            return;
        }

        foreach ((_, Theme theme) in masters)
        {
            if (Variant(theme, operation.Variant.Value) is null)
            {
                UnknownVariant(context, operation.Variant.Value.ToString(), theme);
                return;
            }
        }
    }

    public static void ApplyVariant(ApplyColorVariantOperation operation, ApplyContext context)
    {
        foreach ((SlideBase master, Theme theme) in Masters(context, operation.Master))
        {
            var reference = ElementRef.Of(master);
            context.ReportChanging(reference);
            theme.ApplyColorVariant(Variant(theme, operation.Variant.Value)!);
            context.ReportChanged(reference);
        }
    }

    public static void ValidateRename(RenameThemeOperation operation, ValidationContext context)
    {
        _ = TryMasters(context, operation.Master, []);
        _ = context.CheckRange<int>(operation.Name.Length, 1, MaxNameLength, "/name");
    }

    public static void ApplyRename(RenameThemeOperation operation, ApplyContext context)
    {
        foreach ((SlideBase master, Theme theme) in Masters(context, operation.Master))
        {
            var reference = ElementRef.Of(master);
            context.ReportChanging(reference);
            theme.Name = operation.Name;
            context.ReportChanged(reference);
        }
    }

    private static ExtraColorScheme? Variant(Theme theme, JsonElement value)
    {
        return value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out int index)
            ? index >= 0 && index < theme.ExtraColorSchemes.Count ? theme.ExtraColorSchemes[index] : null
            : value.ValueKind == JsonValueKind.String ? theme.ExtraColorSchemes.FindByName(value.GetString()!) : null;
    }

    private static void UnknownVariant(ValidationContext context, string found, Theme theme)
    {
        string[] names = [.. theme.ExtraColorSchemes.Select(static scheme => scheme.Name).Take(20)];
        context.Report(
            "PSA0806", "/variant", PsaCodes.Format("PSA0806", "The theme '" + MessageText.Sanitize(theme.Name) + "' has no such color variant."), null,
            names.Length == 0 ? ["a theme with color variants"] : names, MessageText.Sanitize(found), "Use a name or an index of the variants that expected lists.");
    }

    private static Theme? Load(ThemeSourceJson source, ValidationContext context)
    {
        int given = (source.BuiltIn is null ? 0 : 1) + (source.Blob is null ? 0 : 1) + (source.Deck is null ? 0 : 1);
        if (given != 1)
        {
            context.Report(
                "PSA0801", "/theme", PsaCodes.Format("PSA0801", "A theme source has exactly one of builtIn, blob and deck."), null, ["one of builtIn, blob, deck"],
                given.ToString(CultureInfo.InvariantCulture), "Give one source.");
            return null;
        }

        if (source.BuiltIn is { } name)
        {
            if (BuiltInThemes.Names.Contains(name, StringComparer.Ordinal))
            {
                return BuiltInThemes.Get(name);
            }

            context.Report(
                "PSA0802", "/theme/builtIn", PsaCodes.Format("PSA0802", "There is no built-in theme of that name."), null, [.. BuiltInThemes.Names], MessageText.Sanitize(name),
                "Use one of the names that expected lists.");
            return null;
        }

        if (source.Deck is { } handle)
        {
            if (context.Sources.TryGet(new SlideSourceJson { Handle = handle }, context.Presentation, out Presentation? deck, out string? problem) && deck.Masters.Count > 0)
            {
                return deck.Masters[0].Theme.Clone();
            }

            NotATheme(context, "/theme/deck", problem ?? "The deck has no slide master.", handle);
            return null;
        }

        string digits = source.Blob!.StartsWith("blob:", StringComparison.Ordinal) ? source.Blob["blob:".Length..] : source.Blob;
        BlobId[] found = digits.Length is >= 8 and <= 64 && digits.All(char.IsAsciiHexDigit)
            ? [.. context.Presentation.Blobs.GetIds().Where(id => id.ToString().StartsWith(digits, StringComparison.OrdinalIgnoreCase)).Take(2)]
            : [];
        if (found.Length != 1)
        {
            NotATheme(context, "/theme/blob", "The deck holds no single blob of these digits (8 to 64 hexadecimal digits).", source.Blob);
            return null;
        }

        try
        {
            using Stream stream = context.Presentation.Blobs.Get(found[0]).OpenRead();
            return Theme.Load(stream);
        }
        catch (PowerSharpException)
        {
            NotATheme(context, "/theme/blob", "The blob is not a theme, a theme file or a presentation that can be read.", source.Blob);
            return null;
        }
    }

    private static void NotATheme(ValidationContext context, string pointer, string detail, string found)
    {
        context.Report("PSA0801", pointer, PsaCodes.Format("PSA0801", detail), null, ["a theme, a theme file or a presentation"], MessageText.Sanitize(found), "Give a built-in name, a blob ref of a theme or deck, or the handle of an open deck.");
    }

    private static bool Template(TemplateSourceJson source, ImportSources sources, Presentation target, out Presentation? template, ValidationContext? context)
    {
        template = null;
        string? problem = (source.Blob is null) == (source.Deck is null) ? "A template source has exactly one of blob and deck." : null;
        if (problem is null && sources.TryGet(new SlideSourceJson { Blob = source.Blob, Handle = source.Deck }, target, out template, out problem)
            && !template.Masters.Any(static master => master.Layouts.Count > 0))
        {
            problem = "The template has no slide layout.";
            template = null;
        }

        if (problem is not null && context is not null)
        {
            NotATheme(context, "/template", problem, source.Deck ?? source.Blob ?? "neither");
        }

        return template is not null;
    }
}
