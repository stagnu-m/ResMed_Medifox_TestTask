FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY UserManagement.sln ./
COPY src/UserManagement.Api/UserManagement.Api.csproj src/UserManagement.Api/
RUN dotnet restore src/UserManagement.Api/UserManagement.Api.csproj

COPY src/UserManagement.Api/ src/UserManagement.Api/
RUN dotnet publish src/UserManagement.Api/UserManagement.Api.csproj \
    -c Release \
    -o /app/publish \
    --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app

RUN mkdir -p /app/App_Data && chown -R $APP_UID:$APP_UID /app/App_Data
COPY --from=build /app/publish ./

USER $APP_UID
ENV ASPNETCORE_URLS=http://+:5080
EXPOSE 5080

ENTRYPOINT ["dotnet", "UserManagement.Api.dll"]
