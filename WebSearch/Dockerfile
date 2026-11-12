# Byg fra repo-roden:  docker build -f WebSearch/Dockerfile -t search-web:1.0 .
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY Shared/Shared.csproj Shared/
COPY WebSearch/WebSearch.csproj WebSearch/
RUN dotnet restore WebSearch/WebSearch.csproj
COPY Shared/ Shared/
COPY WebSearch/ WebSearch/
# Ingen --no-restore: Blazor-framework-filerne (_framework/blazor.web.js) tilføjes
# først ved restore når .razor-filerne er til stede.
RUN dotnet publish WebSearch/WebSearch.csproj -c Release -o /app

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app .
ENV ASPNETCORE_HTTP_PORTS=8080 \
    SearchApiUrl=http://loadbalancer:8080/
EXPOSE 8080
USER app
ENTRYPOINT ["dotnet", "WebSearch.dll"]
