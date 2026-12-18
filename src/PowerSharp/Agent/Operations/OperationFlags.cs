// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.AgentInterface.Operations;

#pragma warning disable CA1711 // The name is the one of the E38 backlog (T38.03.01); the type is a [Flags] enum, so the suffix is accurate.

/// <summary>
/// What an operation does to a presentation, as declared by its <see cref="OperationDescriptor"/> (spec 38 section 6.1, FR-AIX-130).
/// Hosts use the flags to decide which operations need approval or can be retried; the engine checks them where it can.
/// </summary>
/// <remarks><see cref="ReadOnly"/> and <see cref="Destructive"/> exclude each other.</remarks>
[Flags]
public enum OperationFlags
{
    /// <summary>The operation changes the presentation, can be undone and is not known to be idempotent.</summary>
    None = 0,

    /// <summary>The operation never changes the presentation or its version.</summary>
    ReadOnly = 1,

    /// <summary>
    /// The operation deletes or replaces content, for example <c>deleteSlide</c> or <c>deleteElement</c>, so that a host may ask a
    /// person before applying it. History can still undo it.
    /// </summary>
    Destructive = 2,

    /// <summary>Applying the operation twice in a row leaves the presentation as applying it once does, for example <c>setText</c>.</summary>
    Idempotent = 4,
}

#pragma warning restore CA1711
