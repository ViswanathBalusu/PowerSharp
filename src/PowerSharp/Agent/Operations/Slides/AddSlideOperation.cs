// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using PowerSharp.AgentInterface.Operations.Text;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.RichText;
using PowerSharp.Shapes;

namespace PowerSharp.AgentInterface.Operations.Slides;

/// <summary>
/// Adds a slide with a layout and fills its placeholders (<c>addSlide</c>, FR-DOM-403, FR-DOM-408); the same as <see cref="SlideCollection.Insert"/> with the text, notes and section set afterwards.
/// </summary>
public sealed record AddSlideOperation() : DeckOperation("addSlide")
{
    /// <summary>Gets the layout: a ref, or an object with name, type or hint.</summary>
    public required LayoutSelectorJson Layout { get; init; }

    /// <summary>Gets the ref of the master whose layouts count; by default those of the slide before the new one are looked at first.</summary>
    public string? Master { get; init; }

    /// <summary>Gets the position of the slide from 0; the end by default, or the end of the section.</summary>
    public int? Position { get; init; }

    /// <summary>Gets the ref of the section the slide joins; by default that of the slide before it.</summary>
    public string? Section { get; init; }

    /// <summary>Gets the text by placeholder role: title, subtitle, body, body2 and so on, or idx:N for the placeholder with index N.</summary>
    public IReadOnlyDictionary<string, TextContentJson>? Placeholders { get; init; }

    /// <summary>Gets the speaker notes.</summary>
    public TextContentJson? Notes { get; init; }

    /// <summary>Gets a value indicating whether the slide is hidden in the slide show.</summary>
    public bool? Hidden { get; init; }
}

/// <summary>Validates and applies <see cref="AddSlideOperation"/>.</summary>
internal static class AddSlideOperations
{
    /// <summary>Checks the operation.</summary>
    /// <param name="operation">The operation.</param>
    /// <param name="context">The context.</param>
    public static void Validate(AddSlideOperation operation, ValidationContext context)
    {
        SlideMaster? master = null;
        bool good = operation.Master is null || context.TryResolveTarget(operation.Master, "/master", out master);
        good &= operation.Position is not { } position || context.CheckIndex(position, context.Presentation.Slides.Count, allowEnd: true, "/position");
        good &= SlideTargets.CheckSection(context, operation.Section);
        if (operation.Notes is { } notes)
        {
            TextContent.Validate(notes, context, "/notes");
        }

        foreach ((string role, TextContentJson content) in operation.Placeholders ?? new Dictionary<string, TextContentJson>())
        {
            TextContent.Validate(content, context, PointerOf(role));
        }

        if (good && LayoutSelection.TryResolve(operation.Layout, context, "/layout", master, Neighbour(context.Presentation, operation.Position)?.Layout?.Master, PlaceholderRoles.NeedsOf(operation.Placeholders), out SlideLayout? layout))
        {
            CheckRoles(operation, context, layout);
        }
    }

    /// <summary>Applies the operation.</summary>
    /// <param name="operation">The operation.</param>
    /// <param name="context">The context.</param>
    public static void Apply(AddSlideOperation operation, ApplyContext context)
    {
        Presentation presentation = context.Presentation;
        SlideMaster? master = operation.Master is null ? null : context.ResolveReference<SlideMaster>(operation.Master);
        SlideLayout layout = LayoutSelection.Resolve(operation.Layout, context, master, Neighbour(presentation, operation.Position)?.Layout?.Master, PlaceholderRoles.NeedsOf(operation.Placeholders));
        Section? section = SlideTargets.SectionOf(context, operation.Section);
        int index = operation.Position ?? presentation.Slides.Count;
        Slide slide = presentation.Slides.Insert(index, layout);
        SlideCloner.Place([slide], operation.Position ?? int.MaxValue, new CloneOptions { TargetSection = section });
        foreach ((string role, TextContentJson content) in operation.Placeholders ?? new Dictionary<string, TextContentJson>())
        {
            Placeholder wanted = PlaceholderRoles.Find(layout, role)!.Value;
            Shape shape = slide.Shapes.Descendants().First(shape => shape.Placeholder is { } marker && marker.Type == wanted.Type && marker.EffectiveIndex == wanted.EffectiveIndex);
            TextContent.Apply(content, TextBodyOwner.Ensure((ITextBodyOwner)shape), context);
        }

        if (operation.Notes is { } notes)
        {
            NotesOperations.Write(slide, notes, append: false, context);
        }

        if (operation.Hidden is { } hidden)
        {
            slide.Hidden = hidden;
        }

        context.ReportCreated(ElementRef.Of(slide));
        if (section is not null)
        {
            context.ReportChanged(SlideTargets.RefOf(section));
        }
    }

    private static Slide? Neighbour(Presentation presentation, int? position)
    {
        int count = presentation.Slides.Count;
        return count == 0 ? null : presentation.Slides[Math.Clamp((position ?? count) - 1, 0, count - 1)];
    }

    private static void CheckRoles(AddSlideOperation operation, ValidationContext context, SlideLayout layout)
    {
        var used = new HashSet<Placeholder>();
        foreach (string role in operation.Placeholders?.Keys ?? [])
        {
            Placeholder? found = PlaceholderRoles.Find(layout, role);
            if (found is { } marker && used.Add(marker))
            {
                continue;
            }

            string[] roles = PlaceholderRoles.List(layout);
            context.Report(
                SlideErrors.RoleNotOnLayout,
                PointerOf(role),
                PsaCodes.Format(SlideErrors.RoleNotOnLayout, found is not null ? "Two roles name the same placeholder." : "Pictures, charts and tables take no text."),
                ElementRef.Of(layout).ToString(),
                roles,
                MessageText.Sanitize(role),
                roles.Length == 0
                    ? "The layout has no placeholder for text; leave placeholders out, or choose another layout."
                    : "Use the roles of this layout: " + string.Join(", ", roles) + "; or choose another layout.");
        }
    }

    private static string PointerOf(string role)
    {
        var builder = new StringBuilder("/placeholders/");
        JsonPointerTracker.AppendEscaped(builder, role);
        return builder.ToString();
    }
}
