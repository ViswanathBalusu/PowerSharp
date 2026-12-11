// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Text;

namespace PowerSharp.Samples.Tests.Http;

/// <summary>
/// A handler that answers from a function and records every request (T05.04.07). It stands in for the network, so a test of the checks that run
/// before and after the connection never opens a socket.
/// </summary>
internal sealed class FakeHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> respond) : HttpMessageHandler
{
    private readonly ConcurrentQueue<SeenRequest> _seen = new();

    /// <summary>What reached the handler, in order.</summary>
    public IReadOnlyList<SeenRequest> Seen => [.. _seen];

    /// <summary>Creates a handler that answers every request with the same answer.</summary>
    public static FakeHandler Returning(Func<HttpResponseMessage> response)
    {
        return new FakeHandler((_, _) => Task.FromResult(response()));
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        _seen.Enqueue(new SeenRequest(request.RequestUri!, request.Method, string.Join('\n', request.Headers.Select(static header => $"{header.Key}: {string.Join(",", header.Value)}"))));
        return await respond(request, cancellationToken).ConfigureAwait(false);
    }
}

/// <summary>One request that reached a <see cref="FakeHandler"/>.</summary>
internal sealed record SeenRequest(Uri Uri, HttpMethod Method, string Headers);

/// <summary>A response body whose length is not known in advance, so that it reaches the resolver without a <c>Content-Length</c>.</summary>
internal sealed class UnknownLengthContent : HttpContent
{
    private readonly byte[] _bytes;

    public UnknownLengthContent(byte[] bytes, string mediaType)
    {
        _bytes = bytes;
        Headers.ContentType = new MediaTypeHeaderValue(mediaType);
    }

    protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context)
    {
        return stream.WriteAsync(_bytes, 0, _bytes.Length);
    }

    protected override bool TryComputeLength(out long length)
    {
        length = 0;
        return false;
    }
}

/// <summary>
/// A tiny HTTP/1.1 server on the loopback interface, for the tests that must go through a real socket and the connect callback of the resolver.
/// It never listens on another interface and answers each connection once (<c>Connection: close</c>).
/// </summary>
internal sealed class LoopbackServer : IDisposable
{
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource _stop = new();
    private readonly Func<string, byte[]?> _respond;
    private readonly ConcurrentQueue<string> _requests = new();
    private readonly ConcurrentBag<TcpClient> _clients = [];
    private readonly Task _accepting;
    private int _connections;

    /// <summary>Starts the server. <paramref name="respond"/> receives the request head and returns the full response, or <see langword="null"/> to never answer.</summary>
    public LoopbackServer(Func<string, byte[]?> respond)
    {
        _respond = respond;
        _listener.Start();
        _accepting = Task.Run(AcceptAsync);
    }

    /// <summary>Gets the port that the server listens on.</summary>
    public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

    /// <summary>Gets the number of connections that the server accepted.</summary>
    public int Connections => Volatile.Read(ref _connections);

    /// <summary>Gets the request heads that the server received, in order of arrival.</summary>
    public IReadOnlyList<string> Requests => [.. _requests];

    /// <summary>Builds a response with a body.</summary>
    public static byte[] Response(int status, string? contentType, byte[] body, params string[] headers)
    {
        var head = new StringBuilder();
        head.Append("HTTP/1.1 ").Append(status).Append(" Status\r\n");
        if (contentType is not null)
        {
            head.Append("Content-Type: ").Append(contentType).Append("\r\n");
        }

        foreach (string header in headers)
        {
            head.Append(header).Append("\r\n");
        }

        head.Append("Content-Length: ").Append(body.Length).Append("\r\nConnection: close\r\n\r\n");
        return [.. Encoding.ASCII.GetBytes(head.ToString()), .. body];
    }

    /// <summary>Builds a redirect.</summary>
    public static byte[] Redirect(string location)
    {
        return Response(302, null, [], "Location: " + location);
    }

    public void Dispose()
    {
        _stop.Cancel();
        _listener.Stop();
        foreach (TcpClient client in _clients)
        {
            client.Dispose();
        }

        try
        {
            _accepting.Wait(TimeSpan.FromSeconds(2));
        }
        catch (AggregateException)
        {
            // The loop ends with an exception when the listener stops; that is the way it is stopped.
        }

        _stop.Dispose();
    }

    private async Task AcceptAsync()
    {
        while (!_stop.IsCancellationRequested)
        {
            TcpClient client;
            try
            {
                client = await _listener.AcceptTcpClientAsync(_stop.Token).ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is OperationCanceledException or ObjectDisposedException or SocketException)
            {
                return;
            }

            Interlocked.Increment(ref _connections);
            _clients.Add(client);
            _ = Task.Run(() => ServeAsync(client));
        }
    }

    private async Task ServeAsync(TcpClient client)
    {
        try
        {
            NetworkStream stream = client.GetStream();
            var head = new StringBuilder();
            byte[] buffer = new byte[2048];
            while (!head.ToString().Contains("\r\n\r\n", StringComparison.Ordinal))
            {
                int read = await stream.ReadAsync(buffer, _stop.Token).ConfigureAwait(false);
                if (read == 0)
                {
                    return;
                }

                head.Append(Encoding.ASCII.GetString(buffer, 0, read));
            }

            _requests.Enqueue(head.ToString());
            byte[]? response = _respond(head.ToString());
            if (response is null)
            {
                await Task.Delay(Timeout.Infinite, _stop.Token).ConfigureAwait(false); // never answer: the client has to give up
                return;
            }

            await stream.WriteAsync(response, _stop.Token).ConfigureAwait(false);
            await stream.FlushAsync(_stop.Token).ConfigureAwait(false);
            client.Client.Shutdown(SocketShutdown.Send);
            await Task.Delay(100, _stop.Token).ConfigureAwait(false); // let the client read before the socket closes
        }
        catch (Exception exception) when (exception is OperationCanceledException or IOException or ObjectDisposedException or SocketException)
        {
            // The client left or the server stopped.
        }
    }
}
