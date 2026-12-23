FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
ARG BuildConfig=Release
# The pipeline publishes first and builds the image from that output, so the image holds no SDK.
COPY src/Loom.Mcp.Host/bin/${BuildConfig}/net10.0/publish/ .
# The port comes from "Urls" in appsettings.Production.json, which outranks ASPNETCORE_HTTP_PORTS.
EXPOSE 80
ENTRYPOINT ["dotnet", "Loom.Mcp.Host.dll"]
