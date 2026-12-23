// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.AgentInterface.Views;

/// <summary>Counts the tokens that a text takes in the input of a model (spec 38 section 5.3); plug in the tokenizer of your model.</summary>
public interface ITokenEstimator
{
    /// <summary>Counts the tokens of a text.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The number of tokens, never negative.</returns>
    int Count(ReadOnlySpan<char> text);
}
