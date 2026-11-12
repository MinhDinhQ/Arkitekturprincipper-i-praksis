# Byg fra repo-roden:  docker build -f SearchAPI/Dockerfile -t search-api:1.0 .
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY Shared/Shared.csproj Shared/
COPY SearchAPI/SearchAPI.csproj SearchAPI/
RUN dotnet restore SearchAPI/SearchAPI.csproj
COPY Shared/ Shared/
COPY SearchAPI/ SearchAPI/
RUN dotnet publish SearchAPI/SearchAPI.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app .
# Databaserne monteres som volume på /data (read-only)
ENV Urls=http://+:8080 \
    Databases__0__Name=medium \
    Databases__0__Type=sqlite \
    Databases__0__Connection=/data/searchDBmedium.db
EXPOSE 8080
USER app
ENTRYPOINT ["dotnet", "SearchAPI.dll"]
