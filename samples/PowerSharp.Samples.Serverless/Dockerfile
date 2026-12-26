# Copyright (c) PowerSharp contributors. Licensed under the MIT license.
#
# The handler of this sample as a NativeAOT program in a chiseled image (FR-ENH-321, T40.33.02). Build with the root of the repository as the context:
#
#   docker build -f samples/PowerSharp.Samples.Serverless/Dockerfile -t powersharp-serverless .
#   docker run -i --rm --network none powersharp-serverless < deck.pptx > deck.pdf
#   docker run --rm --network none -v "$PWD/work:/work" powersharp-serverless /work/deck.pptx /work/deck.pdf
#
# The container runs as the user 1654, who has to be able to write into a mounted folder.
# The two stages use the same Ubuntu release (noble): a program built against a newer C library does not start in an older one.
# The SDK has to satisfy global.json. The names and tags of the base images have not been checked against the registry.

FROM mcr.microsoft.com/dotnet/sdk:11.0-noble AS build
# clang and zlib are what the NativeAOT compiler links with; the fonts are metric-compatible with common office fonts (SIL Open Font License).
RUN apt-get update && apt-get install -y --no-install-recommends clang zlib1g-dev fonts-liberation
WORKDIR /source
COPY . .
RUN case "$(uname -m)" in aarch64) rid=linux-arm64 ;; *) rid=linux-x64 ;; esac \
    && dotnet publish samples/PowerSharp.Samples.Serverless -c Release -r "$rid" -p:PowerSharpSampleAot=true -o /app

FROM mcr.microsoft.com/dotnet/runtime-deps:10.0-noble-chiseled
# The image has no fonts of its own. Add those of your decks to /usr/share/fonts if the PDF has to look like the deck.
COPY --from=build /usr/share/fonts/truetype /usr/share/fonts/truetype
COPY --from=build /app/PowerSharp.Samples.Serverless /app/
USER $APP_UID
ENTRYPOINT ["/app/PowerSharp.Samples.Serverless"]
CMD ["-", "-"]
