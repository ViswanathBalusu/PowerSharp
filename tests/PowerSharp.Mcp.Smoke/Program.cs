// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Mcp.Smoke;

// A path is the binary to test; anything else is for the test platform, whose arguments begin with a dash.
return args is [var binary] && !binary.StartsWith('-') ? BinarySmoke.Run(binary) : await MicrosoftTestingPlatformApplication.RunAsync(args);
