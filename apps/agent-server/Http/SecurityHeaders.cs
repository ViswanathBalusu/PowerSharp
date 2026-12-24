// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using Microsoft.AspNetCore.Http;

namespace PowerSharp.AgentServer.Http;

/// <summary>
/// Sets the headers that every answer has (FR-AGT-356). The files of the web app get the policy of spec 41 section 8.2. All other answers are data, and their policy says that
/// a browser that opens one as a document must load and run nothing.
/// </summary>
internal sealed class SecurityHeaders
{
    private const string DataPolicy = "default-src 'none'; frame-ancestors 'none'; base-uri 'none'; form-action 'none'; sandbox";

    private static readonly PathString[] s_data = ["/api", "/agui", "/mcp", "/a2a", "/.well-known", "/healthz", "/readyz"];

    private readonly RequestDelegate _next;
    private readonly string _appPolicy;
    private readonly bool _isBehindTls;

    public SecurityHeaders(RequestDelegate next, ServerOptions options)
    {
        _next = next;
        _appPolicy = AppPolicy(options.Bearer?.Authority);
        _isBehindTls = options.TlsTerminatedByProxy;
    }

    internal static string AppPolicy(Uri? authority)
    {
        string connect = authority is null ? "'self'" : "'self' " + authority.GetLeftPart(UriPartial.Authority);
        return "default-src 'self'; script-src 'self'; style-src 'self'; img-src 'self' blob: data:; font-src 'self'; connect-src " + connect
            + "; frame-ancestors 'none'; object-src 'none'; base-uri 'self'; form-action 'self'";
    }

    public Task InvokeAsync(HttpContext context)
    {
        IHeaderDictionary headers = context.Response.Headers;
        headers.XContentTypeOptions = "nosniff";
        headers["Referrer-Policy"] = "no-referrer";
        headers["Cross-Origin-Opener-Policy"] = "same-origin";
        headers["Cross-Origin-Resource-Policy"] = "same-origin";
        headers.ContentSecurityPolicy = s_data.Any(path => context.Request.Path.StartsWithSegments(path)) ? DataPolicy : _appPolicy;
        if (context.Request.IsHttps || _isBehindTls)
        {
            headers.StrictTransportSecurity = "max-age=31536000";
        }

        return _next(context);
    }
}
