// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.AgentInterface.Operations.Layouts;

/// <summary>Adds a layout to a master (<c>addLayout</c>, FR-DOM-402).</summary>
public sealed record AddLayoutOperation() : DeckOperation("addLayout")
{
    /// <summary>Gets the ref of the master.</summary>
    public required string Master { get; init; }

    /// <summary>Gets the layout type token, such as titleOnly or obj.</summary>
    public required string Type { get; init; }

    /// <summary>Gets the name.</summary>
    public required string Name { get; init; }

    /// <summary>Gets the ref of a layout to copy; without it the placeholders follow the type.</summary>
    public string? BasedOn { get; init; }
}

/// <summary>Removes a layout (<c>deleteLayout</c>, FR-DOM-402, FR-DOM-044).</summary>
public sealed record DeleteLayoutOperation() : DeckOperation("deleteLayout")
{
    /// <summary>Gets the ref of the layout.</summary>
    public required string Layout { get; init; }

    /// <summary>Gets the ref of the layout that the slides of this one move to.</summary>
    public string? ReassignTo { get; init; }
}

/// <summary>Renames a layout (<c>renameLayout</c>, FR-DOM-402).</summary>
public sealed record RenameLayoutOperation() : DeckOperation("renameLayout")
{
    /// <summary>Gets the ref of the layout.</summary>
    public required string Layout { get; init; }

    /// <summary>Gets the new name.</summary>
    public required string Name { get; init; }
}

/// <summary>Adds a placeholder to a layout (<c>addPlaceholder</c>, FR-DOM-402); the same as <see cref="SlideLayout.AddPlaceholder"/>.</summary>
public sealed record AddPlaceholderOperation() : DeckOperation("addPlaceholder")
{
    /// <summary>Gets the ref of the layout.</summary>
    public required string Layout { get; init; }

    /// <summary>Gets the kind of the placeholder.</summary>
    [JsonConverter(typeof(PlaceholderKindConverter))]
    public required PlaceholderKind Kind { get; init; }

    /// <summary>Gets the position and size.</summary>
    public required BoundsJson Bounds { get; init; }

    /// <summary>Gets the prompt text.</summary>
    public string? Prompt { get; init; }
}

internal sealed class PlaceholderKindConverter() : JsonStringEnumConverter<PlaceholderKind>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

/// <summary>Removes the layouts that no slide uses (<c>removeUnusedLayouts</c>, FR-DOM-402, FR-DOM-045).</summary>
public sealed record RemoveUnusedLayoutsOperation() : DeckOperation("removeUnusedLayouts")
{
    /// <summary>Gets the refs of the masters; all of them by default.</summary>
    public IReadOnlyList<string>? Masters { get; init; }
}

/// <summary>Removes the masters that no slide uses (<c>removeUnusedMasters</c>, FR-DOM-402, FR-DOM-046).</summary>
public sealed record RemoveUnusedMastersOperation() : DeckOperation("removeUnusedMasters")
{
    /// <summary>Gets whether preserved masters are removed too.</summary>
    public bool? IgnorePreserve { get; init; }
}

/// <summary>Removes a master with its layouts (<c>deleteMaster</c>, FR-DOM-402, FR-DOM-047).</summary>
public sealed record DeleteMasterOperation() : DeckOperation("deleteMaster")
{
    /// <summary>Gets the ref of the master.</summary>
    public required string Master { get; init; }

    /// <summary>Gets the ref of the master whose layouts the slides move to.</summary>
    public string? ReassignTo { get; init; }
}

/// <summary>Validates and applies the operations on layouts and masters.</summary>
internal static class LayoutOps
{
    private const string TypeCode = "PSA0717";
    private const string InUseCode = "PSA0718";
    private const string NotLayoutCode = "PSA0719";

    public static void ValidateAdd(AddLayoutOperation operation, ValidationContext context)
    {
        _ = context.TryResolveTarget(operation.Master, "/master", out SlideMaster? _);
        if (operation.BasedOn is { } basedOn)
        {
            _ = context.TryResolveTarget(basedOn, "/basedOn", out SlideLayout? _);
        }

        if (Type(operation.Type) is null)
        {
            context.Report(TypeCode, "/type", "The layout type token is unknown.", null, [.. Enum.GetValues<SlideLayoutType>().Select(Token).OfType<string>()], Primitives.Diagnostics.MessageText.Sanitize(operation.Type), "Use a type token as a DeckView shows it, such as obj or titleOnly.");
        }

        CheckName(context, operation.Name);
    }

    public static void ApplyAdd(AddLayoutOperation operation, ApplyContext context)
    {
        SlideMaster master = context.ResolveTarget<SlideMaster>(operation.Master);
        SlideLayoutType type = Type(operation.Type)!.Value;
        context.ReportChanging(ElementRef.Of(master));
        SlideLayout layout;
        if (operation.BasedOn is { } basedOn)
        {
            layout = master.Layouts.AddClone(context.ResolveTarget<SlideLayout>(basedOn));
            layout.LayoutType = type;
            layout.Name = operation.Name;
        }
        else
        {
            layout = master.Layouts.Add(type, operation.Name);
        }

        context.ReportCreated(ElementRef.Of(layout));
    }

    public static void ValidateDelete(DeleteLayoutOperation operation, ValidationContext context)
    {
        if (!context.TryResolveTarget(operation.Layout, "/layout", out SlideLayout? layout))
        {
            return;
        }

        SlideLayout? target = null;
        if (operation.ReassignTo is { } reassign
            && (!context.TryResolveTarget(reassign, "/reassignTo", out target) || ReferenceEquals(target, layout)))
        {
            if (ReferenceEquals(target, layout))
            {
                context.Report(InUseCode, "/reassignTo", "reassignTo is the layout that is deleted.", reassign, ["another layout"], null, "Give the ref of another layout.");
            }

            return;
        }

        string reference = ElementRef.Of(layout).ToString();
        if (layout.Master!.Layouts.Count == 1)
        {
            context.Report(InUseCode, "/layout", "A master keeps at least one layout.", reference, ["another layout on the master"], null, "Delete the master instead, or add a layout first.");
        }
        else if (target is null && layout.DependentSlides.Count > 0)
        {
            context.Report(InUseCode, "/layout", "Slides use the layout.", reference, ["reassignTo"], layout.DependentSlides.Count.ToString(CultureInfo.InvariantCulture) + " slides", "Give reassignTo with the ref of another layout.");
        }
    }

    public static void ApplyDelete(DeleteLayoutOperation operation, ApplyContext context)
    {
        SlideLayout layout = context.ResolveTarget<SlideLayout>(operation.Layout);
        SlideLayout? target = operation.ReassignTo is { } reassign ? context.ResolveTarget<SlideLayout>(reassign) : null;
        var reference = ElementRef.Of(layout);
        context.ReportChanging(reference);
        Slide[] moved = [.. layout.DependentSlides];
        foreach (Slide slide in moved)
        {
            context.ReportChanging(ElementRef.Of(slide));
        }

        layout.Master!.Layouts.Remove(layout, target);
        context.ReportDeleted(reference);
        foreach (Slide slide in moved)
        {
            context.ReportChanged(ElementRef.Of(slide));
        }
    }

    public static void ValidateRename(RenameLayoutOperation operation, ValidationContext context)
    {
        _ = context.TryResolveTarget(operation.Layout, "/layout", out SlideLayout? _);
        CheckName(context, operation.Name);
    }

    public static void ApplyRename(RenameLayoutOperation operation, ApplyContext context)
    {
        SlideLayout layout = context.ResolveTarget<SlideLayout>(operation.Layout);
        context.ReportChanging(ElementRef.Of(layout));
        layout.Name = operation.Name;
        context.ReportChanged(ElementRef.Of(layout));
    }

    public static void ValidatePlaceholder(AddPlaceholderOperation operation, ValidationContext context)
    {
        if (context.TryResolveTarget(operation.Layout, "/layout", out object? node) && node is not SlideLayout)
        {
            context.Report(NotLayoutCode, "/layout", "Placeholders are added to layouts.", operation.Layout, ["a layout ref"], node.GetType().Name, "Give a ref such as layout:2147483649.");
        }

        _ = operation.Bounds.TryResolve(context, "/bounds", context.Presentation.SlideSize, out _);
        if (operation.Prompt is { } prompt)
        {
            _ = Text.TextOperationErrors.CheckCharacters(context, prompt, "/prompt", oneParagraph: true);
        }
    }

    public static void ApplyPlaceholder(AddPlaceholderOperation operation, ApplyContext context)
    {
        SlideLayout layout = context.ResolveTarget<SlideLayout>(operation.Layout);
        SlideSize size = context.Presentation.SlideSize;
        var bounds = new Rect2D(
            operation.Bounds.X.Resolve(size.Width), operation.Bounds.Y.Resolve(size.Height),
            operation.Bounds.Width.Resolve(size.Width), operation.Bounds.Height.Resolve(size.Height));
        context.ReportChanging(ElementRef.Of(layout));
        context.ReportCreated(ElementRef.Of(layout.AddPlaceholder(operation.Kind, bounds, operation.Prompt)));
    }

    public static void ValidateRemoveUnusedLayouts(RemoveUnusedLayoutsOperation operation, ValidationContext context)
    {
        IReadOnlyList<string> refs = operation.Masters ?? [];
        _ = context.CheckRange<int>(refs.Count, 0, context.Presentation.Masters.Count, "/masters");
        for (int i = 0; i < Math.Min(refs.Count, context.Presentation.Masters.Count); i++)
        {
            _ = context.TryResolveTarget(refs[i], "/masters/" + i.ToString(CultureInfo.InvariantCulture), out SlideMaster? _);
        }
    }

    public static void ApplyRemoveUnusedLayouts(RemoveUnusedLayoutsOperation operation, ApplyContext context)
    {
        SlideMaster[] masters = operation.Masters is { } refs ? [.. refs.Select(context.ResolveTarget<SlideMaster>)] : [.. context.Presentation.Masters];
        foreach (SlideMaster master in masters)
        {
            (SlideLayout Layout, ElementRef Ref)[] before = [.. master.Layouts.Select(static layout => (layout, ElementRef.Of(layout)))];
            context.ReportChanging(ElementRef.Of(master));
            if (master.Layouts.RemoveUnused() == 0)
            {
                continue;
            }

            foreach ((SlideLayout layout, ElementRef reference) in before)
            {
                if (!master.Layouts.Contains(layout))
                {
                    context.ReportDeleted(reference);
                }
            }
        }
    }

    public static void ValidateRemoveUnusedMasters(RemoveUnusedMastersOperation operation, ValidationContext context)
    {
    }

    public static void ApplyRemoveUnusedMasters(RemoveUnusedMastersOperation operation, ApplyContext context)
    {
        (SlideMaster Master, ElementRef Ref)[] before = [.. context.Presentation.Masters.Select(static master => (master, ElementRef.Of(master)))];
        context.ReportChanging(ElementRef.Deck);
        if (context.Presentation.Masters.RemoveUnused(operation.IgnorePreserve ?? false) == 0)
        {
            return;
        }

        foreach ((SlideMaster master, ElementRef reference) in before)
        {
            if (!context.Presentation.Masters.Contains(master))
            {
                context.ReportDeleted(reference);
            }
        }
    }

    public static void ValidateDeleteMaster(DeleteMasterOperation operation, ValidationContext context)
    {
        if (!context.TryResolveTarget(operation.Master, "/master", out SlideMaster? master))
        {
            return;
        }

        SlideMaster? target = null;
        if (operation.ReassignTo is { } reassign && !context.TryResolveTarget(reassign, "/reassignTo", out target))
        {
            return;
        }

        string reference = ElementRef.Of(master).ToString();
        if (context.Presentation.Masters.Count == 1)
        {
            context.Report(InUseCode, "/master", "A presentation keeps at least one master.", reference, ["a second master"], null, "Keep the master.");
        }
        else if (ReferenceEquals(master, target))
        {
            context.Report(InUseCode, "/reassignTo", "reassignTo is the master that is deleted.", reference, ["another master"], null, "Give the ref of another master.");
        }
        else if (master.DependentSlides.Count > 0 && (target is null || target.Layouts.Count == 0))
        {
            context.Report(InUseCode, "/master", "Slides use layouts of the master.", reference, ["reassignTo with layouts"], master.DependentSlides.Count.ToString(CultureInfo.InvariantCulture) + " slides", "Give reassignTo with the ref of another master.");
        }
    }

    public static void ApplyDeleteMaster(DeleteMasterOperation operation, ApplyContext context)
    {
        SlideMaster master = context.ResolveTarget<SlideMaster>(operation.Master);
        SlideMaster? target = operation.ReassignTo is { } reassign ? context.ResolveTarget<SlideMaster>(reassign) : null;
        var reference = ElementRef.Of(master);
        context.ReportChanging(reference);
        Slide[] moved = [.. master.DependentSlides];
        foreach (Slide slide in moved)
        {
            context.ReportChanging(ElementRef.Of(slide));
        }

        context.Presentation.Masters.Remove(master, target);
        context.ReportDeleted(reference);
        foreach (Slide slide in moved)
        {
            context.ReportChanged(ElementRef.Of(slide));
        }
    }

    private static string? Token(SlideLayoutType type)
    {
        return type == SlideLayoutType.Unknown ? null : SlideLayoutTypeTokens.ToToken(type);
    }

    private static SlideLayoutType? Type(string token)
    {
        foreach (SlideLayoutType type in Enum.GetValues<SlideLayoutType>())
        {
            if (string.Equals(Token(type), token, StringComparison.Ordinal))
            {
                return type;
            }
        }

        return null;
    }

    private static void CheckName(ValidationContext context, string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            context.Report(PsaCodes.ValueOutOfRange, "/name", "A layout needs a name.", null, ["a name"], "empty", "Name the layout.");
        }
        else
        {
            _ = Text.TextOperationErrors.CheckCharacters(context, name, "/name", oneParagraph: true);
        }
    }
}
