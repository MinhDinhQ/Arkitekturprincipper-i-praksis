# Byg fra repo-roden:  docker build -f WebSearch/Dockerfile -t search-web:1.0 .
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY Shared/Shared.csproj Shared/
COPY Indexing/Indexing.csproj Indexing/
COPY ConsoleSearch/ConsoleSearch.csproj ConsoleSearch/
COPY WebSearch/WebSearch.csproj WebSearch/
RUN dotnet restore WebSearch/WebSearch.csproj
COPY Shared/ Shared/
COPY Indexing/ Indexing/
COPY ConsoleSearch/ ConsoleSearch/
COPY WebSearch/ WebSearch/
# Ingen --no-restore: Blazor-filerne (_framework/blazor.web.js) kommer først med,
# når restore kører med .razor-filerne til stede.
RUN dotnet publish WebSearch/WebSearch.csproj -c Release -o /app

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app .
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
USER app
ENTRYPOINT ["dotnet", "WebSearch.dll"]
