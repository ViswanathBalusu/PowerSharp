// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Tests.Formats.Odf.Crypto;

/// <summary>
/// Whole-package encrypted ODF archives made by the independent reference script of T23.20.02 (Python 3: hashlib, zlib, zipfile, argon2-cffi
/// and the cryptography package; nothing from PowerSharp), as Base64. Each is an outer ZIP archive with a stored <c>mimetype</c>, a
/// <c>META-INF/manifest.xml</c> that lists the entry <c>encrypted-package</c> with its <c>manifest:encryption-data</c>, and that entry, stored:
/// the inner ODP archive compressed with raw DEFLATE and encrypted. The inner archive (1,108 bytes, SHA-256
/// <c>dc8c607d9584388713ef4b3b7bcd50d915ee77a727dfc316994bdaa7f32af5e6</c>) has <c>mimetype</c>, <c>META-INF/manifest.xml</c>, <c>content.xml</c>
/// with twenty paragraphs "Slide n: quarterly results grew by (10 + n) percent." and <c>styles.xml</c>. The passwords are the constants below.
/// </summary>
internal static class EncryptedPackageFixtures
{
    /// <summary>The password of <see cref="CbcPackage"/>.</summary>
    internal const string CbcPassword = "Gesamtpaket-\u00FC-2026";

    /// <summary>The password of <see cref="GcmPackage"/>.</summary>
    internal const string GcmPassword = "Argon2 \u2713 Paket";

    /// <summary>The size of the inner archive, which is <c>manifest:size</c> of both fixtures.</summary>
    internal const int InnerLength = 1108;

    // PBKDF2 1000 iterations, AES-256-CBC, sha256-1k checksum
    internal const string CbcPackage =
        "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";

    // Argon2id t=2 m=64 p=2, AES-256-GCM
    internal const string GcmPackage =
        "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" +
        "YWNrYWdlUEsFBgAAAAADAAMAuAAAAA4GAAAAAA==";

    // the inner archive in the clear
    internal const string InnerPackage =
        "UEsDBBQAAAAAAMBLkl0zJqyoLwAAAC8AAAAIAAAAbWltZXR5cGVhcHBsaWNhdGlvbi92bmQub2FzaXMub3BlbmRvY3VtZW50" +
        "LnByZXNlbnRhdGlvblBLAwQUAAAACADAS5Jd1mQR/7wAAADdAQAAFQAAAE1FVEEtSU5GL21hbmlmZXN0LnhtbJVRzQrCMAx+" +
        "lZH7VsWLFKs3n0AfoHSZFtq0LJm4t7cO1IkIekrSfH8lm901huqCPftEBpbNAiokl1pPJwPHw75ew267iZZ8hyz60VSFRvwc" +
        "DQw96WTZsyYbkbU4nTJSm9wQkUS/4/Vk9Jxm/iuYuXU+YF3Y/fjCdkMIdbZyNqC+SbyeI7be1jJmNGBzDt5ZKTB1obaZ4jbz" +
        "lE3ukUudMKB+T+ISyZ1ffvnFXPAq6r7+Q5VlDMg/iqqPG21vUEsDBBQAAAAIAMBLkl3stJqzRwEAAI8GAAALAAAAY29udGVu" +
        "dC54bWyN1duOgjAQgOFXaXqvOIPHBvBuX2B3HwChGhJssS2rvv0WdY0m7oxXnPoVmvwp2fq0b8WPdr6xJpcwnkihTWXrxuxy" +
        "+f31MVrKdZHZ7baptKpt1e+1CaPKmhCPImLj1fVpLntnlC1945Up99qrUCnbafOn1ONodXnV9U7Qp/CuHsY+2tqVx3ftMDau" +
        "68pvn/Gw9FTeF7qx9fl+0Tnt4yRliOOKbJhEdeVOi8vZ8L5cDtcQ+eXruuKzbWotQIlDX7qgXXsWcY6+DV7snD6KzVkAiE67" +
        "Ks47zpIbe+ZIcuR4SvKU41OSTzk+I/mM43OSzzm+IPmC40uSLzm+IvmK4zChPE5YT3aHbHdAhodseECWh2x5QKaHbHpAtods" +
        "e0DGh2x8QNaHbH1A5odsfkD2h2x/SPaXvuovuW+K8fzlrpk8bazJP/+T4hdQSwMEFAAAAAgAwEuSXY5wJ2R4AAAAvAAAAAoA" +
        "AABzdHlsZXMueG1sbc1BCoMwEAXQq4TZW1u6KUMSdz1BPYDEUQJmpjix2Nu31Cou3H34//NsNafBvGjUKOzgcjqDIQ7SRu4d" +
        "1I97cYPKW+m6GAhbCVMizoXm90Bqvl9WXEoH08gojUZFbhIp5oDyJF5PuF/jT/rnHX+FDVuM0tvyWPcfUEsBAhQAFAAAAAAA" +
        "wEuSXTMmrKgvAAAALwAAAAgAAAAAAAAAAAAAAIABAAAAAG1pbWV0eXBlUEsBAhQAFAAAAAgAwEuSXdZkEf+8AAAA3QEAABUA" +
        "AAAAAAAAAAAAAIABVQAAAE1FVEEtSU5GL21hbmlmZXN0LnhtbFBLAQIUABQAAAAIAMBLkl3stJqzRwEAAI8GAAALAAAAAAAA" +
        "AAAAAACAAUQBAABjb250ZW50LnhtbFBLAQIUABQAAAAIAMBLkl2OcCdkeAAAALwAAAAKAAAAAAAAAAAAAACAAbQCAABzdHls" +
        "ZXMueG1sUEsFBgAAAAAEAAQA6gAAAFQDAAAAAA==";
}
