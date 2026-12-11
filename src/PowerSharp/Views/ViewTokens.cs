// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp;

/// <summary>The <c>ST_ViewType</c> and <c>ST_SplitterBarState</c> tokens of <see cref="ViewType"/> and <see cref="SplitterBarState"/> (SR-DOM-090, SR-DOM-091). Tokens are case-sensitive.</summary>
internal static class ViewTokens
{
    // Indexed by the enum value minus one: NotDefined has no token of its own.
    private static readonly string[] s_viewTypes =
    [
        "sldView", "sldMasterView", "notesView", "handoutView", "notesMasterView", "outlineView", "sldSorterView", "sldThumbnailView",
    ];

    // Indexed by the enum value.
    private static readonly string[] s_barStates = ["minimized", "restored", "maximized"];

    /// <summary>Gets the token of a last view.</summary>
    /// <param name="type">A view type.</param>
    /// <returns>The <c>ST_ViewType</c> token, or <see langword="null"/> for <see cref="ViewType.NotDefined"/>, which writes no attribute.</returns>
    /// <exception cref="System.ArgumentOutOfRangeException"><paramref name="type"/> is not a member.</exception>
    internal static string? ToToken(ViewType type)
    {
        ModelProperty.ThrowIfUndefined(type, nameof(type));
        return type == ViewType.NotDefined ? null : s_viewTypes[(int)type - 1];
    }

    /// <summary>Maps a token to its view type.</summary>
    /// <param name="token">The attribute value.</param>
    /// <param name="type">The member, or <see cref="ViewType.NotDefined"/> when the token is not in the schema.</param>
    /// <returns><see langword="true"/> when the token is in the schema.</returns>
    /// <exception cref="System.ArgumentNullException"><paramref name="token"/> is <see langword="null"/>.</exception>
    internal static bool TryParse(string token, out ViewType type)
    {
        int index = ModelProperty.IndexOfToken(s_viewTypes, token);
        type = index < 0 ? ViewType.NotDefined : (ViewType)(index + 1);
        return index >= 0;
    }

    /// <summary>Gets the token of a splitter bar state.</summary>
    /// <param name="state">A bar state.</param>
    /// <returns>The <c>ST_SplitterBarState</c> token.</returns>
    /// <exception cref="System.ArgumentOutOfRangeException"><paramref name="state"/> is not a member.</exception>
    internal static string ToToken(SplitterBarState state)
    {
        ModelProperty.ThrowIfUndefined(state, nameof(state));
        return s_barStates[(int)state];
    }

    /// <summary>Maps a token to its splitter bar state.</summary>
    /// <param name="token">The attribute value.</param>
    /// <param name="state">The member, or <see cref="SplitterBarState.Restored"/> (the schema default) when the token is not in the schema.</param>
    /// <returns><see langword="true"/> when the token is in the schema.</returns>
    /// <exception cref="System.ArgumentNullException"><paramref name="token"/> is <see langword="null"/>.</exception>
    internal static bool TryParse(string token, out SplitterBarState state)
    {
        int index = ModelProperty.IndexOfToken(s_barStates, token);
        state = index < 0 ? SplitterBarState.Restored : (SplitterBarState)index;
        return index >= 0;
    }
}
