FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY src/backend/EMS.Domain/EMS.Domain.csproj src/backend/EMS.Domain/
COPY src/backend/EMS.Application/EMS.Application.csproj src/backend/EMS.Application/
COPY src/backend/EMS.Infrastructure/EMS.Infrastructure.csproj src/backend/EMS.Infrastructure/
COPY src/backend/EMS.API/EMS.API.csproj src/backend/EMS.API/
RUN dotnet restore src/backend/EMS.API/EMS.API.csproj

COPY src/backend/ src/backend/
RUN dotnet publish src/backend/EMS.API/EMS.API.csproj -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app

RUN mkdir -p /app/data /app/logs && chown -R app:app /app
USER app

COPY --from=build --chown=app:app /app/publish .

ENV ASPNETCORE_URLS=http://+:8080
ENV ASPNETCORE_ENVIRONMENT=Production
ENV ConnectionStrings__DefaultConnection="Data Source=/app/data/ems.db"

EXPOSE 8080

ENTRYPOINT ["dotnet", "EMS.API.dll"]
