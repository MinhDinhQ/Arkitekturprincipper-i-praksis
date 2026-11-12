# Byg fra repo-roden:  docker build -f LoadBalancer/Dockerfile -t search-loadbalancer:1.0 .
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY LoadBalancer/LoadBalancer.csproj LoadBalancer/
RUN dotnet restore LoadBalancer/LoadBalancer.csproj
COPY LoadBalancer/ LoadBalancer/
RUN dotnet publish LoadBalancer/LoadBalancer.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app .
# Instanserne angives med LoadBalancer__Services__0, LoadBalancer__Services__1, ...
ENV Urls=http://+:8080
EXPOSE 8080
USER app
ENTRYPOINT ["dotnet", "LoadBalancer.dll"]
