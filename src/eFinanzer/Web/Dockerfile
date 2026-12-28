FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS base
# Directory of the file storage (FileStorage:BasePath). Created here, so a fresh docker volume mounted on it is owned
# by the app user, which is not allowed to create it at runtime.
RUN mkdir -p /data/files && chown $APP_UID /data/files
# Typst CLI, renders the PDFs. Statically linked, so it runs without further packages. Pinned, because a new version can
# change how the templates are rendered.
COPY --from=ghcr.io/typst/typst:0.15.1 /bin/typst /usr/local/bin/typst
# Fonts for the PDFs. Typst can't render characters no font contains, so the emojis are needed too.
RUN apt-get update && apt-get install -y --no-install-recommends fonts-noto-color-emoji && rm -rf /var/lib/apt/lists/* \
    && mkdir -p /usr/share/fonts/truetype/source-sans-3
ADD --chmod=644 --checksum=sha256:4644c81b86ec9caaa76b634889968ed3c4f4f52f054855933acc7c2b21e53b0f \
    https://raw.githubusercontent.com/adobe-fonts/source-sans/3.052R/TTF/SourceSans3-Regular.ttf /usr/share/fonts/truetype/source-sans-3/
ADD --chmod=644 --checksum=sha256:9214b9d95e4231c609802815c2646c98174e2102d0d37f88978a7f8e71006e6a \
    https://raw.githubusercontent.com/adobe-fonts/source-sans/3.052R/TTF/SourceSans3-Bold.ttf /usr/share/fonts/truetype/source-sans-3/
ADD --chmod=644 --checksum=sha256:192afd78f0f54a3c69eaf02d43f4d9a821e9d6110e41d3d25d61a7385cd580e4 \
    https://raw.githubusercontent.com/adobe-fonts/source-sans/3.052R/TTF/SourceSans3-It.ttf /usr/share/fonts/truetype/source-sans-3/
ADD --chmod=644 --checksum=sha256:7978291fc1bf314db887e0366853b33c5cf2e964c7b95cfb9ce403a6ec46a842 \
    https://raw.githubusercontent.com/adobe-fonts/source-sans/3.052R/TTF/SourceSans3-BoldIt.ttf /usr/share/fonts/truetype/source-sans-3/
ADD --chmod=644 --checksum=sha256:89ad2c4f66dd29127527493e729c31e731f111cf10faf5774c3db9275ed0c22c \
    https://raw.githubusercontent.com/adobe-fonts/source-sans/3.052R/LICENSE.md /usr/share/fonts/truetype/source-sans-3/
ENV Typst__ExecutablePath=/usr/local/bin/typst
USER $APP_UID
WORKDIR /app
EXPOSE 8080
EXPOSE 8081

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
ARG BUILD_CONFIGURATION=Release
WORKDIR /src
COPY ["Web/Web.csproj", "Web/"]
RUN dotnet restore "Web/Web.csproj"
COPY . .
WORKDIR "/src/Web"
RUN dotnet build "./Web.csproj" -c $BUILD_CONFIGURATION -o /app/build

FROM build AS publish
ARG BUILD_CONFIGURATION=Release
RUN dotnet publish "./Web.csproj" -c $BUILD_CONFIGURATION -o /app/publish /p:UseAppHost=false

FROM base AS final
WORKDIR /app
COPY --from=publish /app/publish .
ENTRYPOINT ["dotnet", "Web.dll"]
