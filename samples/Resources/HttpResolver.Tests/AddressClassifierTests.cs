// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Net;
using HttpResolver;
using PowerSharp.Testing;

namespace PowerSharp.Samples.Tests.Http;

/// <summary>
/// Tests of the IP address classifier of the HTTP resolver sample (T05.04.07, FR-DIA-266): the boundaries of every special-purpose range, the
/// IPv6 forms that wrap an IPv4 address, and a sweep of both address spaces against a second, table-driven implementation.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class AddressClassifierTests
{
    private static AddressClass Classify(string address)
    {
        return AddressClassifier.Classify(IPAddress.Parse(address));
    }

    [TestMethod]
    [Requirement("FR-DIA-266")]
    public void Classify_Null_Throws()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => AddressClassifier.Classify(null!));
    }

    // ------------------------------------------------------------------ IPv4

    [TestMethod]
    [Requirement("FR-DIA-266")]
    [DataRow("0.0.0.0", AddressClass.Unspecified)]
    [DataRow("0.0.0.1", AddressClass.Unspecified)]
    [DataRow("0.255.255.255", AddressClass.Unspecified)]
    [DataRow("1.0.0.0", AddressClass.Public)]
    [DataRow("9.255.255.255", AddressClass.Public)]
    [DataRow("10.0.0.0", AddressClass.Private)]
    [DataRow("10.1.2.3", AddressClass.Private)]
    [DataRow("10.255.255.255", AddressClass.Private)]
    [DataRow("11.0.0.0", AddressClass.Public)]
    [DataRow("100.63.255.255", AddressClass.Public)]
    [DataRow("100.64.0.0", AddressClass.SharedAddressSpace)]
    [DataRow("100.100.100.200", AddressClass.SharedAddressSpace)]
    [DataRow("100.127.255.255", AddressClass.SharedAddressSpace)]
    [DataRow("100.128.0.0", AddressClass.Public)]
    [DataRow("126.255.255.255", AddressClass.Public)]
    [DataRow("127.0.0.0", AddressClass.Loopback)]
    [DataRow("127.0.0.1", AddressClass.Loopback)]
    [DataRow("127.255.255.255", AddressClass.Loopback)]
    [DataRow("128.0.0.0", AddressClass.Public)]
    [DataRow("169.253.255.255", AddressClass.Public)]
    [DataRow("169.254.0.0", AddressClass.LinkLocal)]
    [DataRow("169.254.169.254", AddressClass.LinkLocal)]
    [DataRow("169.254.255.255", AddressClass.LinkLocal)]
    [DataRow("169.255.0.0", AddressClass.Public)]
    [DataRow("172.15.255.255", AddressClass.Public)]
    [DataRow("172.16.0.0", AddressClass.Private)]
    [DataRow("172.31.255.255", AddressClass.Private)]
    [DataRow("172.32.0.0", AddressClass.Public)]
    [DataRow("191.255.255.255", AddressClass.Public)]
    [DataRow("192.0.0.0", AddressClass.Reserved)]
    [DataRow("192.0.0.255", AddressClass.Reserved)]
    [DataRow("192.0.1.0", AddressClass.Public)]
    [DataRow("192.0.2.0", AddressClass.Documentation)]
    [DataRow("192.0.2.255", AddressClass.Documentation)]
    [DataRow("192.0.3.0", AddressClass.Public)]
    [DataRow("192.88.98.255", AddressClass.Public)]
    [DataRow("192.88.99.0", AddressClass.Reserved)]
    [DataRow("192.88.99.255", AddressClass.Reserved)]
    [DataRow("192.88.100.0", AddressClass.Public)]
    [DataRow("192.167.255.255", AddressClass.Public)]
    [DataRow("192.168.0.0", AddressClass.Private)]
    [DataRow("192.168.255.255", AddressClass.Private)]
    [DataRow("192.169.0.0", AddressClass.Public)]
    [DataRow("198.17.255.255", AddressClass.Public)]
    [DataRow("198.18.0.0", AddressClass.Benchmarking)]
    [DataRow("198.19.255.255", AddressClass.Benchmarking)]
    [DataRow("198.20.0.0", AddressClass.Public)]
    [DataRow("198.51.99.255", AddressClass.Public)]
    [DataRow("198.51.100.0", AddressClass.Documentation)]
    [DataRow("198.51.100.255", AddressClass.Documentation)]
    [DataRow("198.51.101.0", AddressClass.Public)]
    [DataRow("203.0.112.255", AddressClass.Public)]
    [DataRow("203.0.113.0", AddressClass.Documentation)]
    [DataRow("203.0.113.255", AddressClass.Documentation)]
    [DataRow("203.0.114.0", AddressClass.Public)]
    [DataRow("223.255.255.255", AddressClass.Public)]
    [DataRow("224.0.0.0", AddressClass.Multicast)]
    [DataRow("224.0.0.251", AddressClass.Multicast)]
    [DataRow("239.255.255.255", AddressClass.Multicast)]
    [DataRow("240.0.0.0", AddressClass.Reserved)]
    [DataRow("255.255.255.254", AddressClass.Reserved)]
    [DataRow("255.255.255.255", AddressClass.Broadcast)]
    [DataRow("1.1.1.1", AddressClass.Public)]
    [DataRow("8.8.8.8", AddressClass.Public)]
    [DataRow("93.184.216.34", AddressClass.Public)]
    public void Classify_IPv4_FollowsTheSpecialPurposeRegistry(string address, AddressClass expected)
    {
        Assert.AreEqual(expected, Classify(address));
    }

    [TestMethod]
    [Requirement("FR-DIA-266")]
    [DataRow("2130706433", AddressClass.Loopback)] // 127.0.0.1 as one number
    [DataRow("0x7f.1", AddressClass.Loopback)]
    [DataRow("0177.0.0.1", AddressClass.Loopback)] // octal
    [DataRow("127.1", AddressClass.Loopback)]
    [DataRow("0", AddressClass.Unspecified)]
    [DataRow("2852039166", AddressClass.LinkLocal)] // 169.254.169.254 as one number
    [DataRow("0xA9FEA9FE", AddressClass.LinkLocal)]
    [DataRow("167772161", AddressClass.Private)] // 10.0.0.1
    public void Classify_ObfuscatedIPv4Forms_AreClassifiedByTheirValue(string text, AddressClass expected)
    {
        Assert.IsTrue(IPAddress.TryParse(text, out IPAddress? address), "The framework parses the form, so the resolver must classify it.");
        Assert.AreEqual(expected, AddressClassifier.Classify(address));
    }

    // ------------------------------------------------------------------ IPv6

    [TestMethod]
    [Requirement("FR-DIA-266")]
    [DataRow("::", AddressClass.Unspecified)]
    [DataRow("::1", AddressClass.Loopback)]
    [DataRow("::2", AddressClass.Reserved)]
    [DataRow("::7f00:1", AddressClass.Reserved)] // IPv4-compatible, deprecated
    [DataRow("0:0:0:1::", AddressClass.Reserved)]
    [DataRow("100::1", AddressClass.Reserved)] // discard-only
    [DataRow("1000::1", AddressClass.Reserved)]
    [DataRow("1fff:ffff::1", AddressClass.Reserved)]
    [DataRow("2000::", AddressClass.Public)]
    [DataRow("2000::1", AddressClass.Public)]
    [DataRow("2001::1", AddressClass.Reserved)] // Teredo
    [DataRow("2001:1::1", AddressClass.Reserved)]
    [DataRow("2001:2::1", AddressClass.Benchmarking)]
    [DataRow("2001:2:0:1::1", AddressClass.Benchmarking)] // still inside 2001:2::/48
    [DataRow("2001:2:1::1", AddressClass.Reserved)] // 2001:2::/48 ends here, the rest of 2001::/23 is reserved
    [DataRow("2001:20::1", AddressClass.Reserved)] // ORCHIDv2
    [DataRow("2001:1ff:ffff::1", AddressClass.Reserved)]
    [DataRow("2001:200::1", AddressClass.Public)]
    [DataRow("2001:4860:4860::8888", AddressClass.Public)]
    [DataRow("2001:db7:ffff::1", AddressClass.Public)]
    [DataRow("2001:db8::", AddressClass.Documentation)]
    [DataRow("2001:db8:ffff:ffff:ffff:ffff:ffff:ffff", AddressClass.Documentation)]
    [DataRow("2001:db9::1", AddressClass.Public)]
    [DataRow("2003::1", AddressClass.Public)]
    [DataRow("2400:cb00::1", AddressClass.Public)]
    [DataRow("2606:4700:4700::1111", AddressClass.Public)]
    [DataRow("2a00:1450:4001::200e", AddressClass.Public)]
    [DataRow("3fff::", AddressClass.Documentation)]
    [DataRow("3fff:fff:ffff::1", AddressClass.Documentation)]
    [DataRow("3fff:1000::1", AddressClass.Public)]
    [DataRow("3fff:ffff::1", AddressClass.Public)]
    [DataRow("3ffe::1", AddressClass.Public)]
    [DataRow("4000::1", AddressClass.Reserved)]
    [DataRow("5f00::1", AddressClass.Reserved)] // SRv6 SIDs
    [DataRow("8000::1", AddressClass.Reserved)]
    [DataRow("e000::1", AddressClass.Reserved)]
    [DataRow("fb00::1", AddressClass.Reserved)]
    [DataRow("fc00::", AddressClass.Private)]
    [DataRow("fd00::1", AddressClass.Private)]
    [DataRow("fdff:ffff:ffff:ffff:ffff:ffff:ffff:ffff", AddressClass.Private)]
    [DataRow("fe00::1", AddressClass.Reserved)]
    [DataRow("fe7f:ffff::1", AddressClass.Reserved)]
    [DataRow("fe80::", AddressClass.LinkLocal)]
    [DataRow("fe80::1", AddressClass.LinkLocal)]
    [DataRow("febf:ffff::1", AddressClass.LinkLocal)]
    [DataRow("fec0::1", AddressClass.Private)] // site-local, deprecated
    [DataRow("feff:ffff::1", AddressClass.Private)]
    [DataRow("ff00::", AddressClass.Multicast)]
    [DataRow("ff02::1", AddressClass.Multicast)]
    [DataRow("ffff:ffff:ffff:ffff:ffff:ffff:ffff:ffff", AddressClass.Multicast)]
    [DataRow("fe80::1%5", AddressClass.LinkLocal)] // the scope ID does not matter
    public void Classify_IPv6_FollowsTheSpecialPurposeRegistryAndDeniesByDefault(string address, AddressClass expected)
    {
        Assert.AreEqual(expected, Classify(address));
    }

    [TestMethod]
    [Requirement("FR-DIA-266")]
    [DataRow("::ffff:0.0.0.0", AddressClass.Unspecified)]
    [DataRow("::ffff:127.0.0.1", AddressClass.Loopback)]
    [DataRow("::ffff:7f00:1", AddressClass.Loopback)]
    [DataRow("::ffff:10.0.0.1", AddressClass.Private)]
    [DataRow("::ffff:100.64.0.1", AddressClass.SharedAddressSpace)]
    [DataRow("::ffff:169.254.169.254", AddressClass.LinkLocal)]
    [DataRow("::ffff:192.168.1.1", AddressClass.Private)]
    [DataRow("::ffff:224.0.0.1", AddressClass.Multicast)]
    [DataRow("::ffff:255.255.255.255", AddressClass.Broadcast)]
    [DataRow("::ffff:8.8.8.8", AddressClass.Public)]
    [DataRow("::fffe:8.8.8.8", AddressClass.Reserved)] // not the mapped prefix
    [DataRow("0:0:0:0:0:ffff:0:1", AddressClass.Unspecified)]
    [DataRow("::ffff:0:808:808", AddressClass.Reserved)] // IPv4-translated (SIIT), not mapped
    public void Classify_Ipv4MappedAddresses_AreClassifiedByTheAddressInside(string address, AddressClass expected)
    {
        Assert.AreEqual(expected, Classify(address));
    }

    [TestMethod]
    [Requirement("FR-DIA-266")]
    [DataRow("64:ff9b::7f00:1", AddressClass.Loopback)]
    [DataRow("64:ff9b::a00:1", AddressClass.Private)]
    [DataRow("64:ff9b::a9fe:a9fe", AddressClass.LinkLocal)]
    [DataRow("64:ff9b::808:808", AddressClass.Public)]
    [DataRow("64:ff9b::", AddressClass.Unspecified)]
    [DataRow("64:ff9b:1::1", AddressClass.Reserved)] // local-use NAT64
    [DataRow("64:ff9a::808:808", AddressClass.Reserved)]
    [DataRow("64:ff9b::1:808:808", AddressClass.Reserved)] // not the /96
    public void Classify_Nat64Addresses_AreClassifiedByTheAddressInside(string address, AddressClass expected)
    {
        Assert.AreEqual(expected, Classify(address));
    }

    [TestMethod]
    [Requirement("FR-DIA-266")]
    [DataRow("2002:7f00:1::", AddressClass.Loopback)]
    [DataRow("2002:a00:1::", AddressClass.Private)]
    [DataRow("2002:a9fe:a9fe::1", AddressClass.LinkLocal)]
    [DataRow("2002:c0a8:101::", AddressClass.Private)]
    [DataRow("2002:808:808::", AddressClass.Public)]
    [DataRow("2002:808:808:ffff:ffff:ffff:ffff:ffff", AddressClass.Public)]
    [DataRow("2002::", AddressClass.Unspecified)]
    [DataRow("2002:ffff:ffff::", AddressClass.Broadcast)]
    [DataRow("2003:7f00:1::", AddressClass.Public)] // not 6to4
    public void Classify_SixToFourAddresses_AreClassifiedByTheAddressInside(string address, AddressClass expected)
    {
        Assert.AreEqual(expected, Classify(address));
    }

    // ------------------------------------------------------------------ Sweeps against a second implementation

    // The expected classes of the IANA special-purpose registries, as address blocks. The order is the order of precedence.
    private static readonly (IPNetwork Network, AddressClass Class)[] s_v4Table =
    [
        (IPNetwork.Parse("255.255.255.255/32"), AddressClass.Broadcast),
        (IPNetwork.Parse("0.0.0.0/8"), AddressClass.Unspecified),
        (IPNetwork.Parse("10.0.0.0/8"), AddressClass.Private),
        (IPNetwork.Parse("100.64.0.0/10"), AddressClass.SharedAddressSpace),
        (IPNetwork.Parse("127.0.0.0/8"), AddressClass.Loopback),
        (IPNetwork.Parse("169.254.0.0/16"), AddressClass.LinkLocal),
        (IPNetwork.Parse("172.16.0.0/12"), AddressClass.Private),
        (IPNetwork.Parse("192.0.0.0/24"), AddressClass.Reserved),
        (IPNetwork.Parse("192.0.2.0/24"), AddressClass.Documentation),
        (IPNetwork.Parse("192.88.99.0/24"), AddressClass.Reserved),
        (IPNetwork.Parse("192.168.0.0/16"), AddressClass.Private),
        (IPNetwork.Parse("198.18.0.0/15"), AddressClass.Benchmarking),
        (IPNetwork.Parse("198.51.100.0/24"), AddressClass.Documentation),
        (IPNetwork.Parse("203.0.113.0/24"), AddressClass.Documentation),
        (IPNetwork.Parse("224.0.0.0/4"), AddressClass.Multicast),
        (IPNetwork.Parse("240.0.0.0/4"), AddressClass.Reserved),
    ];

    private static readonly (IPNetwork Network, AddressClass Class)[] s_v6Table =
    [
        (IPNetwork.Parse("::/128"), AddressClass.Unspecified),
        (IPNetwork.Parse("::1/128"), AddressClass.Loopback),
        (IPNetwork.Parse("2001:2::/48"), AddressClass.Benchmarking),
        (IPNetwork.Parse("2001:db8::/32"), AddressClass.Documentation),
        (IPNetwork.Parse("2001::/23"), AddressClass.Reserved),
        (IPNetwork.Parse("3fff::/20"), AddressClass.Documentation),
        (IPNetwork.Parse("2000::/3"), AddressClass.Public),
        (IPNetwork.Parse("fc00::/7"), AddressClass.Private),
        (IPNetwork.Parse("fe80::/10"), AddressClass.LinkLocal),
        (IPNetwork.Parse("fec0::/10"), AddressClass.Private),
        (IPNetwork.Parse("ff00::/8"), AddressClass.Multicast),
    ];

    private static readonly IPNetwork s_nat64 = IPNetwork.Parse("64:ff9b::/96");
    private static readonly IPNetwork s_sixToFour = IPNetwork.Parse("2002::/16");
    private static readonly byte[] s_edgeThirds = [0, 1, 2, 3, 99, 100, 101, 112, 113, 114, 255];
    private static readonly byte[] s_edgeFourths = [0, 255];
    private static readonly byte[] s_specialFirsts = [0, 10, 100, 127, 169, 172, 192, 198, 203, 224, 239, 240, 255];
    private static readonly byte[] s_fills = [0x00, 0x01, 0xFF];
    private static readonly byte[] s_edgeFills = [0x00, 0xFF];
    private static readonly ushort[] s_structuredPrefixes = [0x2001, 0x2002, 0x3FFF, 0x0064, 0xFE80, 0xFEC0, 0xFC00];

    private static AddressClass ExpectedV4(IPAddress address)
    {
        foreach ((IPNetwork network, AddressClass addressClass) in s_v4Table)
        {
            if (network.Contains(address))
            {
                return addressClass;
            }
        }

        return AddressClass.Public;
    }

    private static AddressClass ExpectedV6(IPAddress address)
    {
        Span<byte> bytes = stackalloc byte[16];
        if (!address.TryWriteBytes(bytes, out _))
        {
            Assert.Fail("An IPv6 address has 16 bytes.");
        }

        if (address.IsIPv4MappedToIPv6)
        {
            return ExpectedV4(address.MapToIPv4());
        }

        if (s_nat64.Contains(address))
        {
            return ExpectedV4(new IPAddress(bytes[12..]));
        }

        if (s_sixToFour.Contains(address))
        {
            return ExpectedV4(new IPAddress(bytes[2..6]));
        }

        foreach ((IPNetwork network, AddressClass addressClass) in s_v6Table)
        {
            if (network.Contains(address))
            {
                return addressClass;
            }
        }

        return AddressClass.Reserved;
    }

    private static void CheckV4(byte first, byte second, byte third, byte fourth)
    {
        var address = new IPAddress([first, second, third, fourth]);
        AddressClass actual = AddressClassifier.Classify(address);
        AddressClass expected = ExpectedV4(address);
        if (actual != expected)
        {
            Assert.Fail($"{address} is {actual}, the block table says {expected}.");
        }
    }

    private static void CheckV6(byte[] bytes)
    {
        var address = new IPAddress(bytes);
        AddressClass actual = AddressClassifier.Classify(address);
        AddressClass expected = ExpectedV6(address);
        if (actual != expected)
        {
            Assert.Fail($"{address} is {actual}, the block table says {expected}.");
        }
    }

    [TestMethod]
    [Requirement("FR-DIA-266")]
    public void Classify_IPv4Sweep_AgreesWithTheBlockTable()
    {
        // Every /16 block, with the last two bytes at values that sit on and next to the edges of the /24 blocks of the table.
        for (int first = 0; first < 256; first++)
        {
            for (int second = 0; second < 256; second++)
            {
                foreach (byte third in s_edgeThirds)
                {
                    foreach (byte fourth in s_edgeFourths)
                    {
                        CheckV4((byte)first, (byte)second, third, fourth);
                    }
                }
            }
        }
    }

    [TestMethod]
    [Requirement("FR-DIA-266")]
    public void Classify_IPv4EveryThirdByteBelowTheSpecialFirstBytes_AgreesWithTheBlockTable()
    {
        // Every /24 block below the first bytes that hold a special range, at its first and last address.
        foreach (byte first in s_specialFirsts)
        {
            for (int second = 0; second < 256; second++)
            {
                for (int third = 0; third < 256; third++)
                {
                    foreach (byte fourth in s_edgeFourths)
                    {
                        CheckV4(first, (byte)second, (byte)third, fourth);
                    }
                }
            }
        }
    }

    [TestMethod]
    [Requirement("FR-DIA-266")]
    public void Classify_IPv6Sweep_AgreesWithTheBlockTable()
    {
        // Every value of the first 16 bits, with the other bytes all zero, all ones and a pattern.
        foreach (byte fill in s_fills)
        {
            for (int prefix = 0; prefix < 65536; prefix++)
            {
                byte[] bytes = new byte[16];
                Array.Fill(bytes, fill);
                bytes[0] = (byte)(prefix >> 8);
                bytes[1] = (byte)prefix;
                CheckV6(bytes);
            }
        }

        // Every value of the second 16 bits below the prefixes that have structure there (Teredo and its neighbours, benchmarking and
        // documentation, 3fff::/20, NAT64, 6to4, link-local, site-local, unique local).
        foreach (ushort first in s_structuredPrefixes)
        {
            for (int second = 0; second < 65536; second++)
            {
                foreach (byte fill in s_edgeFills)
                {
                    byte[] bytes = new byte[16];
                    Array.Fill(bytes, fill);
                    bytes[0] = (byte)(first >> 8);
                    bytes[1] = (byte)first;
                    bytes[2] = (byte)(second >> 8);
                    bytes[3] = (byte)second;
                    CheckV6(bytes);
                }
            }
        }
    }

    [TestMethod]
    [Requirement("FR-DIA-266")]
    public void Classify_EveryIPv4AddressWrappedInTheMappedNat64And6to4Forms_ClassifiesLikeTheAddressInside()
    {
        for (int first = 0; first < 256; first++)
        {
            for (int second = 0; second < 256; second += 3)
            {
                byte[] inner = [(byte)first, (byte)second, 7, 9];
                AddressClass expected = AddressClassifier.Classify(new IPAddress(inner));

                byte[] mapped = [0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0xFF, 0xFF, inner[0], inner[1], inner[2], inner[3]];
                byte[] nat64 = [0x00, 0x64, 0xFF, 0x9B, 0, 0, 0, 0, 0, 0, 0, 0, inner[0], inner[1], inner[2], inner[3]];
                byte[] sixToFour = [0x20, 0x02, inner[0], inner[1], inner[2], inner[3], 0, 0, 0, 0, 0, 0, 0, 0, 0, 1];

                if (expected != AddressClassifier.Classify(new IPAddress(mapped)))
                {
                    Assert.Fail($"The mapped form of {new IPAddress(inner)} is classified differently from the address inside.");
                }

                if (expected != AddressClassifier.Classify(new IPAddress(nat64)))
                {
                    Assert.Fail($"The NAT64 form of {new IPAddress(inner)} is classified differently from the address inside.");
                }

                if (expected != AddressClassifier.Classify(new IPAddress(sixToFour)))
                {
                    Assert.Fail($"The 6to4 form of {new IPAddress(inner)} is classified differently from the address inside.");
                }
            }
        }
    }

    // ------------------------------------------------------------------ The policy

    [TestMethod]
    [Requirement("FR-DIA-266")]
    public void Allows_Default_AcceptsOnlyPublicAddresses()
    {
        var options = new HttpResolverOptions();

        foreach (AddressClass addressClass in Enum.GetValues<AddressClass>())
        {
            Assert.AreEqual(addressClass == AddressClass.Public, options.Allows(addressClass), addressClass.ToString());
        }
    }

    [TestMethod]
    [Requirement("FR-DIA-266")]
    public void Allows_LoopbackAndPrivateOptions_OpenOnlyTheirOwnClasses()
    {
        var loopback = new HttpResolverOptions { AllowLoopback = true };
        var privateNetworks = new HttpResolverOptions { AllowPrivateNetworks = true };
        AddressClass[] neverAllowed =
        [
            AddressClass.Unspecified,
            AddressClass.LinkLocal,
            AddressClass.Multicast,
            AddressClass.Broadcast,
            AddressClass.Documentation,
            AddressClass.Benchmarking,
            AddressClass.Reserved,
        ];

        Assert.IsTrue(loopback.Allows(AddressClass.Loopback));
        Assert.IsFalse(loopback.Allows(AddressClass.Private));
        Assert.IsFalse(loopback.Allows(AddressClass.SharedAddressSpace));
        Assert.IsTrue(privateNetworks.Allows(AddressClass.Private));
        Assert.IsTrue(privateNetworks.Allows(AddressClass.SharedAddressSpace));
        Assert.IsFalse(privateNetworks.Allows(AddressClass.Loopback));
        foreach (AddressClass addressClass in neverAllowed)
        {
            var everything = new HttpResolverOptions { AllowLoopback = true, AllowPrivateNetworks = true };
            Assert.IsFalse(everything.Allows(addressClass), addressClass.ToString());
        }
    }
}
