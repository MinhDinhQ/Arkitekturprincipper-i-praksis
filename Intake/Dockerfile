# Byg fra repo-roden:  docker build -f Intake/Dockerfile -t search-intake:1.0 .
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY Indexing/Indexing.csproj Indexing/
COPY Intake/Intake.csproj Intake/
RUN dotnet restore Intake/Intake.csproj
COPY Indexing/ Indexing/
COPY Intake/ Intake/
RUN dotnet publish Intake/Intake.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/runtime:10.0
WORKDIR /app
COPY --from=build /app .
USER app
# Brug: Intake [--udlevering <navn>] <mappe> ... | --status | --genoptag | --count | --reset
ENTRYPOINT ["dotnet", "Intake.dll"]
