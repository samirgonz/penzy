# Penzy API. Build from this folder:  docker build -t penzy-api .
# Listens on 8080 as a non-root user, so set TF_VAR_api_port = 8080.

FROM --platform=$BUILDPLATFORM mcr.microsoft.com/dotnet/sdk:10.0 AS build
ARG TARGETARCH
WORKDIR /src

# Restore first, so the package layer is cached until a project file changes.
COPY nuget.config ./
COPY src/Penzy.Api/Penzy.Api.csproj src/Penzy.Api/
RUN dotnet restore src/Penzy.Api/Penzy.Api.csproj -a $TARGETARCH

COPY src/ src/
RUN dotnet publish src/Penzy.Api/Penzy.Api.csproj -c Release -a $TARGETARCH --no-restore -o /app /p:UseAppHost=false

# chiseled-extra: no shell or package manager, non-root by default, and it still has
# ICU and tzdata, which the API needs for users' IANA time zones.
FROM mcr.microsoft.com/dotnet/aspnet:10.0-noble-chiseled-extra
WORKDIR /app
COPY --from=build /app .
ENV ASPNETCORE_HTTP_PORTS=8080 \
    DOTNET_gcServer=0
EXPOSE 8080
USER $APP_UID
ENTRYPOINT ["dotnet", "Penzy.Api.dll"]
