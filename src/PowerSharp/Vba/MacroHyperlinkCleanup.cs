// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Diagnostics;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Vba;

/// <summary>
/// The macro-triggering actions of a presentation whose VBA project a save drops: the shape and text hyperlinks of
/// <c>ppaction://macro?name=...</c> and the click and hover actions of action buttons that run a macro (spec 33 FR-VBA-101). A save
/// that dropped the project (<see cref="MacroFreeSaveAction.Remove"/>) calls <see cref="Plan"/> and writes every link through
/// <see cref="Effective"/>, so that the file holds <see cref="Hyperlink.None"/> where the model holds a macro.
/// </summary>
/// <remarks>
/// <para>
/// <b>The model stays as it is.</b> A save must not change the presentation it writes (compare FR-PDF-003 and FR-XPS-003 for the exporters), and <see cref="MacroFreeSavePolicy"/> leaves the <see cref="Presentation.VbaProject"/> in place as well, so
/// resetting the links in the model would leave a model whose project is kept and whose links are gone. The reset is therefore recorded
/// in the plan and applied by the writer to what it writes. Spec 33 does not say which of the two is meant (FR-VBA-103 names
/// <c>VbaProject = null</c> as the explicit way to drop macros in the model, and FR-VBA-141 resets links in the model when a module is
/// removed through <see cref="MacroHyperlinkResolver.RemoveModule"/>); the plan is this choice, and <see cref="ResetInModel"/> is the
/// way for a caller that owns a private copy of the model, such as an exporter that works on a clone, to apply the same reset to the model.
/// </para>
/// <para>
/// <b>What counts as a macro action.</b> A link whose <see cref="Hyperlink.ActionType"/> is <see cref="HyperlinkActionType.Macro"/> in any
/// slot that <see cref="HyperlinkQuery"/> lists (shapes and action buttons, which are shapes, and the runs, fields, line breaks and
/// paragraph ends of their text, on every slide, master, layout, notes master and handout master), and, because a damaged link would otherwise
/// survive the drop, an <see cref="HyperlinkActionType.Unknown"/> link whose raw action is <c>ppaction://macro</c> with or without a query
/// (the reader keeps it raw when it carries no macro name). Links to programs, files, URLs and slides are not touched. A link that was
/// reset keeps nothing of the macro: its tooltip, frame and sound go with it, as in <see cref="MacroHyperlinkResolver.RemoveModule"/>.
/// </para>
/// <para>
/// <b>The report.</b> Spec 33 says <c>PS3306</c> is reported once (FR-VBA-100) and that each macro action is reported as part of it
/// (FR-VBA-101). <see cref="MacroFreeSavePolicy.Decide"/> reports the one <c>PS3306</c> for the project. <see cref="Plan"/> reports each reset link
/// as a further occurrence of the same diagnostic: the same code, the same part name and the same message, so the reporter delivers nothing new
/// to the sink and counts the occurrences under the code (FR-DIA-042, <see cref="DiagnosticSummaryEntry.Count"/>), each with the element
/// reference of its link. A caller therefore passes the same <c>partName</c> to both calls; another one would deliver a second <c>PS3306</c>.
/// </para>
/// </remarks>
internal sealed class MacroHyperlinkCleanup
{
    private const string MacroAction = "ppaction://macro";

    private readonly Presentation _presentation;
    private readonly List<HyperlinkUse> _links;
    private readonly HashSet<(ModelNode Container, HyperlinkTrigger Trigger)> _slots;

    private MacroHyperlinkCleanup(Presentation presentation, List<HyperlinkUse> links)
    {
        _presentation = presentation;
        _links = links;
        _slots = new HashSet<(ModelNode, HyperlinkTrigger)>(links.Count);
        foreach (HyperlinkUse use in links)
        {
            _ = _slots.Add((use.Container, use.Trigger));
        }
    }

    /// <summary>Gets the macro actions that the save drops, as the model holds them, in the order of <see cref="Presentation.Hyperlinks"/>.</summary>
    internal IReadOnlyList<HyperlinkUse> Links => _links;

    /// <summary>Gets the number of macro actions that the save drops.</summary>
    internal int Count => _links.Count;

    /// <summary>
    /// Finds the macro actions of <paramref name="presentation"/> without reporting or changing anything.
    /// </summary>
    /// <param name="presentation">The presentation that is saved.</param>
    /// <returns>The plan; empty when the presentation has no macro action.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> is <see langword="null"/>.</exception>
    internal static MacroHyperlinkCleanup Find(Presentation presentation)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        var links = new List<HyperlinkUse>();
        foreach (HyperlinkUse use in HyperlinkQuery.OfPresentation(presentation, null))
        {
            if (IsMacroAction(use.Value))
            {
                links.Add(use);
            }
        }

        return new MacroHyperlinkCleanup(presentation, links);
    }

    /// <summary>
    /// Finds the macro actions of <paramref name="presentation"/> and reports each as <c>PS3306</c> (FR-VBA-101). The model is not changed.
    /// </summary>
    /// <param name="presentation">The presentation that is saved.</param>
    /// <param name="scope">The operation of the save, for the diagnostics.</param>
    /// <param name="partName">The part name that <see cref="MacroFreeSavePolicy.Decide"/> was given; see the remarks of the type.</param>
    /// <returns>The plan the writer consults through <see cref="Effective"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> or <paramref name="scope"/> is <see langword="null"/>.</exception>
    internal static MacroHyperlinkCleanup Plan(Presentation presentation, OperationScope scope, string? partName = null)
    {
        ArgumentNullException.ThrowIfNull(scope);
        MacroHyperlinkCleanup plan = Find(presentation);
        if (plan._links.Count > 0)
        {
            DiagnosticLocation? location = partName is null ? null : new DiagnosticLocation(PartName: partName);
            foreach (HyperlinkUse use in plan._links)
            {
                scope.Diagnostics.Report(DiagnosticDescriptors.VBAProjectAndMacroHyperlinksRemoved, location, elementRef: use.ContainerRef);
            }
        }

        return plan;
    }

    /// <summary>Gets the link that the save writes for one slot: <see cref="Hyperlink.None"/> for a macro action of the plan, the stored link otherwise.</summary>
    /// <param name="container">The shape, run, text field, line break or paragraph that holds the slot, as <see cref="HyperlinkUse.Container"/> gives it.</param>
    /// <param name="trigger">The trigger of the slot.</param>
    /// <param name="stored">The link the model holds in the slot, or <see langword="null"/> for none.</param>
    /// <returns><paramref name="stored"/>, or <see cref="Hyperlink.None"/> when the slot is one of <see cref="Links"/> and still holds a macro action.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="container"/> is <see langword="null"/>.</exception>
    internal Hyperlink? Effective(ModelNode container, HyperlinkTrigger trigger, Hyperlink? stored)
    {
        ArgumentNullException.ThrowIfNull(container);
        return stored is not null && IsMacroAction(stored) && _slots.Contains((container, trigger)) ? Hyperlink.None : stored;
    }

    /// <summary>
    /// Resets every macro action that the model holds now to <see cref="Hyperlink.None"/>, for a caller that owns the model it passed: a private
    /// copy, or a presentation that drops its macros on purpose. Nothing is reported. Links that are not macro actions are left alone.
    /// </summary>
    /// <returns>The number of slots that were reset.</returns>
    internal int ResetInModel()
    {
        // Read the model again: the plan holds the links as they were found, and the model may have moved on since.
        var current = new List<HyperlinkUse>();
        foreach (HyperlinkUse use in HyperlinkQuery.OfPresentation(_presentation, null))
        {
            if (IsMacroAction(use.Value))
            {
                current.Add(use);
            }
        }

        foreach (HyperlinkUse use in current)
        {
            HyperlinkQuery.SetSlot(use.Container, use.Trigger, Hyperlink.None);
        }

        return current.Count;
    }

    private static bool IsMacroAction(Hyperlink? link)
    {
        if (link is null)
        {
            return false;
        }

        if (link.ActionType == HyperlinkActionType.Macro)
        {
            return true;
        }

        // A macro action without a name stays raw (PpActionUri needs the name), and still runs nothing once the project is gone.
        if (link.ActionType == HyperlinkActionType.Unknown && link.RawAction is { } raw
            && raw.StartsWith(MacroAction, StringComparison.OrdinalIgnoreCase))
        {
            return raw.Length == MacroAction.Length || raw[MacroAction.Length] == '?';
        }

        return false;
    }
}
