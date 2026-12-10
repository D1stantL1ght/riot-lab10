FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src

COPY ["server/Server.csproj", "Server/"]
RUN dotnet restore "Server/Server.csproj"

COPY . .
WORKDIR "/src/server"
RUN dotnet publish "Server.csproj" -c Release -o /app/publish

FROM mcr.microsoft.com/dotnet/runtime:8.0 AS final
WORKDIR /app
COPY --from=build /app/publish .
EXPOSE 8888
ENTRYPOINT ["dotnet", "Server.dll"]