FROM mcr.microsoft.com/dotnet/sdk:11.0 AS build
WORKDIR /src
COPY src/WarehousePro.Web/WarehousePro.Web.csproj src/WarehousePro.Web/
RUN dotnet restore src/WarehousePro.Web/WarehousePro.Web.csproj
COPY src/WarehousePro.Web src/WarehousePro.Web
RUN dotnet publish src/WarehousePro.Web/WarehousePro.Web.csproj -c Release -o /out

FROM mcr.microsoft.com/dotnet/aspnet:11.0
WORKDIR /app
COPY --from=build /out .
ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080
ENTRYPOINT ["dotnet", "WarehousePro.Web.dll"]
