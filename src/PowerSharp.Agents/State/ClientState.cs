// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Text.Json;
using PowerSharp.AgentInterface;

namespace PowerSharp.Agents;

/// <summary>
/// The <c>client</c> member that a front end sends with a request: what the person looks at (spec 41 section 5.2, FR-AGT-071). It is input that nobody has
/// checked. The JSON Schema is published as <c>agent-client-state</c>.
/// </summary>
public sealed record ClientState
{
    /// <summary>The most refs of <see cref="Selection"/>.</summary>
    public const int MaxSelection = 100;

    /// <summary>Gets the slide that the person sees, or <see langword="null"/>.</summary>
    public ElementRef? CurrentSlide { get; init; }

    /// <summary>Gets the elements that the person has selected.</summary>
    public IReadOnlyList<ElementRef> Selection
    {
        // A member that the JSON does not have is set to null by the generated reader.
        get => field ?? [];
        init;
    }

    /// <summary>Gets how the person sees the slide, or <see langword="null"/>.</summary>
    public ClientView? View { get; init; }

    /// <summary>
    /// Reads the <c>client</c> member of a state that a client sent. Nothing else of the state is looked at: the host has its own (FR-AGT-071).
    /// </summary>
    /// <param name="state">The state as the client sent it.</param>
    /// <returns>What the person looks at, or <see langword="null"/> when the state does not say.</returns>
    /// <exception cref="AgentHostException">The member does not match its schema (<c>PSA4110</c>).</exception>
    public static ClientState? FromState(JsonElement state)
    {
        return ClientStateValidator.Read(state);
    }
}

/// <summary>How a person sees a slide.</summary>
public sealed record ClientView
{
    /// <summary>Gets the zoom, of which 1 is the slide in its real size, or <see langword="null"/>.</summary>
    public double? Zoom { get; init; }
}
