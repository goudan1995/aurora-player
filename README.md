# Aurora Player

一款面向 iOS 的本地 + 在线音乐播放器：本地曲库有质感，在线部分通过**用户自行导入的洛雪音源脚本**取址播放。App 本身不内置任何音源、不内置任何版权曲库。

技术栈：**.NET 10 (LTS) / C# 14 / .NET MAUI**，目标框架 `net10.0-ios`。

---

## 一、重要前置说明（务必先读）

| 事项 | 说明 |
|------|------|
| **没有 Mac 也能编译** | 用 GitHub Actions 的免费 macOS 云主机编译，零 Apple 开发者账号。见 [无 Mac 编译安装指南](docs/无Mac编译安装指南.md)。 |
| **编译未在本机验证** | 当前源码在 Windows 编写，本机无 .NET SDK，未经编译。首次云端编译若失败，多为配置问题，按日志修即可。 |
| **分发方式** | 因涉及音源脚本，不走 App Store（几乎必然被拒）。采用**侧载/自签**：Sideloadly / AltStore / SideStore，用免费 Apple ID 签名（7 天有效，可续签）。 |
| **合法合规** | App 不内置可播放音源、不内置版权内容。音源脚本、歌单解析接口全部由用户自行导入/配置。请仅在合法授权范围内使用。 |
| **无法真机验证的部分** | JavaScriptCore P/Invoke 绑定、MediaElement 后台播放、iOS 文件选择器，需真机联调（见第六节）。 |

---

## 二、架构

五层分离，音源引擎独立，换音源不动 UI / 播放核心：

```
表现层   MAUI 自绘页面（资料库/歌单/发现/音源/播放）+ 浅色深色主题
   ↓
应用层   曲库扫描、歌单导入、推荐聚合、播放队列
   ↓
音源引擎 lx 事件协议 + JavaScriptCore 沙箱 + 多渠道回落  ← 核心
   ↓
播放层   CommunityToolkit MediaElement → AVPlayer，后台播放/锁屏控制
   ↓
数据层   SQLite（曲目/歌单/音源元数据）+ 本地音频/封面/歌词文件
```

关键设计：

- **音源沙箱**：每个脚本一个独立 `JSGlobalContextRef`，注入 `lx` shim（`on/send/request/utils/EVENT_NAMES/currentScriptInfo`）。
- **同步桥接**：`lx.request` 经 P/Invoke 桥接到 C# 同步 HTTP；引擎整体运行在后台串行线程（`SemaphoreSlim`），避免阻塞 UI 与 Promise 时序竞态。
- **多渠道回落**：在线曲目取址时按脚本优先级逐个尝试，单源失败静默切下一个。
- **直链缓存**：短时缓存播放地址，减少重复解析。

目录结构：

```
AuroraPlayer/
├── Models/           领域模型（Track/Playlist/SourceScript/SearchResult）
├── Data/             SQLite 数据库与仓储
├── Services/         播放、扫描、歌单导入、推荐
├── Sources/          音源引擎（JavaScriptCore 绑定/沙箱/编排）
├── ViewModels/       MVVM（CommunityToolkit.Mvvm）
├── Views/            页面 XAML
├── Resources/        图标/主题/字体
├── Platforms/iOS/    AppDelegate/Info.plist/Entitlements
├── build/            macOS 本地构建脚本（有 Mac 时用）
├── .github/workflows/ 云端编译 IPA（无 Mac 时用，零 Apple 账号）
└── docs/             无 Mac 编译安装指南
```

---

## 三、编译（两条路，任选其一）

### 路线 A：没有 Mac（推荐）

把源码上传到 GitHub，仓库已自带 `.github/workflows/build-ios.yml`，云端自动编译出 IPA，下载后用 Sideloadly 签名安装。

**完整逐步操作见 [docs/无Mac编译安装指南.md](docs/无Mac编译安装指南.md)**。摘要：

1. 源码 push 到 GitHub 仓库（Public 更省心）；
2. 仓库 **Actions** 页 → 选 `Build iOS IPA` → **Run workflow**；
3. 跑完后从 Artifacts 下载 `AuroraPlayer-IPA`，解压得到 `.ipa`；
4. Windows 装 Sideloadly（+ Apple 官网版 iTunes 驱动），填免费 Apple ID，拖入 IPA，点 Start；
5. 手机上「设置 → 通用 → VPN与设备管理」信任开发者，即可打开；
6. 7 天到期后用 SideStore / AltStore 续签（SideStore 可在手机上自助续，免插线）。

### 路线 B：有 Mac（本地编译）

```bash
cd AuroraPlayer/build
chmod +x build-ios.sh
./build-ios.sh
```

或手动：

```bash
dotnet workload restore ../AuroraPlayer/AuroraPlayer.csproj
dotnet publish ../AuroraPlayer/AuroraPlayer.csproj \
  -c Release -f net10.0-ios -r ios-arm64 --self-contained \
  -o ../artifacts
```

产物在 `artifacts/`，用 AltStore / Sideloadly 安装，或 Xcode 选设备 Run。

> 字体：请把 `Resources/Fonts/README.md` 里列出的三个 ttf 放进去；或删掉 `MauiProgram.cs` 的字体注册与 XAML 里的 `FontFamily`，改用系统字体。

---

## 四、导入音源（用户自担来源与合规责任）

1. 打开「音源」页。
2. 两种方式：
   - 粘贴脚本 URL（GitHub Raw / jsDelivr / 自建托管）→ 从链接导入；
   - 直接粘贴 `.js` 脚本正文 → 从文本导入。
3. App 解析头部 `@name @version` 等元数据，在沙箱中执行脚本，捕获 `inited` 事件声明的能力。
4. 初始化成功的脚本自动启用；失败的可在列表里查看状态、切换、刷新或删除。

脚本兼容性：遵循 [LX Music 自定义源规范](https://lxmusic.toside.cn/desktop/custom-source)。已桥接 `request / on / send / EVENT_NAMES / currentScriptInfo` 与 `utils.crypto`（md5/aes/randomBytes/rsa/inflateRaw）。

---

## 五、歌单接口约定

App 不内置音乐平台解析接口。若要让「导入歌单」真正拉到曲目，请在你的自建服务上实现：

```
GET {apiBaseUrl}/playlist?url={URL编码的分享链接}
```

返回：

```json
{
  "name": "歌单名",
  "description": "简介",
  "tracks": [
    { "title": "曲名", "artist": "歌手", "album": "专辑",
      "songmid": "平台内ID", "platform": "wy|tx|kg|kw|mg", "picUrl": "封面" }
  ]
}
```

不配置接口时，导入分享链接会创建空歌单占位，之后播放由音源按名取址。

---

## 六、需在 Mac 上联调/验证的点

0. **包版本**：`CommunityToolkit.Maui` 已锁定 `16.0.0`（.NET 10 兼容；14.x–16.x 均可，18.x 对应 .NET 11 勿用）。若 16.x 的 `UseMauiCommunityToolkit()` 不再自动注册 MediaElement，按编译提示补 `UseMauiCommunityToolkitMediaElement()` 或查阅对应版本文档。
1. **JavaScriptCore P/Invoke**：`Sources/JavaScriptCoreBindings.cs` 用 `__Internal` 解析符号，csproj 已加 `-framework JavaScriptCore`。若符号解析失败，改用 `/System/Library/Frameworks/JavaScriptCore.framework/JavaScriptCore`。
2. **Promise microtask**：`LxJsRuntime.CallHandler` 在调用后主动 evaluate 一个 `Promise.resolve()` 锚点 drain microtask。个别脚本若仍取不到值，可在 `CallHandler` 里增加 drain 次数或引入 `setTimeout` 桥接。
3. **后台播放**：`PlayerPage.OnDisappearing` 会 `Attach(null)`，AVPlayer 会话应继续播放；锁屏信息（MPNowPlayingInfoCenter）尚未实现，可后续补。
4. **Crypto 覆盖**：`CryptoBridge` 覆盖主流 AES-CBC/md5；netease 特殊 RSA 拼接需在脚本侧处理倒序。
5. **文件夹导入**：当前仅支持多选文件导入；文件夹导入需接 `UIDocumentPickerViewController`（iOS 15+）。

---

## 七、合规声明

本项目为技术演示，仅展示如何构建一款兼容洛雪音源协议的播放器架构。作者不提供、不内置任何音源脚本或音乐平台解析服务。使用者应确保：仅在自己拥有合法权利或平台授权的范围内使用；不得用于侵犯他人著作权或规避技术保护措施。由此产生的任何法律责任由使用者自行承担。
