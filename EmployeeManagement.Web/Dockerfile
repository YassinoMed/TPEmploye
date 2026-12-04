# syntax=docker/dockerfile:1
# ---------- build stage ----------
FROM mcr.microsoft.com/dotnet/sdk:7.0 AS build
WORKDIR /src

COPY EmployeeManagement.Models/EmployeeManagement.Models.csproj EmployeeManagement.Models/
COPY EmployeeManagement.Web/EmployeeManagement.Web.csproj EmployeeManagement.Web/
RUN dotnet restore EmployeeManagement.Web/EmployeeManagement.Web.csproj

COPY EmployeeManagement.Models/ EmployeeManagement.Models/
COPY EmployeeManagement.Web/ EmployeeManagement.Web/

WORKDIR /src/EmployeeManagement.Web
RUN dotnet publish EmployeeManagement.Web.csproj -c Release -o /app/publish

# ---------- runtime stage ----------
FROM nginx:1.25-alpine AS runtime

COPY EmployeeManagement.Web/nginx.conf /etc/nginx/conf.d/default.conf
COPY --from=build /app/publish/wwwroot /usr/share/nginx/html
COPY EmployeeManagement.Web/docker-entrypoint.d/40-embed-api-url.sh /docker-entrypoint.d/40-embed-api-url.sh
RUN chmod +x /docker-entrypoint.d/40-embed-api-url.sh

ENV API_BASE_URL=https://localhost:8443/

EXPOSE 80 443

HEALTHCHECK --interval=15s --timeout=5s --start-period=10s --retries=5 \
    CMD wget -q --no-check-certificate --spider https://localhost/ || exit 1

CMD ["nginx", "-g", "daemon off;"]
