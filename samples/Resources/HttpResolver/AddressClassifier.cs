// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Net;
using System.Net.Sockets;

namespace HttpResolver;

/// <summary>What kind of destination an IP address is, for the decision whether a resolver may connect to it.</summary>
public enum AddressClass
{
    /// <summary>A globally routable unicast address: the only kind that is allowed without an explicit option.</summary>
    Public,

    /// <summary>The unspecified address (<c>0.0.0.0/8</c>, <c>::</c>), which many stacks treat as "this host".</summary>
    Unspecified,

    /// <summary>The loopback range (<c>127.0.0.0/8</c>, <c>::1</c>): the machine that runs the resolver.</summary>
    Loopback,

    /// <summary>The link-local range (<c>169.254.0.0/16</c>, <c>fe80::/10</c>), which holds cloud metadata services such as <c>169.254.169.254</c>.</summary>
    LinkLocal,

    /// <summary>A private network: RFC 1918 (<c>10/8</c>, <c>172.16/12</c>, <c>192.168/16</c>), the IPv6 unique-local range <c>fc00::/7</c> and the deprecated site-local <c>fec0::/10</c>.</summary>
    Private,

    /// <summary>The carrier-grade NAT range <c>100.64.0.0/10</c> (RFC 6598), which ISPs and some clouds use inside their networks.</summary>
    SharedAddressSpace,

    /// <summary>A multicast address (<c>224.0.0.0/4</c>, <c>ff00::/8</c>).</summary>
    Multicast,

    /// <summary>The limited broadcast address <c>255.255.255.255</c>.</summary>
    Broadcast,

    /// <summary>A documentation range (<c>192.0.2.0/24</c>, <c>198.51.100.0/24</c>, <c>203.0.113.0/24</c>, <c>2001:db8::/32</c>, <c>3fff::/20</c>).</summary>
    Documentation,

    /// <summary>A benchmarking range (<c>198.18.0.0/15</c>, <c>2001:2::/48</c>).</summary>
    Benchmarking,

    /// <summary>
    /// Any other address that is not a global unicast address: the rest of <c>240.0.0.0/4</c>, IETF protocol assignments,
    /// deprecated transition ranges, IPv6 outside <c>2000::/3</c>, and an address family other than IPv4 and IPv6.
    /// </summary>
    Reserved,
}

/// <summary>
/// Classifies IP addresses against the IANA special-purpose address registries (RFC 6890, RFC 6598, RFC 5737, RFC 3068, RFC 2544,
/// RFC 4291, RFC 4193, RFC 3849, RFC 9637) so that a resolver can refuse destinations that must not be reachable from a server-side
/// fetch: the server's own machine, its networks and cloud metadata services.
/// </summary>
/// <remarks>
/// <para>
/// Addresses that wrap an IPv4 address are classified by the address inside, so an attacker cannot reach <c>10.0.0.1</c> by writing it as
/// <c>::ffff:10.0.0.1</c> (IPv4-mapped), <c>64:ff9b::a00:1</c> (NAT64) or <c>2002:a00:1::</c> (6to4). IPv6 is deny-by-default: only
/// <c>2000::/3</c> outside the special ranges is <see cref="AddressClass.Public"/>, so an unassigned or future range is refused until it
/// is added here on purpose. The class is pure and thread-safe; it performs no DNS lookup.
/// </para>
/// </remarks>
public static class AddressClassifier
{
    private const int IPv4Length = 4;
    private const int IPv6Length = 16;

    /// <summary>Classifies an address.</summary>
    /// <param name="address">The address; an IPv6 scope ID is ignored.</param>
    /// <returns>The class of the address; <see cref="AddressClass.Public"/> only for a global unicast address.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="address"/> is <see langword="null"/>.</exception>
    public static AddressClass Classify(IPAddress address)
    {
        ArgumentNullException.ThrowIfNull(address);

        Span<byte> bytes = stackalloc byte[IPv6Length];
        if (address.AddressFamily == AddressFamily.InterNetwork && address.TryWriteBytes(bytes, out int written) && written == IPv4Length)
        {
            return ClassifyV4(bytes[..IPv4Length]);
        }

        if (address.AddressFamily == AddressFamily.InterNetworkV6 && address.TryWriteBytes(bytes, out written) && written == IPv6Length)
        {
            return ClassifyV6(bytes);
        }

        return AddressClass.Reserved;
    }

    private static AddressClass ClassifyV4(ReadOnlySpan<byte> a)
    {
        byte first = a[0];
        byte second = a[1];
        byte third = a[2];

        if (first == 0)
        {
            return AddressClass.Unspecified; // 0.0.0.0/8, "this network" (RFC 1122)
        }

        if (first == 10)
        {
            return AddressClass.Private; // 10.0.0.0/8
        }

        if (first == 100 && (second & 0xC0) == 64)
        {
            return AddressClass.SharedAddressSpace; // 100.64.0.0/10
        }

        if (first == 127)
        {
            return AddressClass.Loopback; // 127.0.0.0/8
        }

        if (first == 169 && second == 254)
        {
            return AddressClass.LinkLocal; // 169.254.0.0/16
        }

        if (first == 172 && (second & 0xF0) == 16)
        {
            return AddressClass.Private; // 172.16.0.0/12
        }

        if (first == 192)
        {
            return second switch
            {
                0 when third == 0 => AddressClass.Reserved, // 192.0.0.0/24, IETF protocol assignments (DS-Lite, NAT64 discovery, ...)
                0 when third == 2 => AddressClass.Documentation, // 192.0.2.0/24, TEST-NET-1
                88 when third == 99 => AddressClass.Reserved, // 192.88.99.0/24, deprecated 6to4 relay anycast
                168 => AddressClass.Private, // 192.168.0.0/16
                _ => AddressClass.Public,
            };
        }

        if (first == 198)
        {
            if ((second & 0xFE) == 18)
            {
                return AddressClass.Benchmarking; // 198.18.0.0/15
            }

            return second == 51 && third == 100 ? AddressClass.Documentation : AddressClass.Public; // 198.51.100.0/24, TEST-NET-2
        }

        if (first == 203 && second == 0 && third == 113)
        {
            return AddressClass.Documentation; // 203.0.113.0/24, TEST-NET-3
        }

        if (first is >= 224 and <= 239)
        {
            return AddressClass.Multicast; // 224.0.0.0/4
        }

        if (first >= 240)
        {
            return first == 255 && second == 255 && third == 255 && a[3] == 255 ? AddressClass.Broadcast : AddressClass.Reserved; // 240.0.0.0/4, with 255.255.255.255 inside it
        }

        return AddressClass.Public;
    }

    private static AddressClass ClassifyV6(ReadOnlySpan<byte> a)
    {
        // The wrapped forms first: they are decided by the IPv4 address inside.
        if (a[..10].IndexOfAnyExcept((byte)0) < 0 && a[10] == 0xFF && a[11] == 0xFF)
        {
            return ClassifyV4(a[12..]); // ::ffff:0:0/96, IPv4-mapped
        }

        if (a[0] == 0x00 && a[1] == 0x64 && a[2] == 0xFF && a[3] == 0x9B && a[4..12].IndexOfAnyExcept((byte)0) < 0)
        {
            return ClassifyV4(a[12..]); // 64:ff9b::/96, NAT64 (RFC 6052)
        }

        if (a.IndexOfAnyExcept((byte)0) < 0)
        {
            return AddressClass.Unspecified; // ::
        }

        if (a[..15].IndexOfAnyExcept((byte)0) < 0 && a[15] == 1)
        {
            return AddressClass.Loopback; // ::1
        }

        byte first = a[0];
        byte second = a[1];

        if ((first & 0xE0) != 0x20)
        {
            // Outside 2000::/3 nothing is global unicast: name the ranges that have a class, refuse the rest.
            if (first == 0xFF)
            {
                return AddressClass.Multicast; // ff00::/8
            }

            if (first == 0xFE)
            {
                return (second & 0xC0) switch
                {
                    0x80 => AddressClass.LinkLocal, // fe80::/10
                    0xC0 => AddressClass.Private, // fec0::/10, deprecated site-local
                    _ => AddressClass.Reserved,
                };
            }

            return (first & 0xFE) == 0xFC ? AddressClass.Private : AddressClass.Reserved; // fc00::/7 unique local; everything else reserved
        }

        if (first == 0x20 && second == 0x02)
        {
            return ClassifyV4(a[2..6]); // 2002::/16, 6to4: the IPv4 address is in bits 16 to 47
        }

        if (first == 0x20 && second == 0x01)
        {
            if (a[2] == 0x0D && a[3] == 0xB8)
            {
                return AddressClass.Documentation; // 2001:db8::/32
            }

            if (a[2] == 0x00 && a[3] == 0x02 && a[4] == 0x00 && a[5] == 0x00)
            {
                return AddressClass.Benchmarking; // 2001:2::/48
            }

            if ((a[2] & 0xFE) == 0x00)
            {
                return AddressClass.Reserved; // 2001::/23, IETF protocol assignments: Teredo, ORCHID, SRv6 and others
            }
        }

        if (first == 0x3F && second == 0xFF && (a[2] & 0xF0) == 0x00)
        {
            return AddressClass.Documentation; // 3fff::/20 (RFC 9637)
        }

        return AddressClass.Public;
    }
}
