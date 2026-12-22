// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Security;

/// <summary>
/// Marks a field that holds key material. <c>CryptoHygieneTests</c> requires the declaring type to clear it (FR-SEC-232), whatever its name.
/// </summary>
[AttributeUsage(AttributeTargets.Field)]
internal sealed class SensitiveBufferAttribute : Attribute;
