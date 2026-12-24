// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Concurrent;
using System.Diagnostics.Tracing;
using System.Globalization;
using System.Net;

namespace PowerSharp.Agents.TestKit;

/// <summary>
/// Notes every connection and every name resolution of the process that goes to another machine (TR-AGT-001, NFR-AGT-010). It listens to the events of the runtime itself,
/// so nothing that uses its sockets gets past it.
/// </summary>
/// <remarks>
/// A test project keeps one for its whole run and calls <see cref="Verify"/> after each test. Tests run at the same time, so the test that fails need not be the one that
/// reached out; the message has the address.
/// </remarks>
public sealed class NetworkGuard : EventListener
{
    private const string Sockets = "System.Net.Sockets";
    private const string Names = "System.Net.NameResolution";

    private readonly ConcurrentQueue<string> _violations = new();
    private int _seen;

    /// <summary>Gets how many connections and name resolutions the guard saw, allowed or not.</summary>
    public int Seen => Volatile.Read(ref _seen);

    /// <summary>Gets the addresses and names of other machines.</summary>
    public IReadOnlyCollection<string> Violations => _violations;

    /// <summary>Fails when something has reached out to another machine since the last call.</summary>
    /// <exception cref="AssertFailedException">Something has.</exception>
    public void Verify()
    {
        var found = new List<string>();
        while (_violations.TryDequeue(out string? violation))
        {
            found.Add(violation);
        }

        if (found.Count > 0)
        {
            throw new AssertFailedException("A test has used the network: " + string.Join(", ", found) + ".");
        }
    }

    /// <summary>Tells whether an address of a socket, as the runtime writes it, or a name is this machine.</summary>
    /// <param name="address">For example <c>InterNetwork:16:{31,144,127,0,0,1,0,0,0,0,0,0,0,0}</c>, <c>127.0.0.1</c> or <c>localhost</c>.</param>
    /// <returns>Whether it is the loopback address, or a socket within the machine.</returns>
    public static bool IsLoopback(string address)
    {
        ArgumentNullException.ThrowIfNull(address);
        string[] parts = address.Split(':', 3);
        if (parts.Length == 3 && parts[2].StartsWith('{') && parts[2].EndsWith('}'))
        {
            byte[] bytes = [.. parts[2][1..^1].Split(',').Select(static value => byte.Parse(value, CultureInfo.InvariantCulture))];

            // Two bytes of the port come first, and four of the flow before an address of version 6.
            return parts[0] switch
            {
                "Unix" => true,
                "InterNetwork" => bytes.Length >= 6 && IPAddress.IsLoopback(new IPAddress(bytes.AsSpan(2, 4))),
                "InterNetworkV6" => bytes.Length >= 22 && IsLoopback(new IPAddress(bytes.AsSpan(6, 16))),
                _ => false,
            };
        }

        return address.Length == 0 || (IPAddress.TryParse(address, out IPAddress? parsed)
            ? IsLoopback(parsed)
            : string.Equals(address, "localhost", StringComparison.OrdinalIgnoreCase) || address.EndsWith(".localhost", StringComparison.OrdinalIgnoreCase));
    }

    /// <inheritdoc/>
    protected override void OnEventSourceCreated(EventSource eventSource)
    {
        ArgumentNullException.ThrowIfNull(eventSource);
        if (eventSource.Name is Sockets or Names)
        {
            EnableEvents(eventSource, EventLevel.Informational);
        }
    }

    /// <inheritdoc/>
    protected override void OnEventWritten(EventWrittenEventArgs eventData)
    {
        ArgumentNullException.ThrowIfNull(eventData);
        if (eventData.EventName is "ConnectStart" or "ResolutionStart" && eventData.Payload is [string address, ..])
        {
            Note(address);
        }
    }

    /// <summary>Takes an address that something is about to use.</summary>
    /// <param name="address">The address.</param>
    internal void Note(string address)
    {
        _ = Interlocked.Increment(ref _seen);
        if (!IsLoopback(address))
        {
            _violations.Enqueue(address);
        }
    }

    private static bool IsLoopback(IPAddress address)
    {
        return IPAddress.IsLoopback(address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address);
    }
}
