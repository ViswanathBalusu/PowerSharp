// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using PowerSharp.AgentInterface.Operations.Text;
using PowerSharp.Equations;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.SmartArt;
using PowerSharp.Tables;

namespace PowerSharp.AgentInterface.Operations.Equations;

/// <summary>The equations that the refs of an operation address: by themselves, or as all of a paragraph, text, shape, page or deck.</summary>
internal static class MathTargets
{
    /// <summary>The text that operations with a scope search: without layouts and masters, which have refs of their own.</summary>
    public static TextSearchOptions Scope()
    {
        return new TextSearchOptions { Scopes = TextSearchScopes.Slides | TextSearchScopes.Notes };
    }

    /// <summary>Resolves a ref to one equation, or reports <c>PSA1905</c> with the refs of those nearby.</summary>
    public static bool TryMath(ValidationContext context, string target, string pointer, bool overrideLocks, [NotNullWhen(true)] out MathItem? item)
    {
        item = null;
        if (!TextTargets.RefuseRange(context, target, pointer) || !context.TryResolveTarget(target, pointer, out object? node))
        {
            return false;
        }

        if (node is not MathItem found)
        {
            MathOperationErrors.NotMath(context, pointer, node, "a math: ref");
            return false;
        }

        item = found;
        return TextTargets.CheckLock(context, found, overrideLocks, pointer);
    }

    /// <summary>Resolves a ref to an equation or to those of a scope, or reports why it is neither.</summary>
    public static (bool IsMath, List<MathItem> Items)? Validate(ValidationContext context, string target, string pointer, bool overrideLocks)
    {
        if (!TextTargets.RefuseRange(context, target, pointer) || !context.TryResolveTarget(target, pointer, out object? node))
        {
            return null;
        }

        if (node is not (MathItem or PowerSharp.Presentation or SlideBase or Shape or TableCell or SmartArtNode or TextBody or Paragraph))
        {
            MathOperationErrors.NotMath(context, pointer, node, "a math: ref, or the ref of a paragraph, text, shape, cell or slide");
            return null;
        }

        List<MathItem> items = In([node]);
        return CheckLocks(context, items, overrideLocks, pointer) ? (node is MathItem, items) : null;
    }

    public static bool CheckLocks(ValidationContext context, IEnumerable<MathItem> items, bool overrideLocks, string pointer)
    {
        return items.GroupBy(static item => TextTargets.ShapeOf(item)).All(group => TextTargets.CheckLock(context, group.First(), overrideLocks, pointer));
    }

    /// <summary>The equations of an operation that was checked, each once; those of the deck when it has no refs.</summary>
    public static List<MathItem> Resolve(ApplyContext context, string? target, IReadOnlyList<string>? targets)
    {
        return target is null && targets is null
            ? In([context.Presentation])
            : In([.. TextTargets.List(target, targets).Select(context.ResolveReference<object>)]);
    }

    public static List<MathItem> In(IEnumerable<object> nodes)
    {
        var items = new List<MathItem>();
        var seen = new HashSet<MathItem>(ReferenceEqualityComparer.Instance);
        foreach (object node in nodes)
        {
            IEnumerable<MathItem> found = node is MathItem item ? [item] : TextScopes.Collect([node], Scope()).SelectMany(static entry => entry.Paragraph.Items).OfType<MathItem>();
            items.AddRange(found.Where(seen.Add));
        }

        return items;
    }

    public static void Changing(ApplyContext context, MathItem item)
    {
        if (item.Parent is Paragraph { Body: { } body })
        {
            TextTargets.Changing(context, body);
        }

        context.ReportChanging(TextTargets.RefOf(item));
    }
}
