// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats.Ppt.Tables;

namespace PowerSharp.Formats.Ppt.Actions;

/// <summary>
/// Maps the actions that run a macro, a program, an OLE verb, a media object or a custom show (T22.12.03, FR-PPT-193, FR-PPT-194).
/// </summary>
/// <remarks>
/// Nothing is run. Macros and programs are found by the risk reports through <see cref="Presentation.Hyperlinks"/>, where
/// <see cref="Hyperlink.Classify"/> tells <see cref="HyperlinkRisk.Macro"/> and <see cref="HyperlinkRisk.Program"/>.
/// </remarks>
/// <param name="shows">The custom shows, which exist before the first action is read.</param>
internal sealed class SpecialActionMapper(CustomShowCollection shows)
{
    /// <summary>Maps an action.</summary>
    /// <param name="action">The action.</param>
    /// <param name="name">The <c>MacroNameAtom</c>: the name of the macro or the show, or the path of the program.</param>
    /// <param name="oleVerb">The OLE verb.</param>
    /// <param name="returnAfterShow">Whether the show comes back to the slide.</param>
    /// <returns>The link, or <see langword="null"/> when the action is none of these or its target is missing.</returns>
    internal Hyperlink? Map(PptAction action, string? name, byte oleVerb, bool returnAfterShow)
    {
        return action switch
        {
            PptAction.Macro => string.IsNullOrEmpty(name) ? null : Hyperlink.RunMacro(name),
            PptAction.Program => string.IsNullOrEmpty(name) ? null : Hyperlink.RunProgram(ExHyperlinkMapper.ToTarget(name)),
            PptAction.Ole => Hyperlink.InvokeOleVerb(oleVerb),
            PptAction.Media => Hyperlink.StartStopMedia,
            PptAction.CustomShow => MapShow(name, returnAfterShow),
            _ => null,
        };
    }

    /// <summary>Links to a custom show.</summary>
    /// <param name="name">The name of the show.</param>
    /// <param name="returnAfter">Whether the show comes back to the slide.</param>
    /// <returns>The link, or <see langword="null"/> when there is no such show.</returns>
    internal Hyperlink? MapShow(string? name, bool returnAfter)
    {
        return !string.IsNullOrEmpty(name) && shows.FindByName(name) is { } show ? Hyperlink.ToCustomShow(show, returnAfter) : null;
    }
}
