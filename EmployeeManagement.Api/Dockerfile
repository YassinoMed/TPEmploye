# syntax=docker/dockerfile:1
# ---------- build stage ----------
FROM mcr.microsoft.com/dotnet/sdk:7.0 AS build
WORKDIR /src

# Restore first so the layer is cached when only the sources change.
COPY EmployeeManagement.Models/EmployeeManagement.Models.csproj EmployeeManagement.Models/
COPY EmployeeManagement.Api/EmployeeManagement.Api.csproj EmployeeManagement.Api/
RUN dotnet restore EmployeeManagement.Api/EmployeeManagement.Api.csproj

COPY EmployeeManagement.Models/ EmployeeManagement.Models/
COPY EmployeeManagement.Api/ EmployeeManagement.Api/

WORKDIR /src/EmployeeManagement.Api
RUN dotnet publish EmployeeManagement.Api.csproj \
    -c Release \
    -o /app/publish \
    /p:UseAppHost=false

# ---------- runtime stage ----------
FROM mcr.microsoft.com/dotnet/aspnet:7.0 AS runtime
WORKDIR /app

# curl is used by the container health check.
RUN apt-get update \
    && apt-get install -y --no-install-recommends curl \
    && rm -rf /var/lib/apt/lists/*

COPY --from=build /app/publish .

RUN mkdir -p /app/data /app/wwwroot/uploads/employees /app/logs /app/certs

ENV ASPNETCORE_URLS=http://+:8080 \
    ASPNETCORE_ENVIRONMENT=Production \
    DOTNET_RUNNING_IN_CONTAINER=true \
    ConnectionStrings__DefaultConnection="Data Source=/app/data/employee_management.db"

# 8080 redirects to 8443, which serves the API over TLS.
EXPOSE 8080 8443

HEALTHCHECK --interval=15s --timeout=5s --start-period=25s --retries=10 \
    CMD curl -fsSk http://localhost:8080/health/live || exit 1

ENTRYPOINT ["dotnet", "EmployeeManagement.Api.dll"]
