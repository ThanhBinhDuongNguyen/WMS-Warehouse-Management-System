FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY NexusOms.WmsRma.Api/NexusOms.WmsRma.Api.csproj NexusOms.WmsRma.Api/
RUN dotnet restore NexusOms.WmsRma.Api/NexusOms.WmsRma.Api.csproj
COPY . .
RUN dotnet publish NexusOms.WmsRma.Api/NexusOms.WmsRma.Api.csproj --no-restore -c Release -o /out

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
ENV ASPNETCORE_HTTP_PORTS=8080 ConnectionStrings__WmsDb="Data Source=/app/data/wms-rma.db"
COPY --from=build /out ./
RUN mkdir -p /app/data && chown app:app /app/data
USER $APP_UID
ENV HOME=/app/data
EXPOSE 8080
ENTRYPOINT ["dotnet", "NexusOms.WmsRma.Api.dll"]
