# =========================
# Build
# =========================

FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src

COPY TuteClass.sln ./

COPY src/TuteClass.Domain/TuteClass.Domain.csproj src/TuteClass.Domain/
COPY src/TuteClass.Application/TuteClass.Application.csproj src/TuteClass.Application/
COPY src/TuteClass.Infrastructure/TuteClass.Infrastructure.csproj src/TuteClass.Infrastructure/
COPY src/TuteClass.API/TuteClass.API.csproj src/TuteClass.API/

COPY tests/TuteClass.Application.UnitTests/TuteClass.Application.UnitTests.csproj \
     tests/TuteClass.Application.UnitTests/

RUN dotnet restore TuteClass.sln

COPY src/ src/
COPY tests/ tests/


# =========================
# Test
# =========================

FROM build AS test

RUN dotnet test \
    tests/TuteClass.Application.UnitTests/TuteClass.Application.UnitTests.csproj \
    -c Release \
    --no-restore


# =========================
# Publish
# =========================

FROM build AS publish

RUN dotnet publish \
    src/TuteClass.API/TuteClass.API.csproj \
    -c Release \
    -o /app/publish \
    --no-restore


# =========================
# Runtime
# =========================

FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS final

WORKDIR /app

EXPOSE 8080

ENV ASPNETCORE_URLS=http://+:8080

COPY --from=publish /app/publish .

ENTRYPOINT ["dotnet", "TuteClass.API.dll"]