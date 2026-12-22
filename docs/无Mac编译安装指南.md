# 没有 Mac，怎么把 Aurora Player 装进 iPhone

一句话结论：**编译交给 GitHub 的免费云主机，安装交给 Windows 上的免费工具，全程不用 Mac，也不用花 99 美元买开发者账号。**

这套方法装出来的 App 用**你自己的免费 Apple ID 签名**，和 App Store 的 App 用起来没区别。代价是免费签名 7 天过期，到期重签一次即可（下面第 5 节讲怎么省事）。

---

## 开始前，准备三样东西

| 准备项 | 说明 |
| --- | --- |
| 一个 GitHub 账号 | 免费注册即可。用来放源码、跑云端编译。公开仓库免费额度无限用。 |
| 一个 Apple ID | 强烈建议**专门注册一个新的**，不要用你的主力账号（iCloud、App Store 那个）。签名只是借用它的身份，新号最干净。 |
| 一根数据线 | 用来把手机连到 Windows 电脑。 |

> 提醒：这套流程只适合给自己用。不要拿它分发给别人，也不要用它规避任何付费。

---

## 第 1 步：把源码传到 GitHub

1. 打开 GitHub，点右上角 **+ → New repository**，仓库名随便（比如 `aurora-player`），选 **Public**（私有仓库也行，但公开仓库的 Actions 免费额度更宽松），点创建。
2. 在这个 Windows 电脑上，进入工程目录：

   ```bat
   cd C:\Users\Administrator\WorkBuddy\2026-12-22-09-10-18\AuroraPlayer
   git init
   git add .
   git commit -m "Aurora Player initial"
   git remote add origin https://github.com/你的用户名/aurora-player.git
   git branch -M main
   git push -u origin main
   ```

   > 没装 git？先装 [Git for Windows](https://gitforwindows.org/)。上面的「你的用户名」换成你自己的。

3. 源码里已经带好了 `.github/workflows/build-ios.yml`，push 上去后 GitHub 会自动识别。

---

## 第 2 步：云端编译，拿到 IPA

1. 打开你的仓库网页，点顶部的 **Actions** 标签。
2. 左侧选 **Build iOS IPA (no Mac, no Apple account)**，点右侧 **Run workflow → Run workflow**。
3. 等 5–15 分钟（首次会装环境，慢一些）。跑完点进这次记录，页面底部 **Artifacts** 里有一个 **AuroraPlayer-IPA**，点它下载，得到一个 zip。
4. 解压 zip，里面有 `AuroraPlayer.ipa` 和 `.sha256` 校验文件。

> 如果这一步显示红色失败：点进去看日志，把报错内容发给我。最常见的两个原因是 .NET 10 workload 版本与 Xcode 不匹配、或自签证书步骤在 runner 上行为有差异——都属于几行配置就能修的问题。

---

## 第 3 步：在 Windows 上装 Sideloadly

1. 去 [sideloadly.io](https://sideloadly.io/) 下载 Windows 版，安装。
2. **关键前置**：Sideloadly 靠 iTunes 附带的设备驱动和手机通信。必须先装：
   - [Apple 官网版 iTunes](https://www.apple.com/cn/itunes/download/)（**不要**装 Microsoft Store 版，Store 版不带驱动）

   > 装完重启一次电脑，插上数据线，手机弹出「信任此电脑」时点信任并输密码。驱动装好后，资源管理器里能看到你的 iPhone。

---

## 第 4 步：签名并安装到手机

1. 打开 Sideloadly，手机会显示在 **iDevice** 框里。
2. 把第 2 步拿到的 `AuroraPlayer.ipa` 拖进 **IPA** 框。
3. 在 **Apple ID** 框里填你准备的那个专用 Apple ID 邮箱。
4. 点 **Start**，按提示输入该 Apple ID 的密码和两步验证码（会以短信/弹窗形式发到你注册时用的设备）。
5. 等 1–3 分钟，Sideloadly 签名并自动安装。看到 "Done" 就成了。

6. 手机上首次打开会提示「未受信任的企业级开发者」，去：
   **设置 → 通用 → VPN 与设备管理 → 你的 Apple ID → 信任**。

   回到桌面再打开，就能用了。

---

## 第 5 步：7 天到期怎么办（重要）

免费 Apple ID 签的 App **7 天后过期**，过期后打不开。三种续法，按省事程度排：

| 方式 | 做法 | 适合谁 |
| --- | --- | --- |
| **SideStore（推荐）** | 装一次后，手机上连 Wi-Fi 就能自助续签，**不用再插电脑、不用电脑常开**。设置略复杂，一次配置一劳永逸。 | 嫌每周插线烦的人 |
| AltStore | 电脑上常驻 AltServer，同一 Wi-Fi 下每 7 天自动续签。 | 家里电脑常开的人 |
| Sideloadly 手动 | 每周插一次数据线，重复第 4 步点 Start。数据不丢。 | 最省配置、图简单 |

> 免费账号的限制：同时最多装 3 个自签 App，每周大约能新建 10 个 App ID。我们的 App 只占 1 个名额，没压力。
>
> 如果哪天你愿意花 $99/年买 Apple 开发者账号，签名有效期变 1 年，且能走 TestFlight 分发，就不用折腾续签了。但纯自己用，免费方案足够。

---

## 关于「重签会不会让功能失效」

这是最常见的顾虑，直接说清楚：

- **后台播放、锁屏续播**：靠的是 `Info.plist` 里的 `UIBackgroundModes = audio`，**不是**需要付费账号的受限权限。重签不受影响。
- **本地音乐导入、文件共享、局域网传歌**：靠 `UIFileSharingEnabled` 等普通配置，重签不受影响。
- **App 的 entitlements**：本工程只有一个 `get-task-allow`，不含 App Group、推送、关联域名等受限权限。所以免费账号重签**不会**被剥离任何功能。

唯一会失效的是：如果你以后自己加了「推送通知」「Apple Watch」「共享容器」这类功能，那些才需要付费账号。当前版本不涉及。

---

## 编译失败 / 装不上，怎么排查

| 现象 | 大概率原因 | 处理 |
| --- | --- | --- |
| Actions 红色失败 | workload 与 Xcode 版本不匹配 | 看日志，发我报错 |
| Sideloadly 报 "Could not verify" | Apple ID 密码/验证码填错，或用了主力号异常 | 换专用新号重试 |
| 装完打开闪退 | 系统版本低于部署目标 | 本工程部署目标 iOS 15.0，确认手机系统 ≥ 15 |
| 7 天后打不开 | 正常，签名过期 | 按第 5 步续签 |

---

## 一句话总结

源码传 GitHub → Actions 云端编译出 IPA → 下载到 Windows → Sideloadly 用免费 Apple ID 签名装进手机 → 每周（或 SideStore 自动）续签。**全程不需要 Mac，也不需要买开发者账号。**
