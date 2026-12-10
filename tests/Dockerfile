FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src

COPY ["tests/tests.csproj", "tests/"]
COPY ["client/Client.csproj", "client/"]
COPY ["server/Server.csproj", "server/"]

RUN dotnet restore "tests/tests.csproj"

COPY . .
WORKDIR "/src/tests"
RUN dotnet build "tests.csproj" -c Release -o /app/build

FROM mcr.microsoft.com/dotnet/sdk:8.0 AS final
WORKDIR /app
COPY --from=build /app/build .
ENTRYPOINT ["dotnet", "test", "tests.dll", "--logger", "console;verbosity=detailed"]