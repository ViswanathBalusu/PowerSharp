// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Testing.Snapshots;

/// <summary>
/// Decides whether golden files are written (update mode) or only compared (FR-TST-302). Update mode is
/// requested with the environment variable <see cref="UpdateEnvironmentVariable"/> set to <c>1</c> and is never
/// allowed in continuous integration: when a CI variable (<c>CI</c>, <c>GITHUB_ACTIONS</c> or <c>TF_BUILD</c>) is
/// <c>true</c> or <c>1</c> and the update variable is set to anything but empty or <c>0</c>, every snapshot
/// assertion fails at once with a message that says what to do, instead of rewriting goldens that nobody reviews.
/// </summary>
/// <remarks>
/// The files that update mode changed are listed for reviewers by <c>powersharp-reports snapshot-summary</c>
/// (FR-TST-303), which the pull-request workflow runs on the list of changed files.
/// </remarks>
public static class SnapshotMode
{
    /// <summary>The environment variable that makes snapshot assertions write golden files instead of failing.</summary>
    public const string UpdateEnvironmentVariable = "POWERSHARP_UPDATE_SNAPSHOTS";

    private static readonly string[] s_continuousIntegrationVariables = ["CI", "GITHUB_ACTIONS", "TF_BUILD"];

    /// <summary>Gets a value indicating whether the current process may write golden files.</summary>
    /// <returns><see langword="true"/> when update mode is requested outside CI; <see langword="false"/> when it is not requested.</returns>
    /// <exception cref="AssertFailedException">Update mode is requested in a CI run.</exception>
    public static bool IsUpdateMode()
    {
        return Resolve(Environment.GetEnvironmentVariable);
    }

    /// <summary>Tells whether the value of <see cref="UpdateEnvironmentVariable"/> asks for an update.</summary>
    /// <param name="value">The value of the variable, or <see langword="null"/> when it is not set.</param>
    /// <returns><see langword="true"/> only for <c>1</c>.</returns>
    public static bool IsUpdateRequested(string? value)
    {
        return string.Equals(value, "1", StringComparison.Ordinal);
    }

    /// <summary>Tells whether the environment is a continuous-integration run.</summary>
    /// <param name="getVariable">Reads an environment variable; <see langword="null"/> when it is not set.</param>
    /// <returns><see langword="true"/> when <c>CI</c>, <c>GITHUB_ACTIONS</c> or <c>TF_BUILD</c> is <c>true</c> (any case) or <c>1</c>.</returns>
    public static bool IsContinuousIntegration(Func<string, string?> getVariable)
    {
        ArgumentNullException.ThrowIfNull(getVariable);
        foreach (string name in s_continuousIntegrationVariables)
        {
            string? value = getVariable(name)?.Trim();
            if (string.Equals(value, "true", StringComparison.OrdinalIgnoreCase) || string.Equals(value, "1", StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>The testable core of <see cref="IsUpdateMode"/>: the environment is a parameter.</summary>
    /// <param name="getVariable">Reads an environment variable; <see langword="null"/> when it is not set.</param>
    /// <returns><see langword="true"/> when update mode is requested outside CI.</returns>
    /// <exception cref="AssertFailedException">Update mode is requested in a CI run.</exception>
    internal static bool Resolve(Func<string, string?> getVariable)
    {
        ArgumentNullException.ThrowIfNull(getVariable);
        string? value = getVariable(UpdateEnvironmentVariable);
        string? message = GetCiViolation(value, IsContinuousIntegration(getVariable));
        if (message is not null)
        {
            Assert.Fail(message);
        }

        return IsUpdateRequested(value);
    }

    /// <summary>Gets the failure message for update mode in CI.</summary>
    /// <param name="updateValue">The value of <see cref="UpdateEnvironmentVariable"/>.</param>
    /// <param name="continuousIntegration">Whether the run is a CI run.</param>
    /// <returns>The message, or <see langword="null"/> when the combination is allowed.</returns>
    internal static string? GetCiViolation(string? updateValue, bool continuousIntegration)
    {
        string trimmed = updateValue?.Trim() ?? string.Empty;
        bool requested = trimmed.Length > 0 && !string.Equals(trimmed, "0", StringComparison.Ordinal);
        if (!continuousIntegration || !requested)
        {
            return null;
        }

        return $"{UpdateEnvironmentVariable} is set to '{trimmed}' in a continuous-integration run (CI=true). Golden files are never updated in CI (FR-TST-302), "
            + $"so the snapshot assertions fail. Remove the variable from the workflow; update the snapshots on your machine with {UpdateEnvironmentVariable}=1, "
            + "review the changed files like code and commit them.";
    }
}
