#See https://aka.ms/customizecontainer to learn how to customize your debug container and how Visual Studio uses this Dockerfile to build your images for faster debugging.

FROM ghcr.io/sterling-retailcore-team/dotnet-base-image:8.0 AS base
WORKDIR /app
EXPOSE 80
EXPOSE 443

FROM ghcr.io/sterling-retailcore-team/dotnet-base-image:8.0 AS build
ARG BUILD_CONFIGURATION=Release
WORKDIR /app

COPY . .
RUN dotnet restore "./RetailCore-Securities-Management.Api/RetailCore-Securities-Management.Api.csproj"

RUN dotnet build "./RetailCore-Securities-Management.Api/RetailCore-Securities-Management.Api.csproj" -c $BUILD_CONFIGURATION -o /app/build

FROM build AS publish
ARG BUILD_CONFIGURATION=Release

RUN dotnet publish "./RetailCore-Securities-Management.Api/RetailCore-Securities-Management.Api.csproj" -c $BUILD_CONFIGURATION -o /app/publish /p:UseAppHost=false

FROM base AS final
WORKDIR /app

COPY --from=publish /app/publish .
ENTRYPOINT ["dotnet", "RetailCore-Securities-Management.Api.dll"]
