# syntax=docker/dockerfile:1

# 前兩階段的產物與 CPU 架構無關，固定在建置機器的原生架構執行，
# 產生多架構 image 時就不需要模擬。

# 1. 建置前端
FROM --platform=$BUILDPLATFORM node:22-slim AS client
WORKDIR /src
COPY client/package.json client/package-lock.json ./
RUN npm ci
COPY client/ ./
# 顯示在首頁的版本號，由 CI 傳入；沒有傳入時顯示「開發版」。
ARG APP_VERSION=
ENV VITE_APP_VERSION=$APP_VERSION
RUN npm run build

# 2. 發佈後端
FROM --platform=$BUILDPLATFORM mcr.microsoft.com/dotnet/sdk:10.0 AS server
WORKDIR /src
COPY Server/Server.csproj ./
RUN dotnet restore
COPY Server/ ./
RUN dotnet publish --no-restore -c Release -o /app -p:UseAppHost=false

# 3. 執行環境：只包含 ASP.NET Core runtime、後端與前端靜態檔案
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
LABEL org.opencontainers.image.source="https://github.com/L-Law1iet/GuessName" \
      org.opencontainers.image.description="多人連線的猜名字派對遊戲" \
      org.opencontainers.image.licenses="MIT"
WORKDIR /app
COPY --from=server /app ./
COPY --from=client /src/dist ./wwwroot
# 基底映像內建的非 root 使用者，預設監聽 8080
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "Server.dll"]
