// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Diagnostics;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Vba;

/// <summary>
/// Resolves the names of macro hyperlinks and actions (<c>ppaction://macro?name=...</c>, <see cref="Hyperlink.MacroName"/>)
/// against the public procedures of a <see cref="VbaProject"/>, and keeps the links in step when a module is removed
/// (FR-VBA-140, FR-VBA-141). Nothing is compiled or run: a name is matched against the lightweight source scan of
/// <see cref="MacroEnumerator"/>.
/// </summary>
/// <remarks>
/// <para>
/// A macro name resolves in one of four spellings, all compared case-insensitively: <c>Proc</c>, <c>Module.Proc</c>,
/// <c>Project.Module.Proc</c> (the project name must be the name of the project), and any of those behind a document
/// prefix that ends in <c>!</c> (<c>'Deck.pptm'!Module1.Proc</c>); the prefix is ignored because the project that
/// travels with the presentation is the only one that can be searched. A name without a module resolves to the first
/// procedure of that name in module order. A procedure must be a public <c>Sub</c> or <c>Function</c> of a standard
/// module (FR-VBA-142); private procedures and procedures of class, document and designer modules never resolve.
/// </para>
/// <para>
/// Spec 33 does not fix the spellings; they follow what the macro dialogs of PowerPoint store, and the choice is kept in
/// one place (<see cref="Resolve(VbaProject, string)"/>) so that it can be changed without touching the callers.
/// </para>
/// </remarks>
public static class MacroHyperlinkResolver
{
    /// <summary>Resolves a macro name to a procedure of <paramref name="project"/> (FR-VBA-140).</summary>
    /// <param name="project">The project to search, or <see langword="null"/> for a presentation without one, which resolves nothing.</param>
    /// <param name="macroName">The name as stored in the link, in one of the spellings of the type remarks.</param>
    /// <returns>The procedure, or <see langword="null"/> when the name is empty, malformed or names no public procedure of a standard module.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="macroName"/> is <see langword="null"/>.</exception>
    public static VbaMacro? Resolve(VbaProject? project, string macroName)
    {
        ArgumentNullException.ThrowIfNull(macroName);
        if (project is null)
        {
            return null;
        }

        return Resolve(MacroEnumerator.Enumerate(project), project.Name, macroName);
    }

    /// <summary>
    /// Finds the macro hyperlinks and actions of <paramref name="presentation"/> whose name resolves to no public
    /// procedure of its VBA project and reports each as <c>PS3309</c> (FR-VBA-140). The model is not changed: a link to an
    /// unknown procedure stays as it was loaded, and the call does not fail because of it.
    /// </summary>
    /// <param name="presentation">The presentation whose links, in every slide, master, layout, notes master and handout master, are checked.</param>
    /// <returns>
    /// The links that do not resolve, in the order of <see cref="Presentation.Hyperlinks"/>; empty when every macro link
    /// resolves or there is none. A presentation without a VBA project resolves no name, so each of its macro links is returned.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> is <see langword="null"/>.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.CorruptDocumentException">The stored VBA project is damaged and cannot be opened.</exception>
    public static IReadOnlyList<HyperlinkUse> Validate(Presentation presentation)
    {
        ArgumentNullException.ThrowIfNull(presentation);

        List<HyperlinkUse> unresolved = FindUnresolved(presentation, presentation.VbaProject);
        if (unresolved.Count > 0 && presentation.EditDiagnostics is { } reporter)
        {
            foreach (HyperlinkUse use in unresolved)
            {
                string? elementRef = use.ContainerRef;
                reporter.Report(
                    DiagnosticDescriptors.MacroHyperlinkTargetsUnknownProcedure,
                    deduplicationKey: "macroHyperlinkUnknown:" + use.Trigger + ":" + (elementRef ?? use.Value.MacroName),
                    elementRef: elementRef);
            }
        }

        return unresolved;
    }

    /// <summary>
    /// Removes the module <paramref name="moduleName"/> from the VBA project of <paramref name="presentation"/> and resets
    /// the macro hyperlinks and actions that no longer resolve to <see cref="Hyperlink.None"/> (FR-VBA-141). A link that
    /// still resolves, such as an unqualified name that another module declares too, is left as it is.
    /// </summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="moduleName">The module name, compared case-insensitively.</param>
    /// <returns>
    /// The links that were reset, with the link they held before, in the order of <see cref="Presentation.Hyperlinks"/>; empty
    /// when the presentation has no project, the project has no such module, or no link targeted it. No diagnostic is
    /// reported: spec 33 defines none for the removal of a single module (<c>PS3306</c> is for the macro-free save).
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> or <paramref name="moduleName"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The module is a document module, which cannot be removed (FR-VBA-082); nothing changes.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.CorruptDocumentException">The stored VBA project is damaged and cannot be opened.</exception>
    public static IReadOnlyList<HyperlinkUse> RemoveModule(Presentation presentation, string moduleName)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(moduleName);

        VbaProject? project = presentation.VbaProject;
        if (project is null || project.Modules.Find(moduleName) is null)
        {
            return [];
        }

        // Find the links of the module before it goes, because only the project as it was knows what they meant.
        IReadOnlyList<VbaMacro> before = MacroEnumerator.Enumerate(project);
        var targeting = new List<HyperlinkUse>();
        foreach (HyperlinkUse use in HyperlinkQuery.OfPresentation(presentation, null))
        {
            if (use.Value.ActionType == HyperlinkActionType.Macro
                && Resolve(before, project.Name, use.Value.MacroName) is { } macro
                && string.Equals(macro.ModuleName, moduleName, StringComparison.OrdinalIgnoreCase))
            {
                targeting.Add(use);
            }
        }

        _ = project.Modules.Remove(moduleName);
        if (targeting.Count == 0)
        {
            return [];
        }

        IReadOnlyList<VbaMacro> after = MacroEnumerator.Enumerate(project);
        var reset = new List<HyperlinkUse>();
        foreach (HyperlinkUse use in targeting)
        {
            if (Resolve(after, project.Name, use.Value.MacroName) is null)
            {
                HyperlinkQuery.SetSlot(use.Container, use.Trigger, Hyperlink.None);
                reset.Add(use);
            }
        }

        return reset;
    }

    /// <summary>Finds the hyperlinks that run a macro which a project does not have, without a diagnostic.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="project">Its project, or <see langword="null"/> when it has none.</param>
    /// <returns>The hyperlinks.</returns>
    internal static List<HyperlinkUse> FindUnresolved(Presentation presentation, VbaProject? project)
    {
        IReadOnlyList<VbaMacro>? macros = null;
        var unresolved = new List<HyperlinkUse>();
        foreach (HyperlinkUse use in HyperlinkQuery.OfPresentation(presentation, null))
        {
            if (use.Value.ActionType != HyperlinkActionType.Macro)
            {
                continue;
            }

            // The scan is done once, and only when a macro link exists.
            macros ??= project is null ? [] : MacroEnumerator.Enumerate(project);
            if (Resolve(macros, project?.Name, use.Value.MacroName) is null)
            {
                unresolved.Add(use);
            }
        }

        return unresolved;
    }

    private static VbaMacro? Resolve(IReadOnlyList<VbaMacro> macros, string? projectName, string? macroName)
    {
        if (string.IsNullOrWhiteSpace(macroName))
        {
            return null;
        }

        // Drop a document prefix such as 'Deck.pptm'! and the blanks around the name.
        ReadOnlySpan<char> name = macroName.AsSpan();
        int bang = name.LastIndexOf('!');
        if (bang >= 0)
        {
            name = name[(bang + 1)..];
        }

        name = name.Trim();

        string? module = null;
        int lastDot = name.LastIndexOf('.');
        if (lastDot >= 0)
        {
            ReadOnlySpan<char> qualifier = name[..lastDot];
            int firstDot = qualifier.IndexOf('.');
            if (firstDot >= 0)
            {
                // Project.Module.Proc: the project must be the one of the presentation; more than two qualifiers is malformed.
                ReadOnlySpan<char> project = qualifier[..firstDot].Trim();
                qualifier = qualifier[(firstDot + 1)..];
                if (projectName is null
                    || qualifier.Contains('.')
                    || !project.Equals(projectName, StringComparison.OrdinalIgnoreCase))
                {
                    return null;
                }
            }

            module = qualifier.Trim().ToString();
            name = name[(lastDot + 1)..].Trim();
            if (module.Length == 0)
            {
                return null;
            }
        }

        if (name.IsEmpty)
        {
            return null;
        }

        foreach (VbaMacro macro in macros)
        {
            if (name.Equals(macro.Name, StringComparison.OrdinalIgnoreCase)
                && (module is null || string.Equals(macro.ModuleName, module, StringComparison.OrdinalIgnoreCase)))
            {
                return macro;
            }
        }

        return null;
    }
}
