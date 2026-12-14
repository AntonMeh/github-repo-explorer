FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY GitHubRepoExplorer.sln ./
COPY src/GitHubRepoExplorer/GitHubRepoExplorer.csproj src/GitHubRepoExplorer/
COPY tests/GitHubRepoExplorer.Tests/GitHubRepoExplorer.Tests.csproj tests/GitHubRepoExplorer.Tests/

RUN dotnet restore

COPY . .
RUN dotnet publish src/GitHubRepoExplorer/GitHubRepoExplorer.csproj -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/runtime:10.0 AS final
WORKDIR /app

RUN mkdir -p /app/data
COPY --from=build /app/publish ./

ENV APP_URL=http://+:8080/
ENV DB_PATH=/app/data/app.db

EXPOSE 8080
ENTRYPOINT ["dotnet", "GitHubRepoExplorer.dll"]
