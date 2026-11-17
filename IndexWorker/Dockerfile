# Byg fra repo-roden:  docker build -f IndexWorker/Dockerfile -t search-indexworker:1.0 .
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY Indexing/Indexing.csproj Indexing/
COPY IndexWorker/IndexWorker.csproj IndexWorker/
RUN dotnet restore IndexWorker/IndexWorker.csproj
COPY Indexing/ Indexing/
COPY IndexWorker/ IndexWorker/
RUN dotnet publish IndexWorker/IndexWorker.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app .
# Metrikker og /health på port 9101. Navnet tages fra WORKER_NAME (i Kubernetes: pod-navnet).
ENV METRICS_PORT=9101
EXPOSE 9101
USER app
ENTRYPOINT ["dotnet", "IndexWorker.dll"]
