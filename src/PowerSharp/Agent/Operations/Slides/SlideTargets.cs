// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.IO;
using System.Linq;
using PowerSharp.AgentInterface.Views;

namespace PowerSharp.AgentInterface.Operations.Slides;

/// <summary>The checks and lookups that the slide and section operations share.</summary>
internal static class SlideTargets
{
    /// <summary>Checks a list of slide refs: at least one, each a slide, none twice.</summary>
    /// <param name="context">The context.</param>
    /// <param name="refs">The refs.</param>
    /// <param name="slides">The slides in the order of the refs.</param>
    /// <returns><see langword="true"/> when every ref is good.</returns>
    public static bool TryResolve(ValidationContext context, IReadOnlyList<string> refs, out List<Slide> slides)
    {
        slides = [];
        if (refs.Count == 0)
        {
            context.Report(PsaCodes.SchemaViolation, "/slides", "slides is empty; list the refs of one or more slides.", null, ["one or more slide refs"], "none", "Give slides as a list of refs such as slide:257.");
            return false;
        }

        bool good = true;
        var seen = new HashSet<Slide>(ReferenceEqualityComparer.Instance);
        for (int i = 0; i < refs.Count; i++)
        {
            string pointer = "/slides/" + i.ToString(CultureInfo.InvariantCulture);
            if (!context.TryResolveTarget(refs[i], pointer, out Slide? slide))
            {
                good = false;
            }
            else if (!seen.Add(slide))
            {
                context.Report(PsaCodes.ValueOutOfRange, pointer, "The slide is listed twice in slides.", ElementRef.Of(slide).ToString(), ["distinct slides"], null, "List each slide once.");
                good = false;
            }
            else
            {
                slides.Add(slide);
            }
        }

        return good;
    }

    /// <summary>Resolves checked slide refs and takes their before views.</summary>
    /// <param name="context">The context.</param>
    /// <param name="refs">The refs.</param>
    /// <returns>The slides.</returns>
    public static List<Slide> Changing(ApplyContext context, IReadOnlyList<string> refs)
    {
        var slides = new List<Slide>(refs.Count);
        foreach (string reference in refs)
        {
            slides.Add(Changing(context, reference));
        }

        return slides;
    }

    /// <summary>Resolves a checked slide ref and takes its before view.</summary>
    /// <param name="context">The context.</param>
    /// <param name="reference">The ref.</param>
    /// <returns>The slide.</returns>
    public static Slide Changing(ApplyContext context, string reference)
    {
        Slide slide = context.ResolveReference<Slide>(reference);
        context.ReportChanging(ElementRef.Of(slide));
        return slide;
    }

    /// <summary>Checks an optional section ref.</summary>
    /// <param name="context">The context.</param>
    /// <param name="reference">The ref, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when it is absent or names a section.</returns>
    public static bool CheckSection(ValidationContext context, string? reference)
    {
        return reference is null || context.TryResolveTarget<Section>(reference, "/section", out _);
    }

    /// <summary>Checks the content of the notes.</summary>
    /// <param name="context">The context.</param>
    /// <param name="value">The name to check.</param>
    /// <param name="pointer">The relative pointer.</param>
    /// <returns><see langword="true"/> when the name has only characters that a file can hold.</returns>
    public static bool CheckName(ValidationContext context, string value, string pointer)
    {
        return Text.TextOperationErrors.CheckCharacters(context, value, pointer, oneParagraph: true);
    }

    /// <summary>Gets the ref of a section.</summary>
    /// <param name="section">The section.</param>
    /// <returns>The ref.</returns>
    public static ElementRef RefOf(Section section)
    {
        return OutlineContributor.RefOf(section);
    }

    /// <summary>Resolves an optional section.</summary>
    /// <param name="context">The context.</param>
    /// <param name="reference">The checked ref, or <see langword="null"/>.</param>
    /// <returns>The section, or <see langword="null"/>.</returns>
    [return: NotNullIfNotNull(nameof(reference))]
    public static Section? SectionOf(ApplyContext context, string? reference)
    {
        return reference is null ? null : context.ResolveReference<Section>(reference);
    }
}
