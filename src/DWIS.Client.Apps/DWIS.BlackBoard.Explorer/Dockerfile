# See https://aka.ms/customizecontainer to learn how to customize your debug container and how Visual Studio uses this Dockerfile to build your images for faster debugging.

# This stage is used when running from VS in fast mode (Default for Debug configuration)
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS base
USER $APP_UID
WORKDIR /app
EXPOSE 8080
EXPOSE 8081


# This stage is used to build the service project
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
ARG BUILD_CONFIGURATION=Release
WORKDIR /src
COPY ["DWIS.BlackBoard.Explorer/DWIS.BlackBoard.Explorer.csproj", "DWIS.BlackBoard.Explorer/"]
RUN dotnet restore "./DWIS.BlackBoard.Explorer/DWIS.BlackBoard.Explorer.csproj"
COPY . .
WORKDIR "/src/DWIS.BlackBoard.Explorer"
RUN dotnet build "./DWIS.BlackBoard.Explorer.csproj" -c $BUILD_CONFIGURATION -o /app/build

# This stage is used to publish the service project to be copied to the final stage
FROM build AS publish
ARG BUILD_CONFIGURATION=Release
RUN dotnet publish "./DWIS.BlackBoard.Explorer.csproj" -c $BUILD_CONFIGURATION -o /app/publish /p:UseAppHost=false

# This stage is used in production or when running from VS in regular mode (Default when not using the Debug configuration)
FROM base AS final
WORKDIR /app
COPY --from=publish /app/publish .
# Shared folder for manifest files: mount a host folder here, e.g. -v /path/on/host:/manifests
ENV ManifestFolder=/manifests
USER root
RUN mkdir -p /manifests && chown $APP_UID /manifests
USER $APP_UID
VOLUME /manifests
ENTRYPOINT ["dotnet", "DWIS.BlackBoard.Explorer.dll"]