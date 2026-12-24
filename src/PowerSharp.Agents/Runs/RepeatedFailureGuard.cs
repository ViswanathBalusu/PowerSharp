// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;

namespace PowerSharp.Agents;

/// <summary>
/// Ends a run whose model makes the same failing tool call over and over (FR-AGT-100). Two calls are the same when the tool, the arguments and the version of the deck
/// that the model has seen are: a model that read the deck again after somebody changed it is not repeating itself.
/// </summary>
internal sealed class RepeatedFailureGuard(int maxRepetitions)
{
    private readonly Dictionary<string, int> _failures = new(StringComparer.Ordinal);

    /// <summary>Counts a call that failed.</summary>
    /// <exception cref="AgentHostException">It was repeated too often (<c>PSA4108</c>).</exception>
    internal void OnFailure(string tool, string arguments, long? version)
    {
        // A digest, because the arguments can be long and all of them are kept as long as the run lasts.
        string key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(tool + "\n" + version?.ToString(System.Globalization.CultureInfo.InvariantCulture) + "\n" + arguments)));
        int count = _failures.GetValueOrDefault(key);
        _failures[key] = count + 1;
        if (count > maxRepetitions)
        {
            throw HostErrors.Budget("The model has repeated the same failing tool call too often.");
        }
    }
}
