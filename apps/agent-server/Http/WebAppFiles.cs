// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Extensions.FileProviders;

namespace PowerSharp.AgentServer.Http;

/// <summary>
/// Serves the built web app at <c>/</c> (FR-AGT-350). Its files are public, because the sign-in is a part of it. The address of a view of the app gives its page; the names of
/// the endpoints and the names of files that are not there do not.
/// </summary>
internal static class WebAppFiles
{
    private const string Page = "/index.html";

    internal static bool Exists(ServerOptions options)
    {
        return File.Exists(Path.Combine(options.WebRoot, Page[1..]));
    }

    internal static void Use(IApplicationBuilder app, ServerOptions options)
    {
        if (!Exists(options))
        {
            return;
        }

        // Files whose names begin with a dot, and links, are not served.
        var files = new PhysicalFileProvider(options.WebRoot);
        _ = app.Use(next => context =>
        {
            if (context.GetEndpoint() is null && HttpMethods.IsGet(context.Request.Method) && IsView(context.Request.Path))
            {
                context.Request.Path = Page;
            }

            return next(context);
        });
        _ = app.UseStaticFiles(new StaticFileOptions
        {
            FileProvider = files,
            ServeUnknownFileTypes = false,
            RedirectToAppendTrailingSlash = false,
            ContentTypeProvider = new FileExtensionContentTypeProvider(),
            OnPrepareResponse = static prepared =>
            {
                // The build puts a digest into the names of its assets. The page names them, so it has to be fresh.
                bool isAsset = prepared.Context.Request.Path.StartsWithSegments("/assets");
                prepared.Context.Response.Headers.CacheControl = isAsset ? "public, max-age=31536000, immutable" : "no-cache";
            },
        });
    }

    private static bool IsView(PathString path)
    {
        string value = path.Value ?? "/";
        return !value.AsSpan(value.LastIndexOf('/') + 1).Contains('.')
            && !path.StartsWithSegments("/api") && !path.StartsWithSegments("/agui") && !path.StartsWithSegments("/mcp") && !path.StartsWithSegments("/a2a")
            && !path.StartsWithSegments("/.well-known") && !path.StartsWithSegments("/healthz") && !path.StartsWithSegments("/readyz");
    }
}
