# Resource loading and security

Status: draft · Task: [T05.15.03](../../backlog/E05-diagnostics-limits-resources.md) · Spec: [05 §3.5, §4.12, §4.13, §6.6, §6.9](../../spec/05-diagnostics-limits-resources.md) · Requirement: FR-DIA-266

A presentation can point at content that is not in its package: a linked picture, a linked video, a linked workbook. PowerSharp calls that content an external resource. This article explains how PowerSharp decides whether to fetch it, how to choose a resolver, what the file-system sandbox checks, and why a web link needs care. For the web, the sample [HTTP resolver](http-resolver.md) shows the protections in code.

## 1. The default denies everything

PowerSharp never fetches an external resource on its own. The default resolver is `ResourceResolvers.DenyAll`, which denies every request with `PS0530`. Loading a document does not request resources. The library asks the resolver only when the content is needed, for example to render, export, embed, import or check links. Those operations are not all built yet, so today no call reaches a resolver.

```csharp
using PowerSharp.Primitives.Resources;

var options = new ResourceResolutionOptions();
// Resolver is ResourceResolvers.DenyAll, so every external request is denied.
options.Validate();
```

Keep the default unless you need external content. If you do need it, give the resolver the smallest set of places it may read from.

## 2. The options

`ResourceResolutionOptions` holds the policy. Change it with a `with` expression.

| Member | Default | Meaning |
|---|---|---|
| `Resolver` | `ResourceResolvers.DenyAll` | Answers each request. It must be thread-safe. |
| `BaseUri` | `null` | Relative targets are resolved against it. |
| `AllowedSchemes` | `file`, `data`, `http`, `https` | Requests in other schemes are denied with `PS0535` before any resolver runs. The schemes `javascript`, `vbscript`, `mhtml`, `jar` and `smb` are always denied. |
| `DecodeDataUris` | `true` | `data:` URIs are decoded by the library, without the resolver. |
| `PerResourceTimeout` | 30 s | One request, with its redirects, gets this time. A timeout is `PS0533`. |
| `CacheResults` | `true` | The outcome of a request is kept for the presentation, and concurrent requests for the same resource share one call. |
| `MaxRedirects` | 5 | More redirects give `PS0537`. |

`AllowedSchemes` only says what may be asked for. Each resolver still decides what it serves.

`LoadOptions` and `SaveOptions` do not carry a `Resources` property yet. Passing these options to a load or a save is planned (IR-DIA-002).

## 3. Resolvers

`ResourceResolvers` has five ways to make a resolver. Chain them so that the first one that answers wins.

| Factory | Serves |
|---|---|
| `DenyAll` | Nothing. The default. |
| `FileSystem(options)` | Files below the allowed roots, through the sandbox in section 5. |
| `InMemory(dictionary)` | Content that you already hold, keyed by an absolute URI. |
| `Callback(function)` | Whatever your function returns. |
| `Chain(resolvers...)` | Asks each resolver in order. The first answer other than `UseDefault` wins. |

A resolver answers with a `ResourceResolution`:

| Answer | Meaning | Diagnostic |
|---|---|---|
| `Provided(content)` | Use this content. | none (`PS0538` if a redirect substituted it) |
| `Redirect(target)` | Ask again for this target. | none, up to `MaxRedirects` |
| `Denied(reason)` | Not allowed. | `PS0530` |
| `NotFound(reason)` | Not there, or the media type is wrong. | `PS0531` |
| `Skip` | Leave it out on purpose. | none |
| `UseDefault` | Let the next resolver in the chain answer. At the end of a chain it is a denial. | none, or `PS0530` at the end |

The next sample serves one picture from memory and denies everything else.

```csharp
using System.Threading.Tasks;
using PowerSharp.Primitives.Resources;

byte[] logo = [0x89, 0x50, 0x4E, 0x47]; // placeholder bytes for the example

IResourceResolver images = ResourceResolvers.Callback((request, cancellationToken) =>
{
    if (request.Target == "logo.png")
    {
        return ValueTask.FromResult<ResourceResolution>(
            new ResourceResolution.Provided(ResourceContent.FromBytes(logo, "image/png")));
    }

    return ValueTask.FromResult<ResourceResolution>(new ResourceResolution.UseDefault());
});

var options = new ResourceResolutionOptions
{
    Resolver = ResourceResolvers.Chain(images, ResourceResolvers.DenyAll),
    CacheResults = true,
};
options.Validate();
```

A `Provided` content is read through a byte limit. Content bigger than the request's limit is discarded and reported as `PS0532`. A media type that is not accepted is `PS0531`.

## 4. Data URIs

A `data:` URI carries its content in the address. The library decodes it without calling the resolver, as long as `DecodeDataUris` is true. The decoded size is limited by the `MaxExternalResourceBytes` limit (see the [limits guide](../limits/presets.md)). A malformed data URI is `PS0534`.

`DataUri.TryDecode` is public, so you can check a value yourself.

```csharp
using System;
using PowerSharp.Primitives.Resources;

DataUriStatus status = DataUri.TryDecode("data:image/png;base64,iVBORw0KGgo=", 1024 * 1024, out DataUriContent? content);
if (status == DataUriStatus.Decoded)
{
    Console.WriteLine(content!.MediaType);
}
```

## 5. The file-system sandbox

`ResourceResolvers.FileSystem` serves files only from the directories you name. Create it with `FileSystemResolverOptions`.

```csharp
using System;
using System.IO;
using PowerSharp.Primitives.Resources;

string assets = Path.GetFullPath("assets", AppContext.BaseDirectory);
var sandbox = new FileSystemResolverOptions([assets])
{
    MaxBytes = 32L * 1024 * 1024,
    AllowLinksInsideRoots = false,
};

var options = new ResourceResolutionOptions
{
    Resolver = ResourceResolvers.Chain(ResourceResolvers.FileSystem(sandbox), ResourceResolvers.DenyAll),
};
options.Validate();
```

| Option | Default | Meaning |
|---|---|---|
| `AllowedRoots` | none, at least one | Absolute directories. Each is canonicalized once, when the resolver is created. |
| `AllowUncPaths` | `false` | UNC paths are denied. See section 6. |
| `AllowLinksInsideRoots` | `true` | Links, junctions and other reparse points inside a root are followed. When `false`, a request that passes through a link is denied. |
| `MaxBytes` | 256 MiB | A longer file is denied before it is read. |

For each request the resolver runs these checks, in order:

1. The text of the path. It rejects UNC paths, device and extended paths (`\\?\`, `\\.\`), alternate data stream syntax, and control characters.
2. Canonicalization with `Path.GetFullPath`.
3. The root check. The path must lie below a root, on a directory separator boundary, with the case rules of the root's file system. `/data2` is not below `/data`.
4. The link walk. Every link on the path is followed to its final target, and that target must lie below a root.
5. The file itself. A directory is refused. A file longer than `MaxBytes` is refused before it is opened. An empty file is served without being opened. Any other file is opened read-only with `FileShare.Read`, and its length is checked again while it is read.

The reasons in the answers never contain a path, so the diagnostics do not reveal the file system.

Know the limit of this check. The checks and the open are two system calls. A process that can write inside a root can swap a checked file for a link in between. The sandbox protects against what a document asks for. It does not protect against another writer inside the roots. Keep the roots to directories that only you write to.

## 6. UNC paths

A UNC path such as `\\server\share\logo.png` names a remote host. Opening it can send your machine's credentials to that host. The sandbox therefore denies UNC paths, and so does a `file://server/share` URI. Turn `AllowUncPaths` on only when you control the server and you know that the credentials are safe there.

## 7. Web links and server-side request forgery

A link in a deck is written by the author of the deck. If your server opens decks from other people, the author chooses where your server connects. An attacker can point a link at a cloud metadata service, at a database that listens on loopback, or at your internal network. This is server-side request forgery (SSRF).

The library contains no HTTP client (FR-DIA-266). A web link is served only by a resolver that you write. The sample [HTTP resolver](http-resolver.md) in `samples/Resources/HttpResolver` shows the protections. It is a copy-ready starting point:

- Only `https` is served by default. The URI must not carry a user name or password, and the port must be 80 or 443.
- An address is classified before any connection. Loopback, link-local (cloud metadata), private, multicast and other special ranges are refused. The classes come from the IANA registries.
- The name is resolved once, in the socket connect callback. Every address of the answer must be allowed, and the connection goes to an address that was checked. This stops DNS rebinding.
- Redirects are followed by the resolver, and each hop is checked again. The number of redirects is limited.
- A time limit covers the whole request, and a size limit covers the body. The media type must be on an allow-list.
- The request sends no credentials and no cookies, and it uses no proxy.

Put the sample in a chain with `DenyAll` at the end, as in section 3, so that every other scheme is denied.

## 8. Caching

With `CacheResults`, a resolved result is kept for the presentation. The key is the normalized resolved URI and the kind of resource. Concurrent requests for one key share one call to the resolver. The cache is released when the presentation is disposed.

Only results that do not depend on the operation are kept for later requests. Content, a denial, an absence and a skip are kept. A timeout, a resolver failure, a size or media-type rejection and a limit of the options are given to the requests that waited for them, and then forgotten. When an operation fails, the entries that it created are released.

## 9. Find the external targets without fetching them

`Presentation.GetExternalResources()` lists every external target in the deck: its kind, the element that owns it, the target as written and the relationship ID. It fetches nothing.

```csharp
using System;
using PowerSharp;

using Presentation deck = Presentation.Create();
var targets = deck.GetExternalResources();
Console.WriteLine($"External targets: {targets.Count}");
```

Today the list is empty. The model areas that hold linked content register their sources when they are built, and none is registered yet. A deck with no external target gives an empty list, which is correct.

## 10. Checklist

- Keep `DenyAll` unless you need external content.
- Give the file-system resolver only the directories it needs. Keep `AllowUncPaths` off.
- Serve web links only through a resolver with the checks of section 7.
- Put your resolver in a chain, and end the chain with `DenyAll`.
- Read the outcome codes (`PS0530` to `PS0540`) in the [codes reference](../../reference/codes.md).
