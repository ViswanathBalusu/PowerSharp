// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Agents;

/// <summary>What an ID stands for. It decides the first letter of the ID.</summary>
public enum EntityKind
{
    /// <summary>A workspace: <c>w_</c>.</summary>
    Workspace = 0,

    /// <summary>A thread whose ID the client did not choose: <c>t_</c>.</summary>
    Thread = 1,

    /// <summary>A message of a thread: <c>m_</c>.</summary>
    Message = 2,

    /// <summary>A run: <c>r_</c>.</summary>
    Run = 3,

    /// <summary>An interaction: <c>i_</c>.</summary>
    Interaction = 4,

    /// <summary>An artifact: <c>a_</c>.</summary>
    Artifact = 5,

    /// <summary>An uploaded file: <c>u_</c>.</summary>
    Upload = 6,
}

/// <summary>
/// Makes the 128 random bits of each ID that the host gives out (FR-AGT-008). The default is <see cref="RandomIdSource"/>; another source is for tests that need
/// the same IDs in every run.
/// </summary>
/// <remarks>
/// An ID is no secret and gives no access by itself, because every look-up names a principal as well. It must still not be guessable, so that nobody can probe
/// for the IDs of others. An implementation is called concurrently and never returns the same value twice for one kind.
/// </remarks>
public interface IIdSource
{
    /// <summary>Makes a value that was not used before for the kind.</summary>
    /// <param name="kind">What the ID is for.</param>
    /// <returns>The value, whose 32 hexadecimal digits follow the letter of the kind.</returns>
    UInt128 NextValue(EntityKind kind);
}
