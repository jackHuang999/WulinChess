#!/bin/bash
set -e

echo "=== 棋盤論劍闖江湖 - 建置腳本 ==="

echo ""
echo "[1/3] 編譯 Angular 前端..."
cd frontend
npm run build
cd ..

echo ""
echo "[2/3] 發布後端..."
# 清掉上次的網頁檔，避免舊檔一直累積
rm -rf publish/wwwroot
dotnet publish backend/WulinChess.Api/WulinChess.Api.csproj \
  -c Release \
  -r linux-x64 \
  --self-contained true \
  -p:PublishSingleFile=true \
  -o ./publish

echo ""
echo "[3/3] 完成！"
echo "執行：./publish/WulinChess.Api"
echo "開啟瀏覽器輸入 http://localhost:5000"
