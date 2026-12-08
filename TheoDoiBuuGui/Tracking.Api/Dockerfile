FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY TheoDoiBuuGui.Shared/TheoDoiBuuGui.Shared.csproj TheoDoiBuuGui.Shared/
COPY Tracking.Api/Tracking.Api.csproj Tracking.Api/
RUN dotnet restore Tracking.Api/Tracking.Api.csproj

COPY TheoDoiBuuGui.Shared/ TheoDoiBuuGui.Shared/
COPY Tracking.Api/ Tracking.Api/
RUN dotnet publish Tracking.Api/Tracking.Api.csproj -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
EXPOSE 8080
ENV ASPNETCORE_URLS=http://+:8080
COPY --from=build /app/publish .
ENTRYPOINT ["dotnet", "Tracking.Api.dll"]
