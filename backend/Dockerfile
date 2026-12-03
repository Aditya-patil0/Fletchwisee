FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src

# Copy project files first so restore is cached when only source changes.
COPY JobAlert.sln ./
COPY src/JobAlert.Api/JobAlert.Api.csproj src/JobAlert.Api/
COPY src/JobAlert.Core/JobAlert.Core.csproj src/JobAlert.Core/
COPY src/JobAlert.Infrastructure/JobAlert.Infrastructure.csproj src/JobAlert.Infrastructure/
COPY src/JobAlert.Workers/JobAlert.Workers.csproj src/JobAlert.Workers/
RUN dotnet restore src/JobAlert.Api/JobAlert.Api.csproj

COPY src/ src/
RUN dotnet publish src/JobAlert.Api/JobAlert.Api.csproj -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS runtime
WORKDIR /app
COPY --from=build /app/publish .
ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080
ENTRYPOINT ["dotnet", "JobAlert.Api.dll"]
