// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using PowerSharp.Ai;
using PowerSharp.Conversion;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Mcp.Tool;

/// <summary>Checks the settings and makes the server from them. Everything that can be wrong shows here, before a client is served.</summary>
internal sealed class ToolServer : IDisposable
{
    /// <summary>The variable with the password of the certificate. Every user of a machine can see command lines, so there is no option for it.</summary>
    internal const string PasswordVariable = "POWERSHARP_MCP_CERTIFICATE_PASSWORD";

    private const int MaxKeySetBytes = 1 << 20;
    private const int MaxPasswordBytes = 4096;

    private readonly ToolHost _host;
    private X509Certificate2? _certificate;

    private ToolServer(ToolSettings settings, ToolHost host)
    {
        _host = host;
        Roots = RootsOf(settings, host);
        Server = ServerOf(settings);
        Http = settings.Transport == TransportKind.Http ? HttpOf(settings.Http) : null;
        Check(Server, Http);
    }

    /// <summary>Gets the directories that the server may use.</summary>
    internal IReadOnlyList<string> Roots { get; }

    internal PowerSharpMcpServerOptions Server { get; }

    /// <summary>Gets the settings of the port, or <see langword="null"/> for standard input and output.</summary>
    internal McpHttpOptions? Http { get; }

    /// <summary>Checks the settings. Nothing is opened but the files that they name.</summary>
    /// <exception cref="ToolException">A setting is not valid.</exception>
    internal static ToolServer Create(ToolSettings settings, ToolHost host)
    {
        return new ToolServer(settings, host);
    }

    /// <summary>Makes the server.</summary>
    /// <exception cref="ToolException">The audit log cannot be opened.</exception>
    internal McpServerHost Build()
    {
        var builder = new McpServerBuilder(Server);
        try
        {
            return (Http is null ? builder.UseStdio() : builder.UseHttp(Http)).Build();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new ToolException("The audit log cannot be opened.");
        }
    }

    public void Dispose()
    {
        _certificate?.Dispose();
    }

    private static void Check(PowerSharpMcpServerOptions options, McpHttpOptions? http)
    {
        try
        {
            options.Validate();
            http?.Validate();
        }
        catch (ArgumentException exception)
        {
            throw new ToolException("The settings are not valid: " + exception.Message);
        }
    }

    private static List<string> RootsOf(ToolSettings settings, ToolHost host)
    {
        if (settings.AllowedRoots is null && settings.Transport == TransportKind.Http)
        {
            throw new ToolException("Over http the directories must be named: use --allow-root, or 'allowedRoots' in the configuration file. An empty list there means no file access.");
        }

        var roots = new List<string>();
        foreach (string directory in settings.AllowedRoots ?? [host.CurrentDirectory])
        {
            string root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory));
            if (Path.GetPathRoot(root) == root)
            {
                throw new ToolException(
                    settings.AllowedRoots is null
                        ? "The program was started in the root of the file system, which it does not take as the directory for decks. Name one with --allow-root."
                        : "The root of a file system cannot be an allowed directory. Name the directory with the decks.");
            }

            if (!Directory.Exists(root))
            {
                throw new ToolException("The allowed directory '" + root + "' does not exist.");
            }

            if (!roots.Contains(root))
            {
                roots.Add(root);
            }
        }

        return roots;
    }

    private PowerSharpMcpServerOptions ServerOf(ToolSettings settings)
    {
        ResourceLimits content = settings.Preset switch
        {
            LimitsPreset.Server => ResourceLimits.Server,
            LimitsPreset.TrustedDesktop => ResourceLimits.TrustedDesktop,
            _ => ResourceLimits.Untrusted,
        };
        McpServerLimits limits = settings.Limits;
        return new PowerSharpMcpServerOptions
        {
            AllowedRoots = Roots,
            AllowOverwriteWithoutApproval = settings.AllowOverwrite,
            AcceptLegacyClients = settings.AcceptLegacyClients,
            Audit = settings.AuditLog is { } log ? new McpAuditOptions { File = log } : null,
            CallTimeout = limits.CallTimeout,
            DeckIdleTimeout = limits.DeckIdleTimeout,
            Session = new PresentationSessionOptions { Operations = ImportOperations.Registry, LintRules = ExportLintModules.All, MaxOpenDecks = limits.MaxOpenDecks, Limits = content with { MaxInputBytes = limits.MaxFileBytes, MaxDuration = limits.CallTimeout } },
            Tools = new ToolsetOptions
            {
                MaxRenderPixels = limits.MaxRenderPixels,
                MaxResultTokens = limits.MaxResultTokens,
                Approval = settings.Approval == ApprovalMode.Ask ? null : new FixedApproval(settings.Approval == ApprovalMode.Allow, settings.AllowOverwrite),
                UnexpectedError = OnUnexpectedError,
            },
        };
    }

    private McpHttpOptions HttpOf(HttpSettings settings)
    {
        IPAddress address = settings.Bind.Equals("localhost", StringComparison.OrdinalIgnoreCase) ? IPAddress.Loopback
            : IPAddress.TryParse(settings.Bind.Trim('[', ']'), out IPAddress? parsed) ? parsed
            : throw new ToolException("The address to listen on must be an IP address or localhost.");
        if (!IPAddress.IsLoopback(address))
        {
            if (settings.Authorization is null)
            {
                throw new ToolException("Other computers can reach the address to listen on. That needs access tokens: set 'http.authorization' in the configuration file.");
            }

            if (settings.Certificate is null && !settings.TlsTerminatedByProxy)
            {
                throw new ToolException(
                    "Access tokens must be encrypted on the way to other computers: set 'http.certificate' in the configuration file, or 'http.tlsTerminatedByProxy' when a proxy with TLS is in front.");
            }
        }

        if (settings.AllowedHosts.Count > 0 && settings.Authorization is null)
        {
            throw new ToolException("'http.allowedHosts' means that other computers can reach the server. That needs access tokens: set 'http.authorization' in the configuration file.");
        }

        _certificate = settings.Certificate is { } file ? Load(file, settings.CertificatePasswordFile) : null;
        return new McpHttpOptions
        {
            Endpoint = new IPEndPoint(address, settings.Port),
            Path = settings.Path,
            AllowedHosts = settings.AllowedHosts,
            AllowedOrigins = settings.AllowedOrigins,
            MaxConnections = settings.Connections,
            MaxConcurrentCalls = settings.ConcurrentCalls,
            MaxSubscriptions = settings.Subscriptions,
            Certificate = _certificate,
            TlsTerminatedByProxy = settings.TlsTerminatedByProxy,
            Authorization = settings.Authorization is { } authorization ? AuthorizationOf(authorization) : null,
        };
    }

    private static McpAuthorizationOptions AuthorizationOf(AuthorizationSettings settings)
    {
        if (!Uri.TryCreate(settings.Resource, UriKind.Absolute, out Uri? resource) || !Uri.TryCreate(settings.Issuer, UriKind.Absolute, out Uri? issuer))
        {
            throw new ToolException("'http.authorization' takes addresses such as https://slides.example.com/mcp for 'resource' and https://login.example.com for 'issuer'.");
        }

        // The keys are read again and again later on; a wrong path must show now.
        _ = ReadFile(settings.KeysFile, MaxKeySetBytes, "The file with the keys of the issuer");
        try
        {
            return new McpAuthorizationOptions
            {
                Resource = resource,
                AuthorizationServers = [issuer],
                ReadScope = settings.ReadScope,
                WriteScope = settings.WriteScope,
                ExportScope = settings.ExportScope,
                Validator = new JwtTokenValidator(new JwtTokenValidatorOptions
                {
                    Issuer = settings.Issuer,
                    Audience = settings.Resource,
                    SubjectClaim = settings.SubjectClaim,

                    // Reading a file costs nothing, and a key that was taken back must not live long.
                    KeyLifetime = TimeSpan.FromMinutes(1),
                    FetchKeys = async token => await File.ReadAllBytesAsync(settings.KeysFile, token).ConfigureAwait(false),
                }),
            };
        }
        catch (ArgumentException exception)
        {
            throw new ToolException("The settings of 'http.authorization' are not valid: " + exception.Message);
        }
    }

    private X509Certificate2 Load(string file, string? passwordFile)
    {
        byte[] content = ReadFile(file, MaxKeySetBytes, "The certificate");
        string? password = _host.Variable(PasswordVariable) is { Length: > 0 } value ? value
            : passwordFile is null ? null
            : Encoding.UTF8.GetString(ReadFile(passwordFile, MaxPasswordBytes, "The file with the password of the certificate")).TrimEnd('\r', '\n');
        try
        {
            X509Certificate2 certificate = X509CertificateLoader.LoadPkcs12(content, password);
            if (certificate.HasPrivateKey)
            {
                return certificate;
            }

            certificate.Dispose();
        }
        catch (CryptographicException)
        {
            throw new ToolException("The certificate cannot be opened: it is no PKCS #12 file, or the password is wrong or missing.");
        }

        throw new ToolException("The certificate has no private key.");
    }

    private static byte[] ReadFile(string path, int maxBytes, string what)
    {
        try
        {
            return SmallFile.Read(path, maxBytes);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new ToolException(what + " cannot be read: '" + path + "'.");
        }
    }

    // The message of an exception can have text of a deck in it, so only the kind and the place are written.
    private void OnUnexpectedError(Exception exception, string correlation)
    {
        _host.Error.WriteLine(string.Create(CultureInfo.InvariantCulture, $"powersharp-mcp: unexpected error {correlation}: {exception.GetType().FullName}\n{exception.StackTrace}"));
    }
}
