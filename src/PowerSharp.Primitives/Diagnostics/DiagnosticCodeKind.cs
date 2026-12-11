// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Primitives.Diagnostics;

/// <summary>The three kinds of code that share the <c>PSNNxx</c> scheme (spec 05 section 3.2).</summary>
public enum DiagnosticCodeKind
{
    /// <summary>A diagnostic raised while loading, saving, rendering or converting: <c>PS</c> followed by four digits.</summary>
    Diagnostic,

    /// <summary>An operation error returned by the operations engine to an agent: <c>PSA</c> followed by four digits.</summary>
    OperationError,

    /// <summary>A lint rule of the deck linter: <c>PSL</c> followed by four digits.</summary>
    LintRule,
}
