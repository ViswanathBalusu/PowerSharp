using System.Globalization;
using System.Text.RegularExpressions;

namespace PowerSharp.Coverage;

/// <summary>Reads milestone names (<c>M0</c>–<c>M7</c>) of the spec and of the coverage targets.</summary>
internal static partial class Milestones
{
    /// <summary>Gets the number of a milestone or of the first milestone of a range.</summary>
    /// <param name="text">A milestone cell such as <c>M7</c> or <c>M2–M4</c>.</param>
    /// <returns>The number (7, or 2 for the range), or <see langword="null"/> when the text is not a milestone.</returns>
    public static int? Start(string? text)
    {
        if (text is null)
        {
            return null;
        }

        Match match = MilestoneStart().Match(text);
        return match.Success ? int.Parse(match.Groups["n"].Value, CultureInfo.InvariantCulture) : null;
    }

    [GeneratedRegex(@"^\s*M(?<n>[0-9]+)(?!\d)")]
    private static partial Regex MilestoneStart();
}
