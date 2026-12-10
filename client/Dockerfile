FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src

COPY ["client/Client.csproj", "client/"]
RUN dotnet restore "client/Client.csproj"

COPY . .
WORKDIR "/src/client"
RUN dotnet publish "Client.csproj" -c Release -o /app/publish

FROM mcr.microsoft.com/dotnet/runtime:8.0 AS final
WORKDIR /app
COPY --from=build /app/publish .
ENTRYPOINT ["dotnet", "Client.dll"]