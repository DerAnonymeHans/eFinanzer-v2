FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS base
# Directory of the file storage (FileStorage:BasePath). Created here, so a fresh docker volume mounted on it is owned
# by the app user, which is not allowed to create it at runtime.
RUN mkdir -p /data/files && chown $APP_UID /data/files
# Typst CLI, renders the PDFs. Statically linked, so it runs without further packages. Pinned, because a new version can
# change how the templates are rendered.
COPY --from=ghcr.io/typst/typst:0.15.1 /bin/typst /usr/local/bin/typst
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
