# syntax=docker/dockerfile:1

# 1. 建置前端
FROM node:22-slim AS client
WORKDIR /src
COPY client/package.json client/package-lock.json ./
RUN npm ci
COPY client/ ./
RUN npm run build

# 2. 發佈後端
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS server
WORKDIR /src
COPY Server/Server.csproj ./
RUN dotnet restore
COPY Server/ ./
RUN dotnet publish --no-restore -c Release -o /app -p:UseAppHost=false

# 3. 執行環境：只包含 ASP.NET Core runtime、後端與前端靜態檔案
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
COPY --from=server /app ./
COPY --from=client /src/dist ./wwwroot
# 基底映像內建的非 root 使用者，預設監聽 8080
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "Server.dll"]
