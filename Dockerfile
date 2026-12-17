# DXF Görüntüleyici tek imaj: Angular arayüzü derlenip ASP.NET Core uygulamasının wwwroot klasöründen sunulur.
# Veriler (SQLite veritabanı, dosyalar, çizim önbelleği, SHX yazı tipleri) /data biriminde tutulur.
# Giriş olmadığından yalnızca yerel kullanım içindir:  docker build -t dxf-viewer . && docker run -p 127.0.0.1:8080:8080 -v dxf-viewer-data:/data dxf-viewer
FROM node:24-alpine AS ui
WORKDIR /src/frontend
COPY frontend/package.json frontend/package-lock.json ./
RUN npm ci
COPY frontend/ ./
# angular.json çıktısı: ../backend/src/DxfViewer.Api/wwwroot
RUN npx ng build

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
# Çözümleyici ve stil kuralları kökteki .editorconfig'tedir; derleme depodakiyle aynı kurallarla yapılır.
COPY .editorconfig ./
COPY backend/ ./backend/
RUN dotnet publish backend/src/DxfViewer.Api/DxfViewer.Api.csproj -c Release -o /app
COPY --from=ui /src/backend/src/DxfViewer.Api/wwwroot /app/wwwroot

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app ./
ENV ASPNETCORE_URLS=http://+:8080 \
    ConnectionStrings__DxfViewer="Data Source=/data/viewer.db" \
    Storage__LocalRoot=/data/files \
    Storage__CacheRoot=/data/cache \
    Storage__FontsRoot=/data/fonts
VOLUME ["/data"]
EXPOSE 8080
USER $APP_UID
ENTRYPOINT ["dotnet", "DxfViewer.Api.dll"]
