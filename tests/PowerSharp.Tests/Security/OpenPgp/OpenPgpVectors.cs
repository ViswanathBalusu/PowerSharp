// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using PowerSharp.Security.OpenPgp;
using PowerSharp.Testing.Security;

namespace PowerSharp.Tests.Security.OpenPgp;

/// <summary>
/// Messages that the team made with the reference implementation of OpenPGP for a secret of 32 octets that count from 0 to 31. The private keys are not here: each
/// is computed when a test needs it, from the hash of a text, and the same computation gave the reference implementation its keys.
/// </summary>
internal static class OpenPgpVectors
{
    /// <summary>The public key that the reference implementation made: a P-256 key for signatures, and a P-256 and an RSA subkey for encryption.</summary>
    internal const string PublicKey = ProtectedDecks.PublicKey;

    /// <summary>To the P-256 subkey, compressed with ZLIB.</summary>
    internal const string Ecdh =
        "hH4DJqMp4rtvp0QSAgMEpQcQZQbZhue3bx2gIEJ2buU77NntP5syLC2Ppf9Vjf1xrIdolQ1E4cFhhT1oXVfSHIjeLaUKhG8JOrubqBwDFTCkgeZHMaePMhh6VXFvaI+hvw7NIZLrPxXpLeKNAgwYYY" +
        "eGCN9aLa5dtw+fRlmmEGjSYgEXoMXdqvYqJ8sRpP8Ur/bqQpRyBidJnmyooN23B1lSO95HlQgiTb1WFjiovnYAMHk6rK4NbZHPqJft5kFyyEJIcKuHDELAr79m4c5ExA3s6oD5hB3R8D1vUty6AFz+" +
        "AAdQ";

    /// <summary>To the RSA subkey, compressed with ZLIB.</summary>
    internal const string Rsa =
        "hQEMA0kyzfCntzTDAQf7BCpQeQoYRVrPIzvNqJIReZMgzeW61ZsvRAB8THpOOFKFb7SNvaHMvCPzhBJfGRhxa5ZbIr/0klsjrSn0Xdd+oqAitOrbQiciaw+F/+AKc0zTeXI2BhNxW+sXUKXUBn7OGB" +
        "Rrip+ru7Tp/4TP37zFufBYKnL8/+e6YuAzwBusv3zPbJf8IO88IVhbtb8w8bRGRsql1P0Z9dyWyAuFcato+gPE/wP4/wBKW6uKusQvLyc98y78FYB6tRd0Eihx0nuVClfJJmCPS/mUVZp+1yB+YJG1" +
        "/NCq8qqov3aX+eQnAKCdzY8sHuQD3fhoRnNzCOqC3kYES+k9mAD5i1rd9qmHatJiAcr7k+qj6UcqFsYh+0Qopt2FRNWx1hnQ4mTIPStZpjsnifdt+oi/ygBOnHthBsHkCdbLpPVovX6f5huhc27JLa" +
        "BmlyHv3Hyl/DMujduwo/5VN8z9kW39ScolV4COfZ1Nj5o=";

    /// <summary>To the P-256 subkey, with AES-128 and compressed with ZIP.</summary>
    internal const string EcdhAes128 =
        "hG4DJqMp4rtvp0QSAgMEvfVM6vFKCBLtLcSE8151ZuO7QEwYU03GtcR77LzqNRR8cJkKZmGU0wD8be36cXf/ueV3oD/ao9tJ7YJ0jm5jmiBTeHIg4hsGGcvC4rEqBPWZHargU08qdjjAlPgHjdN0a9" +
        "JcAanYztK7DTGpxHLozNQjT5C/eL2oQ5pmCMIbSb2kgVLVW9lkFbxc15tLzVTvI9B0RXOAd9C1UGo1ohpmIYNHsfeE6axAn995bi2b0ekilZwVUelp5F3R+sKcQrw=";

    /// <summary>To the P-256 subkey and, without its key ID, to the RSA subkey; not compressed.</summary>
    internal const string Both =
        "hH4DJqMp4rtvp0QSAgMER3ADVMXQMtIoyRppRFnexNUPQ8bd5QRNTHmx0ScBUuhXNwPAr5Z7NxLMBFC1skH0dmyEJjEOzea+csPHLenp1jBGqPs+bfOqHOFpOmnyoZPT8Qlxe6InGU7vk0Y+zHxj7e" +
        "9Cc4SgLs9JHDd1uIWqSvKFAQwDAAAAAAAAAAABB/4ujRp3wpldO4Hd5FmAOqXJC7chcarirYsQH8xIXYXjju2EhL0BuAgP9iHiJIn6xAWSR5ZZq1Lbk8HY3QUoZyhYWvt7pcFhLlSjf4oyKJ29CkP8" +
        "1F94TTQja8N1MI9/rd11PBYuN6fBR/0tRWxf4Z6p6Z3JAPsPnAjtNyquF3WdDtSOWx2ojfxGUxahikI0O0RuN+oVEEy+X4pGDobbqOYHUyYrFdfgn5w/BX2CXy6rVoLggLWrghRVKaRrZAhYlHji8M" +
        "zNNwlwHjrUEVw0VhOCEjJH0qinePuHb/qm62F9poHQnYguvZTaRQ5NzauDrg8CR2Hnzze+jlZJSMVEyoxM0lgBE97Cn6lOcHNV4DTiV4MZU6FC9Ws1etk5VDt+liTtSkcDiUaaAfMfJu+afUSc5u7j" +
        "K9R5B57l9aZ31Ta8osRRHu0XF6LflV2vyK+R/riNyBE0cvzWSYSb";

    /// <summary>To the P-256 subkey, with the authenticated encryption of the reference implementation that RFC 9580 does not have.</summary>
    internal const string Ocb =
        "hH4DJqMp4rtvp0QSAgMEBDVfLbYXW7X6A9EW6rn70We1hUWUa3Jfrf8xwbFyeRdaYiF9f6KWK83ZjcYVT9TKN2nCeICLHsvxhggv7qfOXjBjGEyD8ECcpbdE4H7Fnyf+msAxxFTIy+KvOlBz9pN5zz" +
        "/WAe0j6iejdqAEX2D4O2PUbAEJAhDwMVKgdG+POveNI7glSeqk4fB0kYgNjNYegotqUxH5ouAjx4XT+UVxjNdlEwQ7MnJmo8hYFfYfiacK7IozAxjPbC1+4DSGlKafRybmPZTvmg2AEFYHwcA//dTZ" +
        "ipukRoDybx2JbPM24A==";

    /// <summary>Gets the secret in the messages.</summary>
    internal static byte[] Secret => [.. Enumerable.Range(0, 32).Select(static value => (byte)value)];

    /// <summary>Computes the private key of the P-256 subkey.</summary>
    /// <returns>The key, which the caller disposes.</returns>
    internal static ECDiffieHellman CreateEcdh()
    {
        ECParameters parameters = KeyPacket(OpenPgpKeyAlgorithm.Ecdh).Ecdh!.Value;
        parameters.D = Expand("PowerSharp P-256", 32);
        return ECDiffieHellman.Create(parameters);
    }

    /// <summary>Computes the private key of the RSA subkey.</summary>
    /// <returns>The key, which the caller disposes.</returns>
    internal static RSA CreateRsa()
    {
        // The offsets lead from the hashes to the next primes, so that no test has to look for them.
        BigInteger p = Prime("PowerSharp RSA p", 628);
        BigInteger q = Prime("PowerSharp RSA q", 680);
        BigInteger exponent = 65537;
        BigInteger phi = (p - 1) * (q - 1);
        BigInteger factor = 1;
        while (!((factor * phi) + 1).IsMultipleOf(exponent))
        {
            factor++;
        }

        BigInteger d = ((factor * phi) + 1) / exponent;
        return RSA.Create(new RSAParameters
        {
            Modulus = Octets(p * q, 256),
            Exponent = [1, 0, 1],
            D = Octets(d, 256),
            P = Octets(p, 128),
            Q = Octets(q, 128),
            DP = Octets(d % (p - 1), 128),
            DQ = Octets(d % (q - 1), 128),
            InverseQ = Octets(BigInteger.ModPow(q, p - 2, p), 128),
        });
    }

    private static OpenPgpKeyPacket KeyPacket(OpenPgpKeyAlgorithm algorithm)
    {
        var reader = new OpenPgpPacketReader(Convert.FromBase64String(PublicKey));
        while (reader.TryRead(out int type, out ReadOnlySpan<byte> body))
        {
            if (type == OpenPgpPacketType.PublicSubkey && OpenPgpKeyPacket.TryParse(body) is { } key && key.Algorithm == algorithm)
            {
                return key;
            }
        }

        throw new InvalidOperationException("The public key lacks the subkey.");
    }

    private static bool IsMultipleOf(this BigInteger value, BigInteger divisor)
    {
        return (value % divisor).IsZero;
    }

    private static BigInteger Prime(string label, int offset)
    {
        return (new BigInteger(Expand(label, 128), isUnsigned: true, isBigEndian: true) | (new BigInteger(3) << 1022) | BigInteger.One) + offset;
    }

    private static byte[] Octets(BigInteger value, int size)
    {
        byte[] octets = value.ToByteArray(isUnsigned: true, isBigEndian: true);
        return [.. new byte[size - octets.Length], .. octets];
    }

    private static byte[] Expand(string label, int size)
    {
        var octets = new List<byte>();
        for (byte block = 0; octets.Count < size; block++)
        {
            octets.AddRange(SHA256.HashData([.. Encoding.UTF8.GetBytes(label), block]));
        }

        return [.. octets.Take(size)];
    }
}
