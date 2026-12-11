using System;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using HttpResolver;
using PowerSharp.Primitives.Resources;

// The transcript must not depend on the machine or on the network: every target below is refused (or passed on) from the URI alone,
// before any name is looked up and before any connection is opened.
Console.WriteLine("== Address classes ==");
foreach (string text in new[] { "93.184.216.34", "127.0.0.1", "169.254.169.254", "10.1.2.3", "100.64.0.1", "224.0.0.1", "::1", "fe80::1", "fd00::1", "::ffff:10.0.0.1", "2606:4700::1111" })
{
    Console.WriteLine($"{text} -> {AddressClassifier.Classify(IPAddress.Parse(text))}");
}

Console.WriteLine();
Console.WriteLine("== Targets with the strict defaults ==");
using var resolver = new HttpResourceResolver();
foreach (string target in new[]
{
    "http://images.example.com/logo.png",
    "https://127.0.0.1/logo.png",
    "https://169.254.169.254/latest/meta-data/",
    "https://[::ffff:10.0.0.1]/logo.png",
    "https://2130706433/logo.png",
    "https://user:secret@images.example.com/logo.png",
    "https://images.example.com:8443/logo.png",
    "ftp://images.example.com/logo.png",
})
{
    ResourceResolution answer = await resolver.ResolveAsync(Request(target), CancellationToken.None);
    Console.WriteLine($"{target} -> {Describe(answer)}");
}

Console.WriteLine();
Console.WriteLine("== In a resolution chain ==");
// The HTTP resolver answers UseDefault for what it does not serve, so it composes with the other resolvers.
IResourceResolver chain = ResourceResolvers.Chain(resolver, ResourceResolvers.DenyAll);
var options = new ResourceResolutionOptions { Resolver = chain, MaxRedirects = 3, PerResourceTimeout = TimeSpan.FromSeconds(30) };
options.Validate();
Console.WriteLine($"resolver: {options.Resolver.GetType().Name}, schemes: {string.Join(",", options.AllowedSchemes.Order(StringComparer.Ordinal))}");

static ResourceRequest Request(string target)
{
    var uri = new Uri(target);
    return new ResourceRequest(ResourceKind.Image, ResourcePurpose.Render, target, uri, null, null, null, null, Array.Empty<string>(), 1024 * 1024);
}

static string Describe(ResourceResolution answer)
{
    return answer switch
    {
        ResourceResolution.Denied denied => $"denied: {denied.Reason}",
        ResourceResolution.NotFound notFound => $"not found: {notFound.Reason}",
        ResourceResolution.UseDefault => "not served by this resolver",
        _ => answer.GetType().Name,
    };
}
