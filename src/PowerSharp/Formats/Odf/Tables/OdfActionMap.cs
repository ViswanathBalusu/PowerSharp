// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp;

namespace PowerSharp.Formats.Odf.Tables;

/// <summary>What a <c>presentation:action</c> does.</summary>
internal enum OdfActionKind
{
    /// <summary>The model has a fixed action for it.</summary>
    Fixed,

    /// <summary>It shows a page of the document or another document (<c>show</c>).</summary>
    Show,

    /// <summary>It starts a program (<c>execute</c>).</summary>
    Execute,

    /// <summary>It runs a verb of an embedded object (<c>verb</c>).</summary>
    Verb,

    /// <summary>It only plays a sound (<c>sound</c>).</summary>
    Sound,

    /// <summary>The model has nothing for it (<c>hide</c>, <c>fade-out</c>, <c>none</c>).</summary>
    Preserved,
}

/// <summary>The click actions of spec 23 table 5.6.</summary>
internal static class OdfActionMap
{
    private static readonly (string Name, OdfActionKind Kind, Hyperlink? Action)[] s_rows =
    [
        ("next-page", OdfActionKind.Fixed, Hyperlink.NextSlide),
        ("previous-page", OdfActionKind.Fixed, Hyperlink.PreviousSlide),
        ("first-page", OdfActionKind.Fixed, Hyperlink.FirstSlide),
        ("last-page", OdfActionKind.Fixed, Hyperlink.LastSlide),
        ("last-visited-page", OdfActionKind.Fixed, Hyperlink.LastViewedSlide),
        ("stop", OdfActionKind.Fixed, Hyperlink.EndShow),
        ("show", OdfActionKind.Show, null),
        ("execute", OdfActionKind.Execute, null),
        ("verb", OdfActionKind.Verb, null),
        ("sound", OdfActionKind.Sound, null),
        ("hide", OdfActionKind.Preserved, null),
        ("fade-out", OdfActionKind.Preserved, null),
        ("none", OdfActionKind.Preserved, null),
    ];

    /// <summary>Gets the names of the table, in its order.</summary>
    public static string[] Names => Array.ConvertAll(s_rows, static row => row.Name);

    /// <summary>Finds what an action does.</summary>
    /// <param name="name">The value of <c>presentation:action</c>, or <see langword="null"/>.</param>
    /// <param name="kind">What it does.</param>
    /// <param name="action">The action of the model for <see cref="OdfActionKind.Fixed"/>, otherwise <see langword="null"/>.</param>
    /// <returns><see langword="false"/> for a value that is not in the table.</returns>
    public static bool TryGet(string? name, out OdfActionKind kind, out Hyperlink? action)
    {
        foreach ((string candidate, OdfActionKind rowKind, Hyperlink? rowAction) in s_rows)
        {
            if (string.Equals(candidate, name, StringComparison.Ordinal))
            {
                kind = rowKind;
                action = rowAction;
                return true;
            }
        }

        kind = OdfActionKind.Preserved;
        action = null;
        return false;
    }

    /// <summary>Gets the name to write for an action of the model.</summary>
    /// <param name="action">The type of the action.</param>
    /// <returns>The value of <c>presentation:action</c>, or <see langword="null"/> when ODF has none.</returns>
    public static string? GetName(HyperlinkActionType action)
    {
        switch (action)
        {
            case HyperlinkActionType.Slide or HyperlinkActionType.Url:
                return "show";
            case HyperlinkActionType.Program:
                return "execute";
            case HyperlinkActionType.OleVerb:
                return "verb";
            default:
                foreach ((string name, _, Hyperlink? rowAction) in s_rows)
                {
                    if (rowAction?.ActionType == action)
                    {
                        return name;
                    }
                }

                return null;
        }
    }
}
