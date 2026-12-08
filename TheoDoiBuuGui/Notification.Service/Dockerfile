FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY TheoDoiBuuGui.Shared/TheoDoiBuuGui.Shared.csproj TheoDoiBuuGui.Shared/
COPY Notification.Service/Notification.Service.csproj Notification.Service/
RUN dotnet restore Notification.Service/Notification.Service.csproj

COPY TheoDoiBuuGui.Shared/ TheoDoiBuuGui.Shared/
COPY Notification.Service/ Notification.Service/
RUN dotnet publish Notification.Service/Notification.Service.csproj -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
EXPOSE 8080
ENV ASPNETCORE_URLS=http://+:8080
COPY --from=build /app/publish .
ENTRYPOINT ["dotnet", "Notification.Service.dll"]
