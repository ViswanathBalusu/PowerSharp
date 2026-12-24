// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using PowerSharp.AgentServer.Http;

namespace PowerSharp.AgentServer.Api;

/// <summary>The templates of the server: their IDs and names. A client never names a file.</summary>
internal static class TemplateEndpoints
{
    internal static void Map(IEndpointRouteBuilder api, ApiServices services)
    {
        var list = new TemplateList([.. services.Host.Options.Templates.Select(template => new TemplateResource(template.Id, template.Name))]);
        _ = api.MapGet("/templates", (RequestDelegate)(context => ApiServices.WriteAsync(context, StatusCodes.Status200OK, list, ApiJsonContext.Default.TemplateList)))
            .WithRules(new EndpointRules());
    }
}
