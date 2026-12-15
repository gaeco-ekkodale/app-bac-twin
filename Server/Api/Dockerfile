# Build context: the repository root (docker build -f Server/Api/Dockerfile .): the domain embeds
# ontology/bactwin-catalog.json, the single source of the selection lists.
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS base
WORKDIR /app
ENV ASPNETCORE_URLS=http://+:80
EXPOSE 80

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY ["nuget.config", "./"]
COPY ["Directory.Build.props", "./"]
COPY ["Server/Api/Api.csproj", "Server/Api/"]
COPY ["Server/Domain/Domain.csproj", "Server/Domain/"]
COPY ["Server/Infrastructure/Infrastructure.csproj", "Server/Infrastructure/"]

# The gaeco packages (Gaeco.Graph.Contracts, Gaeco.Graph.Projection, Gaeco.UseCase.Projection) come from the gaeco
# feed: mount a NuGet config with its credentials as build secret "nugetconfig"
# (_docker/nuget.config.example); without it the repository's nuget.config applies.
RUN --mount=type=secret,id=nugetconfig \
    if [ -f /run/secrets/nugetconfig ] && [ -s /run/secrets/nugetconfig ]; then \
      dotnet restore "Server/Api/Api.csproj" --configfile /run/secrets/nugetconfig; \
    else \
      dotnet restore "Server/Api/Api.csproj"; \
    fi

COPY Server/ Server/
COPY ontology/bactwin-catalog.json ontology/

WORKDIR "/src/Server/Api"
RUN dotnet publish "Api.csproj" -c Release -o /app/publish --no-restore

FROM base AS final
WORKDIR /app
COPY --from=build /app/publish .
# The image's non-root user; Docker lets it bind port 80 (ip_unprivileged_port_start=0 in the container).
USER $APP_UID
ENTRYPOINT ["dotnet", "Gaeco.BacTwin.Api.dll"]
