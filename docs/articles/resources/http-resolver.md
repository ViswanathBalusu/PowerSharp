# Fetching linked resources over HTTP, safely

Status: draft · Task: [T05.04.07](../../backlog/E05-diagnostics-limits-resources.md) · Spec: [05 §3.5, §4.13, §6.6](../../spec/05-diagnostics-limits-resources.md) · Requirement: FR-DIA-266, NFR-NFR-175 · Sample: `samples/Resources/HttpResolver`

A deck can link a picture, a video or a workbook by address. PowerSharp never fetches such a link itself: library code has no HTTP client (FR-DIA-266, NFR-NFR-175), and the default resolver denies every request (FR-DIA-230). If your application must follow web links, you supply an `IResourceResolver` that does it. This article explains why that resolver needs care, and walks through a sample that you can copy.

The sample is `samples/Resources/HttpResolver`. It uses the .NET shared framework only (`HttpClient`, `SocketsHttpHandler`, `Dns`). Nothing in it is a PowerSharp API, so you can change every line.

## 1. Why a resolver for the web is dangerous

The address in a deck comes from whoever wrote the deck. If your server opens decks that other people upload, those people choose which addresses your server requests. That is server-side request forgery (SSRF). The requests leave your server, with your server's network access and identity:

| Address in the deck | What the request reaches |
|---|---|
| `http://169.254.169.254/latest/meta-data/` | The cloud metadata service of the host, which hands out credentials. |
| `https://127.0.0.1:9200/_search` | A service that listens on the loopback interface only, such as a database admin port. |
| `http://10.0.3.17/admin` | Your internal network, behind the firewall. |
| `https://[::ffff:10.0.3.17]/` | The same, written as an IPv4-mapped IPv6 address to slip past a text filter. |
| `https://files.attacker.example/logo.png` | A name whose DNS answer is `93.184.216.34` for your check and `127.0.0.1` for your connection (DNS rebinding). |
| `https://cdn.example.com/logo.png` | A public server that answers with a redirect to one of the addresses above. |

The result of the request can come back to the attacker as a picture in the exported deck, as a diagnostic, or as nothing at all (a blind request that only changes something on the target). A filter on the text of the address does not solve this, because the same machine has many spellings: `127.1`, `2130706433`, `0x7f.0.0.1`, `::ffff:7f00:1`, and any name that the attacker's DNS server maps to it.

The rule that works is: decide on the address that the connection really uses, and make that connection yourself.

## 2. What the sample does

`HttpResourceResolver` implements `IResourceResolver`. For a request whose resolved URI is `http` or `https` it works through these steps. Any other URI gets `ResourceResolution.UseDefault`, so the resolver sits in a chain next to the others.

| Step | Defense | Default |
|---|---|---|
| 1 | Only `https`. `http` is refused, and so is a redirect from `https` to `http`. | `AllowInsecureHttp = false` |
| 2 | No user name or password in the URI. | always |
| 3 | Only ports 80 and 443. | `AllowedPorts = {80, 443}` |
| 4 | Optional host allow-list: `images.example.com`, `*.assets.example.org`. | empty (any host) |
| 5 | An address written in the URI is classified before anything is sent. | always |
| 6 | **The connect callback:** the name is resolved once, every answer is classified, and the socket connects to a checked address. | always |
| 7 | Redirects are followed by the resolver, at most three times, each hop through steps 1 to 6. | `MaxRedirects = 3` |
| 8 | One time limit for the connection, redirects and body. | `Timeout = 20 s` |
| 9 | A size limit on the body, the smaller of the option and the request's own limit. | `MaxResponseBytes = 32 MiB` |
| 10 | `Content-Type` must be on the allow-list (pictures, audio, video). | see `AllowedMediaTypes` |

### 2.1 Which addresses are allowed

`AddressClassifier.Classify` sorts every IP address into a class, following the IANA special-purpose registries. Only `Public` is allowed by default.

| Class | Ranges |
|---|---|
| `Public` | Global unicast addresses: everything not listed below, and for IPv6 only `2000::/3` |
| `Unspecified` | `0.0.0.0/8`, `::` |
| `Loopback` | `127.0.0.0/8`, `::1` |
| `LinkLocal` | `169.254.0.0/16` (cloud metadata), `fe80::/10` |
| `Private` | `10/8`, `172.16/12`, `192.168/16`, `fc00::/7`, `fec0::/10` |
| `SharedAddressSpace` | `100.64.0.0/10` (carrier-grade NAT) |
| `Multicast` | `224.0.0.0/4`, `ff00::/8` |
| `Broadcast` | `255.255.255.255` |
| `Documentation`, `Benchmarking` | `192.0.2.0/24`, `198.51.100.0/24`, `203.0.113.0/24`, `2001:db8::/32`, `3fff::/20`; `198.18.0.0/15`, `2001:2::/48` |
| `Reserved` | The rest of `240.0.0.0/4`, `192.0.0.0/24`, `192.88.99.0/24`, `2001::/23` (Teredo and other protocol assignments), and every IPv6 address outside `2000::/3` |

Three details matter:

- **Wrapped addresses are classified by the address inside.** `::ffff:10.0.0.1` (IPv4-mapped), `64:ff9b::a00:1` (NAT64) and `2002:a00:1::` (6to4) are all private, because they reach `10.0.0.1`.
- **IPv6 is deny-by-default.** A range that nobody has assigned or that this table does not know is `Reserved`, not `Public`.
- **Odd spellings need no special code.** `Uri` and `IPAddress` turn `127.1`, `0x7f.0.0.1` and `2130706433` into the address they stand for, and the classifier sees that address.

Two options relax the default, and both are meant to be visible in a code review: `AllowLoopback` (for a test against a local server) and `AllowPrivateNetworks` (for resources that live on your intranet; combine it with `AllowedHosts`). Link-local, multicast and the other classes are never allowed.

### 2.2 The connect callback

The check that matters most happens in `SocketsHttpHandler.ConnectCallback`, which the handler calls whenever it needs a new connection. This is the core of `HttpResourceResolver.ConnectAsync`, shortened:

```csharp
IPAddress[] addresses = IPAddress.TryParse(host, out IPAddress? literal)
    ? [literal]
    : await lookup(host, cancellationToken);

foreach (IPAddress address in addresses)
{
    if (!options.Allows(AddressClassifier.Classify(address)))
    {
        throw new BlockedAddressException(/* a short reason, no address */);
    }
}

// Connect to an address that was checked, never to the name.
var socket = new Socket(address.AddressFamily, SocketType.Stream, ProtocolType.Tcp);
await socket.ConnectAsync(new IPEndPoint(address, port), cancellationToken);
return new NetworkStream(socket, ownsSocket: true);
```

- The name is resolved **once**, by the callback. The operating system never resolves it again for the connection, so a DNS server that answers differently the second time (DNS rebinding) has nothing to rebind. A check that resolves the name, classifies the answer, and then calls `HttpClient` with the name would resolve it twice, and that is the bug.
- **Every** address of the answer must be allowed, not only the one that is used. A name that mixes a public and an internal address is refused as a whole.
- The handler puts TLS on top of the stream that the callback returns, with the host name from the URI. Certificates are validated by the platform against the name. The resolver sets no validation callback, so a certificate error is a failure, never an exception to the rule.
- The callback runs for every new connection, so it also covers each redirect hop and every pooled connection that expires (`PooledConnectionLifetime` is two minutes, after which the name is resolved and checked again).

### 2.3 Redirects, credentials, time and size

- **Redirects.** The handler has `AllowAutoRedirect = false`. The resolver reads `301`, `302`, `303`, `307` and `308` itself, resolves a relative `Location` against the current address and starts again at step 1. Each hop is a new request that carries only `Accept` and `User-Agent`; nothing is copied from the previous one. More than `MaxRedirects` redirects give `Denied("too many redirects")`. The resolver follows redirects itself and does not return `ResourceResolution.Redirect`, so the limit holds even when the resolver is used without PowerSharp's resolution service.
- **No credentials.** The handler has no credentials, no cookie container (`UseCookies = false`), no proxy (`UseProxy = false`) and no automatic decompression. The request has no `Authorization`, `Cookie` or `Referer` header, and a URI with a user name or password is refused. A `401` or `403` answer is `Denied`, because the resolver has nothing to send. A proxy is off on purpose: with one, the connect callback would connect to the proxy, and the address check would say nothing about the target. If your network requires a proxy, enforce the allow-list there.
- **Time.** `Timeout` covers everything from the first byte sent to the last byte read, with all redirects, through one linked cancellation token. A request that takes longer is `NotFound("the request timed out")`. `ConnectTimeout` additionally bounds lookup and connect. Cancellation by the caller propagates as `OperationCanceledException`.
- **Size.** A `Content-Length` over the limit is refused before the body is read. A body without a length, or with a wrong one, is counted while it is read and refused when it passes the limit; it is never truncated and passed on. The limit is the smaller of `MaxResponseBytes` and `ResourceRequest.MaxBytes`. The bytes are read completely, inside the time limit, and returned as `ResourceContent.FromBytes`, so no network stream outlives the call.
- **Media types.** The `Content-Type` of the response, without parameters and in lower case, must match `AllowedMediaTypes`, and when the request lists `AcceptedMediaTypes` it must match those too. A request can narrow the list; it cannot widen it. The default list has no `text/html` and no script type.
- **Messages.** A refusal carries a short reason with no address, header or body in it. A transport error becomes `NotFound("the request failed")`; the text of the exception is dropped (FR-DIA-267).

## 3. Use it

Create one resolver for the application, because it owns a connection pool, and dispose it at shutdown. Put it in a chain with `DenyAll` so that every other scheme is denied at the end:

<!-- compile: http-resolver-use -->
```csharp
using HttpResolver;
using PowerSharp.Primitives.Resources;

var http = new HttpResourceResolver(new HttpResolverOptions
{
    AllowedHosts = ["images.example.com", "*.assets.example.org"],
    MaxResponseBytes = 8 * 1024 * 1024,
});

var resolution = new ResourceResolutionOptions
{
    Resolver = ResourceResolvers.Chain(http, ResourceResolvers.DenyAll),
    PerResourceTimeout = TimeSpan.FromSeconds(30),
    MaxRedirects = 3,
};
```

The resolution service of PowerSharp adds its own limits around the resolver (the number of requests per operation, the per-resource timeout, the redirect count of `Redirect` answers, the byte limit while reading, the cache). They are the second line. The checks of the sample do not depend on them, so keep them in the resolver when you change it.

`HttpResourceResolver` answers `Denied` and `NotFound` instead of throwing for every expected failure, and the library reports them as PS0530 and PS0531.

## 4. What the sample does not do

- **It does not make a public server trustworthy.** The picture it returns is still untrusted input for the decoders. Their limits are the subject of chapter 5 and of the image chapters.
- **It does not stop a slow internal attack with a public name.** If you allow private networks, allow-list the hosts.
- **It does not authenticate to anything.** If you need signed or authenticated requests, write that as a second resolver for a fixed host, and keep it out of the general one.
- **It does not retry, cache or throttle.** The caching is the resolution service's. Per-host rate limits are yours.
- **It does not use a proxy.** See section 2.3 for why.

## 5. Tests

The tests are in `samples/Resources/HttpResolver.Tests` and run in the project `tests/PowerSharp.Samples.Tests`. The tests do not touch the network:

- `AddressClassifierTests` checks the edges of every range, the wrapped IPv6 forms, and sweeps against a second implementation that works from a table of blocks: every /16 block of IPv4 at the edges of the /24 blocks of the table, every /24 block below the first bytes that hold a special range, the first 16 bits of IPv6 with three fill patterns, and the next 16 bits below the IPv6 prefixes that have structure.
- `HttpResolverTests` runs the checks that come before and after the connection against a fake `HttpMessageHandler`: schemes, ports, host allow-list, address literals, headers, status codes, content types, size limits, redirects, timeout and cancellation.
- The same file tests the connect callback with a server on the loopback interface and a fake name lookup. The tests that need a connection set `AllowLoopback` themselves. They show that a name that resolves to a refused address is never connected to (the server counts zero connections), that a mixed answer is refused as a whole, that a redirect to a metadata address or to a name that resolves to one is refused, and that an allowed connection goes to the checked address after exactly one lookup.

`tests/PowerSharp.Architecture.Tests/NoHttpClientTests.cs` guards the other half of FR-DIA-266: no compiled library, source file or package of `src/` refers to an HTTP client. The sample is outside `src/` for that reason, and the test also checks that the sample is the place where `HttpClient` is used.

Run the sample with `dotnet run --project samples/Resources/HttpResolver`. It sends no request: it classifies a few addresses and shows how the resolver answers targets that it refuses from the URI alone. These are lines of its transcript (`HttpResolver.expected.txt`, which CI compares with the output):

<!-- output: http-resolver-sample -->
```text
http://images.example.com/logo.png -> denied: only https is allowed
https://127.0.0.1/logo.png -> denied: the host is a loopback address
https://169.254.169.254/latest/meta-data/ -> denied: the host is a link-local address
https://2130706433/logo.png -> denied: the host is a loopback address
```
