// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

// The features of PowerSharp.Ai that need a model, with a fake client and with a real one (docs/guides/ai-features.md). No run of this program calls a model or uses a network.

using AiFeatures;

#pragma warning disable MEAI001 // The speech clients of Microsoft.Extensions.AI are experimental.

// 1. A fake client answers from a list. Tests of your program can do the same.
using (var model = new FakeModel())
using (var embeddings = new FakeEmbeddings())
using (var speech = new FakeSpeech())
{
    await Features.ShowAsync("fake client", model, embeddings, speech);
}

// 2. A real client sends the calls over HTTP. Here a handler answers them inside the program; without that argument they go to the server at the address.
using var http = new HttpClient(new InProcessServer()) { BaseAddress = new Uri("http://localhost:8080/v1/") };
using (var model = new CompletionsClient(http, "example-model"))
using (var embeddings = new EmbeddingsClient(http, "example-embeddings"))
using (var speech = new SpeechClient(http, "example-speech"))
{
    await Features.ShowAsync("real client", model, embeddings, speech);
}
