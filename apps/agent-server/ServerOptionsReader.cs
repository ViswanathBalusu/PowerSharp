// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Net;
using Microsoft.Extensions.Configuration;
using PowerSharp.Agents;

namespace PowerSharp.AgentServer;

/// <summary>
/// Reads the settings from the configuration and checks all of them before anything starts (FR-AGT-353, FR-AGT-361). A key that nobody knows is an error, because a setting for
/// security that is misspelled would otherwise be one that is not set. An error names the key only.
/// </summary>
internal sealed class ServerOptionsReader
{
    internal const string DefaultAddress = "http://127.0.0.1:5180";

    private readonly Dictionary<string, string> _values = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _known = new(StringComparer.OrdinalIgnoreCase);

    private ServerOptionsReader(IConfiguration configuration)
    {
        foreach ((string key, string? value) in configuration.AsEnumerable())
        {
            if (!string.IsNullOrWhiteSpace(value))
            {
                _values[key] = value.Trim();
            }
        }
    }

    /// <summary>Reads and checks the settings.</summary>
    /// <exception cref="ServerConfigurationException">A setting is unknown, is missing or has a value that it must not have.</exception>
    internal static ServerOptions Read(IConfiguration configuration)
    {
        return new ServerOptionsReader(configuration).Read();
    }

    private ServerOptions Read()
    {
        ListenAddress[] addresses = [.. (Text("Urls") ?? DefaultAddress).Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(ParseAddress)];
        BearerOptions? bearer = ReadBearer();
        Uri? publicAddress = Origin("PublicAddress");
        string? certificate = Text("Tls:Certificate");
        string? password = Text("Tls:CertificatePassword");
        string? templates = Text("Templates");
        var options = new ServerOptions
        {
            Addresses = addresses,
            PublicAddress = publicAddress,
            DataRoot = Path.GetFullPath(Text("DataRoot") ?? DefaultDataRoot()),
            WebRoot = Path.GetFullPath(Text("WebRoot") ?? Path.Combine(AppContext.BaseDirectory, "wwwroot")),
            Templates = templates is null ? null : Path.GetFullPath(templates),
            Bearer = bearer,
            AllowedOrigins = [.. List("AllowedOrigins").Select(value => OriginOf("AllowedOrigins", value).GetLeftPart(UriPartial.Authority))],
            AllowedHosts = HostsOf(publicAddress, bearer is null),
            CertificateFile = certificate is null ? null : Path.GetFullPath(certificate),
            CertificatePassword = password is null ? null : new ServerSecret(password),
            TlsTerminatedByProxy = Flag("Tls:TerminatedByProxy"),
            Model = ReadModel(),
            Limits = ReadLimits(),
            HostLimits = ReadHostLimits(),
            LogContent = Flag("LogContent"),
            ShutdownTimeout = TimeSpan.FromSeconds(Number("ShutdownTimeoutSeconds", 20, 1, 600)),
        };
        if (Flag("Doors:Mcp"))
        {
            throw new ServerConfigurationException("'Doors:Mcp' cannot be on: this version of the server has no MCP endpoint.");
        }

        if (Flag("Doors:A2A"))
        {
            throw new ServerConfigurationException("'Doors:A2A' cannot be on: this version of the server has no A2A endpoint.");
        }

        foreach (string key in _values.Keys)
        {
            if (!_known.Contains(key))
            {
                throw new ServerConfigurationException("The setting '" + Display(key) + "' is not known.");
            }
        }

        Check(options);
        return options;
    }

    private static void Check(ServerOptions options)
    {
        if (options.Addresses.Count == 0)
        {
            throw new ServerConfigurationException("'Urls' names no address.");
        }

        bool isPublic = options.Addresses.Any(address => !address.IsLoopback);
        if (isPublic && options.Bearer is null)
        {
            throw new ServerConfigurationException(
                "'Urls' has an address that other machines can reach. That needs bearer tokens: set 'Authentication:Mode' to 'bearer' with an issuer, an audience and the address of its keys.");
        }

        if (options.Addresses.Any(address => !address.IsLoopback && !address.IsHttps) && !options.TlsTerminatedByProxy)
        {
            throw new ServerConfigurationException(
                "Tokens must be encrypted on the way to other machines: use an https address with 'Tls:Certificate', or set 'Tls:TerminatedByProxy' when a proxy with TLS is in front.");
        }

        if (options.Addresses.Any(address => address.IsHttps) != options.CertificateFile is not null)
        {
            throw new ServerConfigurationException("An https address in 'Urls' and 'Tls:Certificate' belong together.");
        }

        if (options.Bearer is not null && options.PublicAddress is null)
        {
            throw new ServerConfigurationException("With bearer tokens 'PublicAddress' is needed: the address under which clients reach the server.");
        }

        if (isPublic && options.PublicAddress!.Scheme != Uri.UriSchemeHttps)
        {
            throw new ServerConfigurationException("'PublicAddress' must be an https address when other machines can reach the server.");
        }

        if (options.WebRoot is { } web && IsInside(options.DataRoot, web))
        {
            throw new ServerConfigurationException("'DataRoot' must not be inside 'WebRoot': its files would be public.");
        }
    }

    private BearerOptions? ReadBearer()
    {
        string mode = Text("Authentication:Mode") ?? "loopback";
        if (mode.Equals("loopback", StringComparison.OrdinalIgnoreCase))
        {
            // The other settings are not taken in silence: somebody who sets an issuer wants tokens to be checked.
            return _values.Keys.Any(key => key.StartsWith("Authentication:", StringComparison.OrdinalIgnoreCase) && !key.Equals("Authentication:Mode", StringComparison.OrdinalIgnoreCase))
                ? throw new ServerConfigurationException("The settings below 'Authentication' need 'Authentication:Mode' to be 'bearer'.")
                : null;
        }

        if (!mode.Equals("bearer", StringComparison.OrdinalIgnoreCase))
        {
            throw new ServerConfigurationException("'Authentication:Mode' is 'loopback' or 'bearer'.");
        }

        string issuer = Required("Authentication:Issuer");
        Uri keys = SecureAddress("Authentication:KeysAddress", Required("Authentication:KeysAddress"));
        return new BearerOptions
        {
            Issuer = issuer,
            Audience = Required("Authentication:Audience"),
            KeysAddress = keys,
            PrincipalClaim = Text("Authentication:PrincipalClaim") ?? "sub",
            Authority = SecureAddress("Authentication:Authority", Text("Authentication:Authority") ?? issuer),
            ClientId = Text("Authentication:ClientId"),
            ReadScope = Scope("Authentication:ReadScope"),
            WriteScope = Scope("Authentication:WriteScope"),
            ExportScope = Scope("Authentication:ExportScope"),
        };
    }

    private ModelOptions? ReadModel()
    {
        string? address = Text("Model:Address");
        string? name = Text("Model:Name");
        string? key = Text("Model:Key");
        string? display = Text("Model:DisplayName");
        if (address is null && name is null && key is null && display is null)
        {
            return null;
        }

        if (address is null || name is null || key is null)
        {
            string missing = address is null ? "Model:Address" : name is null ? "Model:Name" : "Model:Key";
            throw new ServerConfigurationException("A model needs 'Model:Address', 'Model:Name' and 'Model:Key'; '" + missing + "' is missing.");
        }

        // It goes into a header, where a line end or another control character must not be.
        if (key.Any(static c => c is <= ' ' or > '~'))
        {
            throw new ServerConfigurationException("'Model:Key' has a character that a key cannot have.");
        }

        return new ModelOptions(SecureAddress("Model:Address", address), name, new ServerSecret(key), display);
    }

    private ServerLimits ReadLimits()
    {
        var defaults = new ServerLimits();
        return new ServerLimits
        {
            RunsPerPrincipal = (int)Number("Limits:RunsPerPrincipal", defaults.RunsPerPrincipal, 1, 1000),
            Runs = (int)Number("Limits:Runs", defaults.Runs, 1, 10_000),
            StreamsPerPrincipal = (int)Number("Limits:StreamsPerPrincipal", defaults.StreamsPerPrincipal, 1, 1000),
            RequestsPerMinute = (int)Number("Limits:RequestsPerMinute", defaults.RequestsPerMinute, 1, 1_000_000),
            WorkspacesPerPrincipal = (int)Number("Limits:WorkspacesPerPrincipal", defaults.WorkspacesPerPrincipal, 1, 100_000),
            Connections = (int)Number("Limits:Connections", defaults.Connections, 1, 100_000),
        };
    }

    private AgentHostLimits ReadHostLimits()
    {
        AgentHostLimits defaults = AgentHostLimits.Default;
        return defaults with
        {
            MaxRequestBytes = Number("Limits:RequestBytes", defaults.MaxRequestBytes, 1024, 1L << 30),
            MaxDeckUploadBytes = Number("Limits:DeckUploadBytes", defaults.MaxDeckUploadBytes, 1024, 1L << 32),
            MaxFileUploadBytes = Number("Limits:FileUploadBytes", defaults.MaxFileUploadBytes, 1024, 1L << 32),
            MaxUploadsPerWorkspace = (int)Number("Limits:UploadsPerWorkspace", defaults.MaxUploadsPerWorkspace, 1, 10_000),
            MaxArtifactBytesPerWorkspace = Number("Limits:ArtifactBytesPerWorkspace", defaults.MaxArtifactBytesPerWorkspace, 1024, 1L << 40),
        };
    }

    // The names that a request may give for the server. A page that lets its own name point to this machine sends that name, so it is not among them.
    private string[] HostsOf(Uri? publicAddress, bool isLoopback)
    {
        var hosts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string host in List("AllowedHosts"))
        {
            if (host.Contains('*') || Uri.CheckHostName(host.Trim('[', ']')) == UriHostNameType.Unknown)
            {
                throw new ServerConfigurationException("'AllowedHosts' takes names or addresses of hosts, without a port and without '*'.");
            }

            _ = hosts.Add(host);
        }

        if (publicAddress is not null)
        {
            _ = hosts.Add(publicAddress.Host);
        }

        if (isLoopback)
        {
            hosts.UnionWith(["localhost", "127.0.0.1", "[::1]"]);
        }

        return [.. hosts];
    }

    private static ListenAddress ParseAddress(string text)
    {
        const string Rule = "'Urls' takes addresses such as http://127.0.0.1:5180: http or https, 'localhost', an IP address or '*' for all, and a port.";
        bool isAll = text.Contains("//*", StringComparison.Ordinal) || text.Contains("//+", StringComparison.Ordinal);
        string address = isAll ? text.Replace("//*", "//0.0.0.0", StringComparison.Ordinal).Replace("//+", "//0.0.0.0", StringComparison.Ordinal) : text;
        if (!Uri.TryCreate(address, UriKind.Absolute, out Uri? uri) || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)
            || uri.PathAndQuery != "/" || uri.UserInfo.Length > 0 || uri.Fragment.Length > 0)
        {
            throw new ServerConfigurationException(Rule);
        }

        bool isHttps = uri.Scheme == Uri.UriSchemeHttps;
        if (isAll)
        {
            return new ListenAddress(null, false, uri.Port, isHttps);
        }

        return uri.Host.Equals("localhost", StringComparison.OrdinalIgnoreCase) ? new ListenAddress(null, true, uri.Port, isHttps)
            : IPAddress.TryParse(uri.Host.Trim('[', ']'), out IPAddress? ip) ? new ListenAddress(ip, false, uri.Port, isHttps)
            : throw new ServerConfigurationException(Rule);
    }

    private static string DefaultDataRoot()
    {
        string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.DoNotVerify);
        return local.Length == 0 ? throw new ServerConfigurationException("'DataRoot' is needed: this account has no folder for the data of applications.") : Path.Combine(local, "PowerSharp", "agent-server");
    }

    private static bool IsInside(string path, string directory)
    {
        string relative = Path.GetRelativePath(directory, path);
        return relative == "." || (!relative.StartsWith("..", StringComparison.Ordinal) && !Path.IsPathRooted(relative));
    }

    private Uri? Origin(string key)
    {
        return Text(key) is { } value ? OriginOf(key, value) : null;
    }

    private static Uri OriginOf(string key, string value)
    {
        return Uri.TryCreate(value, UriKind.Absolute, out Uri? uri) && uri.Scheme is "http" or "https" && uri.PathAndQuery == "/" && uri.UserInfo.Length == 0 && uri.Fragment.Length == 0
            ? uri
            : throw new ServerConfigurationException("'" + key + "' takes an origin: http or https, a host and a port, without a path.");
    }

    // A key or a token goes there, and what comes back is believed. Plain text is for this machine only.
    private static Uri SecureAddress(string key, string value)
    {
        return Uri.TryCreate(value, UriKind.Absolute, out Uri? uri) && uri.UserInfo.Length == 0 && uri.Query.Length == 0 && uri.Fragment.Length == 0
            && (uri.Scheme == Uri.UriSchemeHttps || (uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback))
            ? uri
            : throw new ServerConfigurationException("'" + key + "' takes an https address, or an http address of this machine, without a user, a query and a fragment.");
    }

    private string? Scope(string key)
    {
        return Text(key) is not { } scope ? null
            : scope.All(static c => c is > ' ' and <= '~' and not ('"' or '\\')) ? scope
            : throw new ServerConfigurationException("'" + key + "' takes one scope.");
    }

    private string Required(string key)
    {
        return Text(key) ?? throw new ServerConfigurationException("With bearer tokens '" + key + "' is needed.");
    }

    private string? Text(string key)
    {
        _ = _known.Add(key);
        return _values.GetValueOrDefault(key);
    }

    private bool Flag(string key)
    {
        return Text(key) is { } value && (bool.TryParse(value, out bool flag) ? flag : throw new ServerConfigurationException("'" + key + "' is 'true' or 'false'."));
    }

    private long Number(string key, long fallback, long min, long max)
    {
        return Text(key) is not { } value ? fallback
            : long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out long number) && number >= min && number <= max ? number
            : throw new ServerConfigurationException(string.Create(CultureInfo.InvariantCulture, $"'{key}' takes a whole number from {min} to {max}."));
    }

    // A list is one text with ';' or an array of the file.
    private List<string> List(string key)
    {
        var values = new List<string>();
        if (Text(key) is { } text)
        {
            values.AddRange(text.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
        }

        for (int i = 0; Text(key + ":" + i.ToString(CultureInfo.InvariantCulture)) is { } item; i++)
        {
            values.Add(item);
        }

        return values;
    }

    // Somebody may have written the secret where the name belongs.
    private static string Display(string key)
    {
        return key.Length <= 64 && key.All(static c => char.IsAsciiLetterOrDigit(c) || c is ':' or '_' or '-' or '.') ? key : "(not shown)";
    }
}
