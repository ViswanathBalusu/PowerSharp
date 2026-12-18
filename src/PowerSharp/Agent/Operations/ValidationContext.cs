// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.AgentInterface.Operations;

/// <summary>
/// What an operation validator sees: the presentation in the state the preceding operations of the batch left it in, and the position of
/// the operation in the batch (spec 38 section 6.2, FR-AIX-030, FR-AIX-136).
/// </summary>
/// <remarks>
/// The engine creates one context per operation; validators only read it. A validator must not change the presentation, so that a batch
/// is validated before anything changes. The helpers for target, kind and range checks and the error reporting of section 6.3 belong to
/// the validation stage (T38.03.05) and the error model (T38.03.07).
/// </remarks>
public sealed class ValidationContext
{
    /// <summary>Creates the context of one operation.</summary>
    /// <param name="presentation">The presentation, in the state left by the preceding operations of the batch.</param>
    /// <param name="operationIndex">The zero-based position of the operation in the batch.</param>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="operationIndex"/> is negative.</exception>
    internal ValidationContext(Presentation presentation, int operationIndex)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentOutOfRangeException.ThrowIfNegative(operationIndex);
        Presentation = presentation;
        OperationIndex = operationIndex;
    }

    /// <summary>Gets the presentation, in the state left by the preceding operations of the batch (FR-AIX-136).</summary>
    public Presentation Presentation { get; }

    /// <summary>Gets the zero-based position of the operation in the batch, the <c>3</c> of the JSON Pointer <c>/ops/3</c>.</summary>
    public int OperationIndex { get; }
}
