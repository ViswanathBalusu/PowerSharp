// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace PowerSharp.Import.Pdf.Tests.Security;

/// <summary>Writes the revision 2 encryption of the text of <see cref="EncryptionVector"/> with an empty user password (ISO 32000-2 Algorithms 1 to 4).</summary>
internal static class EmptyPasswordFile
{
    private static readonly byte[] s_padding = Convert.FromHexString("28BF4E5E4E758A4164004E56FFFA01082E2E00B6D0683E802F0CA9FE6453697A");

    public static (string Encryption, string Cipher) Create(string ownerPassword)
    {
        byte[] padded = [.. Encoding.ASCII.GetBytes(ownerPassword), .. s_padding[..(32 - ownerPassword.Length)]];
        byte[] owner = Rc4(Md5(padded)[..5], s_padding);
        byte[] permissions = BitConverter.GetBytes(EncryptionVector.Permissions);
        byte[] key = Md5([.. s_padding, .. owner, .. permissions, .. Convert.FromHexString(EncryptionVector.FileId)])[..5];
        byte[] cipher = Rc4(Md5([.. key, 7, 0, 0, 2, 0])[..10], Encoding.ASCII.GetBytes(EncryptionVector.Text));
        string encryption = string.Create(
            CultureInfo.InvariantCulture,
            $"<< /Filter /Standard /V 1 /R 2 /P {EncryptionVector.Permissions} /O <{Convert.ToHexString(owner)}> /U <{Convert.ToHexString(Rc4(key, s_padding))}> >>");
        return (encryption, Convert.ToHexString(cipher));
    }

    private static byte[] Md5(byte[] data)
    {
#pragma warning disable CA5351 // The algorithm of the old revisions.
        return MD5.HashData(data);
#pragma warning restore CA5351
    }

    private static byte[] Rc4(byte[] key, byte[] data)
    {
        byte[] state = new byte[256];
        for (int i = 0; i < 256; i++)
        {
            state[i] = (byte)i;
        }

        for (int i = 0, j = 0; i < 256; i++)
        {
            j = (j + state[i] + key[i % key.Length]) & 255;
            (state[i], state[j]) = (state[j], state[i]);
        }

        byte[] result = new byte[data.Length];
        for (int n = 0, i = 0, j = 0; n < data.Length; n++)
        {
            i = (i + 1) & 255;
            j = (j + state[i]) & 255;
            (state[i], state[j]) = (state[j], state[i]);
            result[n] = (byte)(data[n] ^ state[(state[i] + state[j]) & 255]);
        }

        return result;
    }
}
