FROM mcr.microsoft.com/dotnet/sdk:10.0.403 AS build
WORKDIR /source
COPY global.json Directory.Build.props NuGet.Config ./
COPY src/LoLWatch.Core/LoLWatch.Core.csproj src/LoLWatch.Core/packages.lock.json src/LoLWatch.Core/
COPY src/LoLWatch.Web/LoLWatch.Web.csproj src/LoLWatch.Web/packages.lock.json src/LoLWatch.Web/
RUN dotnet restore src/LoLWatch.Web/LoLWatch.Web.csproj --locked-mode
COPY src/LoLWatch.Core/ src/LoLWatch.Core/
COPY src/LoLWatch.Web/ src/LoLWatch.Web/
RUN dotnet publish src/LoLWatch.Web/LoLWatch.Web.csproj --configuration Release --no-restore --output /out /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0.14
WORKDIR /app
RUN mkdir -p /app/data && chown -R 1654:1654 /app
COPY --from=build --chown=1654:1654 /out/ ./
ENV ASPNETCORE_HTTP_PORTS=8080
USER 1654
EXPOSE 8080
ENTRYPOINT ["dotnet", "LoLWatch.Web.dll"]
