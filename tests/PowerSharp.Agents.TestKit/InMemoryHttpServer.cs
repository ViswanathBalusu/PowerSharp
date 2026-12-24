// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Pipelines;
using System.Net;
using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Http.Features.Authentication;
using Microsoft.Extensions.DependencyInjection;

namespace PowerSharp.Agents.TestKit;

/// <summary>
/// Runs the pipeline of an ASP.NET Core application without a socket: a request goes from an <see cref="HttpClient"/> to the endpoints and back in memory. An answer can be read
/// while the endpoint still writes it, and the endpoint waits when nobody reads, as it does behind a real server.
/// </summary>
public sealed class InMemoryHttpServer : IAsyncDisposable
{
    /// <summary>The user of a request, as the authentication of an application would set it. A request without it is anonymous.</summary>
    public static readonly HttpRequestOptionsKey<ClaimsPrincipal> User = new("PowerSharp.User");

    private readonly WebApplication _application;

    private InMemoryHttpServer(WebApplication application, MemoryServer server)
    {
        _application = application;
        Client = new HttpClient(new Handler(server)) { BaseAddress = new Uri("http://localhost"), Timeout = TimeSpan.FromSeconds(60) };
    }

    /// <summary>Gets a client of the server.</summary>
    public HttpClient Client { get; }

    /// <summary>Gets the application.</summary>
    public WebApplication Application => _application;

    /// <summary>Gets the services of the application.</summary>
    public IServiceProvider Services => _application.Services;

    /// <summary>Starts an application that reads no settings and has no log.</summary>
    /// <param name="configure">Adds the middleware and the endpoints.</param>
    /// <param name="services">Adds services, or <see langword="null"/>. Routing is there.</param>
    /// <param name="bufferSize">How many bytes of an answer the server holds for a client that does not read, before the endpoint has to wait.</param>
    /// <returns>The running server.</returns>
    public static async Task<InMemoryHttpServer> StartAsync(Action<WebApplication> configure, Action<IServiceCollection>? services = null, int bufferSize = 1024 * 1024)
    {
        ArgumentNullException.ThrowIfNull(configure);
        WebApplicationBuilder builder = WebApplication.CreateEmptyBuilder(new WebApplicationOptions());
        var server = new MemoryServer(bufferSize);
        _ = builder.Services.AddSingleton<IServer>(server);
        _ = builder.Services.AddRoutingCore();
        services?.Invoke(builder.Services);
        WebApplication application = builder.Build();
        configure(application);
        await application.StartAsync();
        return new InMemoryHttpServer(application, server);
    }

    /// <summary>Starts an application that builds itself, such as a whole server.</summary>
    /// <param name="build">Builds the application, and calls what it gets for the services after it has registered its own.</param>
    /// <param name="bufferSize">How many bytes of an answer the server holds for a client that does not read, before the endpoint has to wait.</param>
    /// <returns>The running server.</returns>
    public static async Task<InMemoryHttpServer> StartAsync(Func<Action<IServiceCollection>, WebApplication> build, int bufferSize = 1024 * 1024)
    {
        ArgumentNullException.ThrowIfNull(build);
        var server = new MemoryServer(bufferSize);

        // The server that was registered last is the one that the application takes.
        WebApplication application = build(services => services.AddSingleton<IServer>(server));
        await application.StartAsync();
        return new InMemoryHttpServer(application, server);
    }

    /// <summary>Makes a user that has signed in.</summary>
    /// <param name="id">The value of the name-identifier claim.</param>
    /// <returns>The user.</returns>
    public static ClaimsPrincipal SignedIn(string id)
    {
        return new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, id)], "Test"));
    }

    /// <summary>Sends JSON to an endpoint and reads the whole answer, for a caller that needs no client of its own.</summary>
    /// <param name="path">The path of the endpoint.</param>
    /// <param name="body">The JSON.</param>
    /// <param name="headers">Further headers.</param>
    /// <param name="user">The user that has signed in, or <see langword="null"/>.</param>
    /// <returns>The status and the text of the answer.</returns>
    public async Task<(HttpStatusCode Status, string Text)> PostJsonAsync(string path, string body, IReadOnlyDictionary<string, string> headers, ClaimsPrincipal? user = null)
    {
        ArgumentNullException.ThrowIfNull(headers);
        using var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json") };
        foreach ((string name, string value) in headers)
        {
            request.Headers.Add(name, value);
        }

        if (user is not null)
        {
            request.Options.Set(User, user);
        }

        using HttpResponseMessage response = await Client.SendAsync(request);
        return (response.StatusCode, await response.Content.ReadAsStringAsync());
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        await _application.DisposeAsync();
    }

    /// <summary>Takes the application instead of opening a port.</summary>
    private sealed class MemoryServer(int bufferSize) : IServer
    {
        private Func<IFeatureCollection, Task>? _process;

        public IFeatureCollection Features { get; } = new FeatureCollection();

        internal int BufferSize => bufferSize;

        public Task StartAsync<TContext>(IHttpApplication<TContext> application, CancellationToken cancellationToken)
            where TContext : notnull
        {
            _process = async features =>
            {
                TContext context = application.CreateContext(features);
                Exception? failure = null;
                try
                {
                    await application.ProcessRequestAsync(context);
                }
                catch (Exception exception)
                {
                    failure = exception;
                    throw;
                }
                finally
                {
                    application.DisposeContext(context, failure);
                }
            };
            return Task.CompletedTask;
        }

        public Task StopAsync(CancellationToken cancellationToken)
        {
            return Task.CompletedTask;
        }

        public void Dispose()
        {
        }

        internal Task ProcessAsync(IFeatureCollection features)
        {
            return _process!(features);
        }
    }

    private sealed class Handler(MemoryServer server) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var exchange = new Exchange(server.BufferSize);
            var features = new FeatureCollection();
            Uri address = request.RequestUri!;

            // As a real client does it: a name in the headers takes the place of the one in the address.
            var headers = new HeaderDictionary { ["Host"] = request.Headers.Host ?? address.Authority };

            // The content knows its length only when it is asked.
            _ = request.Content?.Headers.ContentLength;
            foreach ((string name, IEnumerable<string> values) in request.Headers.Concat(request.Content?.Headers ?? Enumerable.Empty<KeyValuePair<string, IEnumerable<string>>>()))
            {
                if (name != "Host")
                {
                    headers.Append(name, values.ToArray());
                }
            }

            features.Set<IHttpRequestFeature>(new HttpRequestFeature
            {
                Protocol = "HTTP/1.1",
                Method = request.Method.Method,
                Scheme = address.Scheme,
                Path = Uri.UnescapeDataString(address.AbsolutePath),
                QueryString = address.Query,
                Headers = headers,
                Body = request.Content is null ? Stream.Null : await request.Content.ReadAsStreamAsync(cancellationToken),
            });
            features.Set<IHttpResponseFeature>(exchange);
            features.Set<IHttpResponseBodyFeature>(new StreamResponseBodyFeature(exchange.Output));
            features.Set<IHttpRequestLifetimeFeature>(exchange);
            if (request.Options.TryGetValue(User, out ClaimsPrincipal? user))
            {
                features.Set<IHttpAuthenticationFeature>(new HttpAuthenticationFeature { User = user });
            }

            // The endpoint works on while the client reads the first part of the answer.
            _ = Task.Run(() => RunAsync(exchange, features), CancellationToken.None);
            using CancellationTokenRegistration gone = cancellationToken.Register(exchange.Abort);
            try
            {
                await exchange.Started.WaitAsync(cancellationToken);
            }
            catch (OperationCanceledException)
            {
                // The wait can end before the registration is called, and its end takes the registration away.
                exchange.Abort();
                throw;
            }

            var response = new HttpResponseMessage((HttpStatusCode)exchange.StatusCode)
            {
                RequestMessage = request,
                ReasonPhrase = exchange.ReasonPhrase,
                Content = new StreamContent(exchange.Input),
            };
            foreach ((string name, Microsoft.Extensions.Primitives.StringValues values) in exchange.Headers)
            {
                if (!response.Headers.TryAddWithoutValidation(name, (IEnumerable<string?>)values))
                {
                    _ = response.Content.Headers.TryAddWithoutValidation(name, (IEnumerable<string?>)values);
                }
            }

            return response;
        }

        private async Task RunAsync(Exchange exchange, FeatureCollection features)
        {
            using (exchange)
            {
                try
                {
                    await server.ProcessAsync(features);
                    await exchange.CompleteAsync();
                }
                catch (Exception exception)
                {
                    exchange.Fail(exception);
                }
            }
        }
    }

    /// <summary>One request and its answer, as a server sees them.</summary>
    private sealed class Exchange : IHttpResponseFeature, IHttpRequestLifetimeFeature, IDisposable
    {
        private readonly Pipe _pipe;
        private readonly CancellationTokenSource _aborted = new();
        private readonly TaskCompletionSource _started = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly Stack<(Func<object, Task> Callback, object State)> _onStarting = new();
        private readonly Stack<(Func<object, Task> Callback, object State)> _onCompleted = new();
        private readonly Lock _lock = new();
        private bool _isOver;

        internal Exchange(int bufferSize)
        {
            _pipe = new Pipe(new PipeOptions(pauseWriterThreshold: bufferSize, resumeWriterThreshold: Math.Max(1, bufferSize / 2), useSynchronizationContext: false));
            RequestAborted = _aborted.Token;
            Output = new OutputStream(this);
            Input = new InputStream(this);
        }

        public int StatusCode { get; set; } = StatusCodes.Status200OK;

        public string? ReasonPhrase { get; set; }

        public IHeaderDictionary Headers { get; set; } = new HeaderDictionary();

        public Stream Body { get; set; } = Stream.Null;

        public bool HasStarted { get; private set; }

        public CancellationToken RequestAborted { get; set; }

        /// <summary>Gets what ends when the status and the headers are sent.</summary>
        internal Task Started => _started.Task;

        internal Stream Output { get; }

        internal Stream Input { get; }

        public void OnStarting(Func<object, Task> callback, object state)
        {
            _onStarting.Push((callback, state));
        }

        public void OnCompleted(Func<object, Task> callback, object state)
        {
            _onCompleted.Push((callback, state));
        }

        public void Abort()
        {
            lock (_lock)
            {
                if (!_isOver)
                {
                    _ = _aborted.CancelAsync();
                    _pipe.Reader.CancelPendingRead();
                    _ = _started.TrySetCanceled();
                }
            }
        }

        /// <summary>Ends the exchange: nobody can break it off any more.</summary>
        public void Dispose()
        {
            lock (_lock)
            {
                _isOver = true;
                _aborted.Dispose();
            }
        }

        internal async Task CompleteAsync()
        {
            await StartAsync();
            await _pipe.Writer.CompleteAsync();
            while (_onCompleted.TryPop(out (Func<object, Task> Callback, object State) item))
            {
                await item.Callback(item.State);
            }
        }

        internal void Fail(Exception exception)
        {
            // A server answers with 500 as long as it can.
            if (!HasStarted)
            {
                HasStarted = true;
                StatusCode = StatusCodes.Status500InternalServerError;
                Headers = new HeaderDictionary();
                _pipe.Writer.Complete();
            }
            else
            {
                _pipe.Writer.Complete(new IOException("The server has broken off.", exception));
            }

            _ = _started.TrySetResult();
        }

        private async Task StartAsync()
        {
            if (HasStarted)
            {
                return;
            }

            while (_onStarting.TryPop(out (Func<object, Task> Callback, object State) item))
            {
                await item.Callback(item.State);
            }

            HasStarted = true;
            _ = _started.TrySetResult();
        }

        private sealed class OutputStream(Exchange owner) : TestStream
        {
            public override bool CanWrite => true;

            public override async Task FlushAsync(CancellationToken cancellationToken)
            {
                await owner.StartAsync();
                _ = await owner._pipe.Writer.FlushAsync(cancellationToken);
            }

            public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
            {
                await owner.StartAsync();
                _ = await owner._pipe.Writer.WriteAsync(buffer, cancellationToken);
            }

            public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
            {
                return WriteAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();
            }
        }

        private sealed class InputStream(Exchange owner) : TestStream
        {
            private readonly Stream _inner = owner._pipe.Reader.AsStream();

            public override bool CanRead => true;

            public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
            {
                return _inner.ReadAsync(buffer, cancellationToken);
            }

            public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
            {
                return _inner.ReadAsync(buffer, offset, count, cancellationToken);
            }

            public override int Read(byte[] buffer, int offset, int count)
            {
                return _inner.ReadAsync(buffer, offset, count).GetAwaiter().GetResult();
            }

            // A client that closes the answer closes the connection.
            protected override void Dispose(bool disposing)
            {
                if (disposing)
                {
                    owner.Abort();
                }

                base.Dispose(disposing);
            }
        }

        private abstract class TestStream : Stream
        {
            public override bool CanRead => false;

            public override bool CanWrite => false;

            public override bool CanSeek => false;

            public override long Length => throw new NotSupportedException();

            public override long Position
            {
                get => throw new NotSupportedException();
                set => throw new NotSupportedException();
            }

            // ASP.NET Core forbids endpoints to block, and so does this.
            public override void Flush()
            {
                throw new NotSupportedException();
            }

            public override int Read(byte[] buffer, int offset, int count)
            {
                throw new NotSupportedException();
            }

            public override long Seek(long offset, SeekOrigin origin)
            {
                throw new NotSupportedException();
            }

            public override void SetLength(long value)
            {
                throw new NotSupportedException();
            }

            public override void Write(byte[] buffer, int offset, int count)
            {
                throw new NotSupportedException();
            }
        }
    }
}
