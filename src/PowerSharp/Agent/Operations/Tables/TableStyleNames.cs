// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Tables;
using static PowerSharp.AgentInterface.Operations.Tables.TableOperationErrors;

namespace PowerSharp.AgentInterface.Operations.Tables;

/// <summary>The styles that <c>addTable</c> and <c>setTableStyle</c> take: a built-in name, the name of a style of the presentation, a style ID or <c>none</c> (FR-TBL-416).</summary>
internal static class TableStyleNames
{
    public static bool Check(ValidationContext context, string? style, string pointer)
    {
        if (style is null || TryFind(context.Presentation, style, out _))
        {
            return true;
        }

        var near = new NameSuggestions();
        foreach (string name in Names(context.Presentation))
        {
            near.Offer(name, style);
        }

        string[] nearest = near.ToArray();
        context.Report(
            StyleNotFoundCode,
            pointer,
            PsaCodes.Format(StyleNotFoundCode, "No table style has this name or ID."),
            expected: nearest.Length > 0 ? nearest : ["Medium Style 2 - Accent 1", "Themed Style 1 - Accent 1", "none"],
            found: MessageText.Sanitize(style),
            hint: "Use the name of a built-in style of PowerPoint such as \"Medium Style 2 - Accent 1\", a style ID in braces, or \"none\".");
        return false;
    }

    public static TableStyleReference Find(Presentation presentation, string style)
    {
        return TryFind(presentation, style, out TableStyleReference? reference) ? reference : throw new InvalidOperationException("The table style was not checked.");
    }

    private static bool TryFind(Presentation presentation, string style, [NotNullWhen(true)] out TableStyleReference? reference)
    {
        reference = null;
        if (string.Equals(style, "none", StringComparison.OrdinalIgnoreCase))
        {
            reference = new NoTableStyle();
        }
        else if (Guid.TryParse(style, out Guid id))
        {
            reference = BuiltInTableStyleIds.TryFind(id, out BuiltInTableStyle known)
                ? new BuiltInTableStyleReference(known)
                : presentation.TableStyles.Find(id) is null ? null : new TableStyleIdReference(id);
        }
        else if (BuiltInTableStyleIds.TryFind(style, out BuiltInTableStyle builtIn) || TryMember(style, out builtIn))
        {
            reference = new BuiltInTableStyleReference(builtIn);
        }
        else if (presentation.TableStyles.FirstOrDefault(own => string.Equals(own.Name, style, StringComparison.OrdinalIgnoreCase)) is { } custom)
        {
            reference = new TableStyleIdReference(custom.StyleId);
        }

        return reference is not null;
    }

    // The member names of the enumeration too, but not their numbers.
    private static bool TryMember(string style, out BuiltInTableStyle member)
    {
        member = default;
        return style.Length > 0 && char.IsAsciiLetter(style[0]) && Enum.TryParse(style, ignoreCase: true, out member) && Enum.IsDefined(member);
    }

    private static IEnumerable<string> Names(Presentation presentation)
    {
        return Enum.GetValues<BuiltInTableStyle>().Select(BuiltInTableStyleIds.NameOf).Concat(presentation.TableStyles.Select(static own => own.Name)).Distinct(StringComparer.Ordinal);
    }
}
