// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Binding;

/// <summary>
/// A template could not be bound: a path has no value under <see cref="UnresolvedPolicy.Error"/>, an expression or a value cannot be used (<c>PSA4003</c>), or the result would exceed a limit
/// (<c>PSA4002</c>). The template is as it was.
/// </summary>
public sealed class BindingException : PowerSharpException
{
    internal BindingException(IReadOnlyList<OpError> errors)
        : base(DiagnosticCode.Parse(errors[0].Code, CultureInfo.InvariantCulture), Describe(errors))
    {
        Errors = errors;
    }

    /// <summary>Gets every error, at least one. <see cref="OpError.Target"/> is the ref of the shape in the template.</summary>
    public IReadOnlyList<OpError> Errors { get; }

    private static string Describe(IReadOnlyList<OpError> errors)
    {
        string first = errors[0].Message + (errors[0].Target is { } target ? " (" + target + ")" : string.Empty);
        return errors.Count == 1 ? first : string.Create(CultureInfo.InvariantCulture, $"{first} There are {errors.Count - 1} more errors.");
    }
}
