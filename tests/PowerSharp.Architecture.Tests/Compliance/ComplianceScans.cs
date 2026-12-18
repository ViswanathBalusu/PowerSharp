// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.RegularExpressions;
using PowerSharp.Architecture.Tests.Security;

namespace PowerSharp.Architecture.Tests.Compliance;

/// <summary>
/// The compliance rules of spec 37 decided on compiled assemblies (T37.02.01, T37.02.03): no licensing, activation or metering code outside the
/// compatibility facade (FR-CMP-004, FR-CMP-005, TR-CMP-004), no public version constants and one SemVer 2.0.0 informational version on every
/// assembly (FR-CMP-006). Every method is a pure function of <see cref="ComplianceFacts"/> and returns one message per violation.
/// </summary>
internal static partial class ComplianceScans
{
    /// <summary>The only assembly that may carry the no-op licensing and metering shims (FR-CMP-067): the Aspose.Slides compatibility facade.</summary>
    public const string FacadeAssembly = "PowerSharp.Compat.AsposeSlides";

    /// <summary>Words of a type or member name that say it is about licensing, activation or metering. Compared in lower case against the words of a PascalCase name.</summary>
    private static readonly HashSet<string> s_licensingWords = new(StringComparer.Ordinal)
    {
        "license", "licenses", "licence", "licences", "licensing", "licensed", "licensee", "licensor", "licenser",
        "activation", "activations", "activate", "activated", "activator",
        "metered", "metering",
    };

    /// <summary>
    /// Members whose names hold a licensing word without being about licensing: <c>SvgEvent.OnActivate</c> names the SVG event <c>activate</c> (W3C SVG 1.1 section 18, spec 29 FR-SVG-088),
    /// whose attribute is <c>onactivate</c>. Each entry is the declaring type and the member name, joined by a dot.
    /// </summary>
    private static readonly HashSet<string> s_unrelatedMembers = new(StringComparer.Ordinal) { "PowerSharp.Export.Svg.SvgEvent.OnActivate" };

    /// <summary>Words of a constant's name that say it is a version or revision number.</summary>
    private static readonly HashSet<string> s_versionWords = new(StringComparer.Ordinal) { "version", "versions", "revision" };

    /// <summary>Host labels of a URL that name a license, activation or metering service.</summary>
    private static readonly HashSet<string> s_serviceHostLabels = new(StringComparer.Ordinal)
    {
        "license", "licence", "licensing", "licensor", "activation", "activate", "metering", "metered",
    };

    /// <summary>Words in the path of a URL that name an activation or metering call.</summary>
    private static readonly HashSet<string> s_serviceUrlWords = new(StringComparer.Ordinal)
    {
        "activate", "activation", "activations", "metering", "metered",
    };

    /// <summary>Namespaces whose types do network I/O. A reference to the namespace or to anything below it is a network reference.</summary>
    private static readonly string[] s_networkNamespaces =
    [
        "System.Net.Http",
        "System.Net.Sockets",
        "System.Net.WebSockets",
        "System.Net.Mail",
        "System.Net.Quic",
        "System.Net.Security",
        "System.Net.NetworkInformation",
    ];

    /// <summary>Single types that do network I/O.</summary>
    private static readonly string[] s_networkTypes =
    [
        "System.Net.WebClient",
        "System.Net.WebRequest",
        "System.Net.HttpWebRequest",
        "System.Net.FtpWebRequest",
        "System.Net.HttpListener",
        "System.Net.ServicePointManager",
        "System.Net.Dns",
    ];

    /// <summary>Assemblies that only exist to do network I/O.</summary>
    private static readonly string[] s_networkAssemblies =
    [
        "System.Net.Http",
        "System.Net.Http.Json",
        "System.Net.Sockets",
        "System.Net.WebSockets",
        "System.Net.WebSockets.Client",
        "System.Net.Requests",
        "System.Net.WebClient",
        "System.Net.Mail",
        "System.Net.HttpListener",
        "System.Net.Quic",
        "System.Net.NameResolution",
        "System.Net.Ping",
    ];

    /// <summary>The official SemVer 2.0.0 grammar (semver.org), anchored.</summary>
    [GeneratedRegex(@"^(0|[1-9]\d*)\.(0|[1-9]\d*)\.(0|[1-9]\d*)(?:-((?:0|[1-9]\d*|\d*[a-zA-Z-][0-9a-zA-Z-]*)(?:\.(?:0|[1-9]\d*|\d*[a-zA-Z-][0-9a-zA-Z-]*))*))?(?:\+([0-9a-zA-Z-]+(?:\.[0-9a-zA-Z-]+)*))?$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex SemVerPattern();

    [GeneratedRegex(@"[A-Z]+(?![a-z])|[A-Z]?[a-z]+|[0-9]+", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex NameWordPattern();

    [GeneratedRegex(@"\b(?:https?|wss?|ftp)://[^\s""'<>]+", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase, matchTimeoutMilliseconds: 1000)]
    private static partial Regex UrlPattern();

    [GeneratedRegex(@"^[0-9a-f]{7,64}$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex RevisionPattern();

    /// <summary>Splits a PascalCase name into its lower-case words: <c>IMeteredKey</c> gives <c>i</c>, <c>metered</c>, <c>key</c>.</summary>
    /// <param name="name">The simple name.</param>
    /// <returns>The words.</returns>
    public static IReadOnlyList<string> Words(string name)
    {
        return [.. NameWordPattern().Matches(name).Select(static match => match.Value.ToLowerInvariant())];
    }

    /// <summary>Checks that the assembly defines no type or member about licensing, activation or metering (FR-CMP-004, TR-CMP-004).</summary>
    /// <param name="facts">The assembly.</param>
    /// <returns>The violations.</returns>
    public static IReadOnlyList<string> CheckNoLicensingTypes(ComplianceFacts facts)
    {
        if (IsFacade(facts))
        {
            return [];
        }

        List<string> violations = [];
        foreach (string type in facts.TypeNames.Where(static name => HasLicensingWord(SimpleName(name))))
        {
            violations.Add($"{facts.AssemblyName} defines the type {type}. PowerSharp is MIT licensed and has no license key, activation or metering code; only {FacadeAssembly} may carry no-op shims (FR-CMP-004, FR-CMP-067, TR-CMP-004).");
        }

        foreach (MemberFact member in facts.Members.Where(static member => IsLicensingMember(member)))
        {
            violations.Add($"{facts.AssemblyName} defines the member {member.DeclaringType}.{member.Name}. PowerSharp has no license key, activation or metering code outside {FacadeAssembly} (FR-CMP-004, TR-CMP-004).");
        }

        return Distinct(violations);
    }

    /// <summary>
    /// Checks that the assembly does not contact a license, activation or metering service (FR-CMP-005): no string of its code is a URL that names
    /// such a service, and no network API is used together with licensing code. Network APIs alone are the business of the security tests
    /// (NFR-NFR-175).
    /// </summary>
    /// <param name="facts">The assembly.</param>
    /// <returns>The violations.</returns>
    public static IReadOnlyList<string> CheckNoLicenseServiceAccess(ComplianceFacts facts)
    {
        if (IsFacade(facts))
        {
            return [];
        }

        List<string> violations = [];
        List<string> serviceUrls = [.. ServiceUrls(facts)];
        foreach (string url in serviceUrls)
        {
            violations.Add($"{facts.AssemblyName} contains the URL {url}, which names a license, activation or metering service. Library code never contacts such a service (FR-CMP-005).");
        }

        IReadOnlyList<string> network = NetworkReferences(facts);
        bool licensingCode = serviceUrls.Count > 0
            || facts.TypeNames.Any(static name => HasLicensingWord(SimpleName(name)))
            || facts.Members.Any(static member => IsLicensingMember(member));
        if (network.Count > 0 && licensingCode)
        {
            violations.Add($"{facts.AssemblyName} refers to network APIs ({string.Join(", ", network)}) and contains licensing, activation or metering code, so it can reach a license service. Library code never contacts one (FR-CMP-005).");
        }

        return Distinct(violations);
    }

    /// <summary>Checks that the assembly exposes no public or protected <c>const</c> field that holds a version or revision (FR-CMP-006, TR-CMP-004).</summary>
    /// <param name="facts">The assembly.</param>
    /// <returns>The violations.</returns>
    public static IReadOnlyList<string> CheckNoVersionConstants(ComplianceFacts facts)
    {
        return Distinct(
        [
            .. facts.ExposedConstants
                .Where(static constant => Words(constant.Name).Any(s_versionWords.Contains))
                .Select(constant => $"{facts.AssemblyName} exposes the constant {constant.DeclaringType}.{constant.Name}. A const compiles into its callers and goes stale; report the version through AssemblyInformationalVersionAttribute and AssemblyName.Version instead (FR-CMP-006)."),
        ]);
    }

    /// <summary>
    /// Checks the informational version of an assembly (FR-CMP-006, FR-PLT-029): the attribute exists, its value is a SemVer 2.0.0 version whose major
    /// part is the major part of the assembly version, and the build metadata, when there is any, is a commit hash. A revision is required when
    /// <paramref name="revisionExpected"/> is true (the build ran in a git checkout) and is never invented otherwise.
    /// </summary>
    /// <param name="facts">The assembly.</param>
    /// <param name="revisionExpected">Whether the source revision was available to the build.</param>
    /// <returns>The violations.</returns>
    public static IReadOnlyList<string> CheckInformationalVersion(ComplianceFacts facts, bool revisionExpected)
    {
        string? value = facts.InformationalVersion;
        if (value is null)
        {
            return [$"{facts.AssemblyName} has no AssemblyInformationalVersionAttribute. Every assembly carries its SemVer 2.0.0 version and source revision (FR-CMP-006); see eng/Versioning.targets."];
        }

        Match match = SemVerPattern().Match(value);
        if (!match.Success)
        {
            return [$"{facts.AssemblyName} has the informational version '{value}', which is not a SemVer 2.0.0 version (FR-CMP-006)."];
        }

        List<string> violations = [];
        string major = match.Groups[1].Value;
        if (major != facts.AssemblyVersion.Major.ToString(System.Globalization.CultureInfo.InvariantCulture))
        {
            violations.Add($"{facts.AssemblyName} has the informational version '{value}' but the assembly version {facts.AssemblyVersion}; their major parts must agree (FR-PLT-029).");
        }

        Group metadata = match.Groups[5];
        if (metadata.Success)
        {
            if (!RevisionPattern().IsMatch(metadata.Value))
            {
                violations.Add($"{facts.AssemblyName} has the build metadata '{metadata.Value}' in its informational version '{value}'; the metadata is the source revision, 7 to 64 lower-case hexadecimal digits (FR-CMP-006).");
            }
        }
        else if (revisionExpected)
        {
            violations.Add($"{facts.AssemblyName} has the informational version '{value}' without the source revision, although the build ran in a git checkout. The version ends in +<commit SHA> (FR-CMP-006, FR-PLT-029); see eng/Versioning.targets.");
        }

        return violations;
    }

    private static bool IsFacade(ComplianceFacts facts)
    {
        return string.Equals(facts.AssemblyName, FacadeAssembly, StringComparison.Ordinal);
    }

    private static bool IsLicensingMember(MemberFact member)
    {
        return HasLicensingWord(member.Name) && !s_unrelatedMembers.Contains(member.DeclaringType + "." + member.Name);
    }

    private static bool HasLicensingWord(string name)
    {
        return Words(name).Any(s_licensingWords.Contains);
    }

    private static string SimpleName(string fullName)
    {
        int start = fullName.LastIndexOfAny(['.', '+']);
        string name = start < 0 ? fullName : fullName[(start + 1)..];
        int arity = name.IndexOf('`', StringComparison.Ordinal);
        return arity < 0 ? name : name[..arity];
    }

    private static IEnumerable<string> ServiceUrls(ComplianceFacts facts)
    {
        foreach (string text in facts.UserStrings)
        {
            foreach (Match match in UrlPattern().Matches(text))
            {
                string url = match.Value;
                if (!Uri.TryCreate(url, UriKind.Absolute, out Uri? uri))
                {
                    continue;
                }

                bool hostIsService = uri.Host.Split('.').Any(label => s_serviceHostLabels.Contains(label.ToLowerInvariant()));
                bool pathIsService = Words(uri.AbsolutePath).Any(s_serviceUrlWords.Contains);
                if (hostIsService || pathIsService)
                {
                    yield return url;
                }
            }
        }
    }

    private static IReadOnlyList<string> NetworkReferences(ComplianceFacts facts)
    {
        List<string> found = [];
        found.AddRange(facts.References.AssemblyReferences.Where(reference => s_networkAssemblies.Contains(reference, StringComparer.Ordinal)));
        foreach (TypeReferenceFact type in facts.References.TypeReferences)
        {
            bool inNamespace = s_networkNamespaces.Any(ns => type.FullName.StartsWith(ns + ".", StringComparison.Ordinal));
            bool listed = s_networkTypes.Any(name => type.FullName == name || type.FullName.StartsWith(name + "+", StringComparison.Ordinal));
            if (inNamespace || listed)
            {
                found.Add(type.FullName);
            }
        }

        return [.. found.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];
    }

    private static List<string> Distinct(IEnumerable<string> violations)
    {
        return [.. violations.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];
    }
}
