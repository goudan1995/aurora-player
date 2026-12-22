#!/usr/bin/env bash
# ============================================================
# Aurora Player —— macOS 端构建脚本
# 用途：在 Mac 上还原依赖、编译 iOS 真机包、可选自签侧载
# 前置：
#   - macOS + Xcode 16+
#   - .NET 10 SDK（含 MAUI workload）
#   - 已安装 curl / jq
# ============================================================
set -euo pipefail

APPLICATION_ID="cn.aurora.player"
PROJECT="../AuroraPlayer/AuroraPlayer.csproj"
OUTPUT_DIR="../artifacts"
CONFIG="${CONFIG:-Release}"

echo "==> 1/4 检查 .NET SDK"
dotnet --version

echo "==> 2/4 安装 MAUI workload（如未安装）"
dotnet workload restore "$PROJECT"

echo "==> 3/4 还原 NuGet"
dotnet restore "$PROJECT"

echo "==> 4/4 编译 iOS 真机包（Ad-Hoc 签名需提供证书与描述文件）"
mkdir -p "$OUTPUT_DIR"
dotnet publish "$PROJECT" \
  -c "$CONFIG" \
  -f net10.0-ios \
  -r ios-arm64 \
  --self-contained \
  -p:CodesignKey="${CODESIGN_KEY:-iPhone Developer}" \
  -p:CodesignProvision="${CODESIGN_PROVISION:-Automatic}" \
  -o "$OUTPUT_DIR"

echo "构建完成，产物目录：$OUTPUT_DIR"
echo "提示：真机安装请用 AltStore / Sideloadly / 爱思助手 导入 .ipa，"
echo "      或在 Xcode 中选设备直接 Run。"
