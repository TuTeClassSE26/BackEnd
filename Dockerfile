# Multi-stage Dockerfile for TuteClass.API
FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src

COPY TuteClass.sln ./
COPY src/TuteClass.Domain/TuteClass.Domain.csproj src/TuteClass.Domain/
COPY src/TuteClass.Application/TuteClass.Application.csproj src/TuteClass.Application/
COPY src/TuteClass.Infrastructure/TuteClass.Infrastructure.csproj src/TuteClass.Infrastructure/
COPY src/TuteClass.API/TuteClass.API.csproj src/TuteClass.API/

RUN dotnet restore src/TuteClass.API/TuteClass.API.csproj

COPY src/ src/
RUN dotnet publish src/TuteClass.API/TuteClass.API.csproj -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS final
WORKDIR /app
EXPOSE 8080
ENV ASPNETCORE_URLS=http://+:8080
COPY --from=build /app/publish .
ENTRYPOINT ["dotnet", "TuteClass.API.dll"]
