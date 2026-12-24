// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.RegularExpressions;

namespace PowerSharp.Eng.Release;

/// <summary>A release tag (FR-PLT-029, FR-PLT-076, T02.08.02).</summary>
/// <param name="Version">The package version, the tag without its <c>v</c>.</param>
/// <param name="Channel"><c>stable</c>, <c>preview</c> or <c>rc</c>; only <c>stable</c> is not a NuGet prerelease.</param>
internal sealed partial record ReleaseVersion(string Version, string Channel)
{
    public bool Prerelease => Channel != "stable";

    /// <summary>
    /// The version of <paramref name="tag"/>, or <see langword="null"/> when it is not a release tag: <c>vMAJOR.MINOR.PATCH</c>, optionally
    /// followed by <c>-preview.N</c> or <c>-rc.N</c>. Leading zeros and build metadata are not allowed, as in eng/Versioning.targets.
    /// </summary>
    public static ReleaseVersion? Parse(string tag)
    {
        Match match = Tag().Match(tag);
        return match.Success ? new ReleaseVersion(tag[1..], match.Groups["channel"] is { Success: true } channel ? channel.Value : "stable") : null;
    }

    /// <summary>Whether one of the references that contain the commit is <c>main</c> or a <c>release/*</c> branch, local or of <c>origin</c>.</summary>
    public static bool IsOnReleaseBranch(IEnumerable<string> references)
    {
        return references.Any(reference => ReleaseReference().IsMatch(reference.Trim()));
    }

    /// <summary>The text of eng/ReleaseBaseline.props with the baseline set to this version.</summary>
    /// <exception cref="InvalidOperationException">The version is a prerelease, or the text does not have exactly one baseline property.</exception>
    public string SetBaseline(string props)
    {
        if (Prerelease)
        {
            throw new InvalidOperationException($"the baseline is a stable release, not {Version}");
        }

        return Baseline().Count(props) == 1
            ? Baseline().Replace(props, "<PowerSharpReleaseBaselineVersion>" + Version + "</PowerSharpReleaseBaselineVersion>")
            : throw new InvalidOperationException("expected exactly one PowerSharpReleaseBaselineVersion property");
    }

    [GeneratedRegex(@"^v(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)(-(?<channel>preview|rc)\.(0|[1-9][0-9]*))?\z")]
    private static partial Regex Tag();

    [GeneratedRegex(@"^refs/(heads|remotes/origin)/(main|release/.+)$")]
    private static partial Regex ReleaseReference();

    [GeneratedRegex("<PowerSharpReleaseBaselineVersion>[^<]*</PowerSharpReleaseBaselineVersion>")]
    private static partial Regex Baseline();
}
