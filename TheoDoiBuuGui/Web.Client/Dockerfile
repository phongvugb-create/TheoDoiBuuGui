FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY Web.Client/Web.Client.csproj Web.Client/
RUN dotnet restore Web.Client/Web.Client.csproj

COPY Web.Client/ Web.Client/
RUN dotnet publish Web.Client/Web.Client.csproj -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
EXPOSE 8080
ENV ASPNETCORE_URLS=http://+:8080
COPY --from=build /app/publish .
ENTRYPOINT ["dotnet", "Web.Client.dll"]
