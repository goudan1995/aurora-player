# 字体文件放置说明

`MauiProgram.cs` 注册了三个字体别名，你需要把对应的字体文件放到本目录：

| 文件 | 字体别名 | 用途 | 获取方式 |
|------|----------|------|----------|
| `OpenSans-Regular.ttf` | OpenSans | 拉丁字母/数字 | Google Fonts，免费 |
| `OpenSans-Semibold.ttf` | OpenSansSemibold | 拉丁粗体 | Google Fonts，免费 |
| `NotoSansSC-Regular.ttf` | NotoSansSC | 中文正文 | Google Fonts（思源黑体），SIL OFL 免费 |

> 由于字体是有版权的二进制资源，本工程不内嵌。请自行下载后放入本目录，
> 构建时 `MauiFont Include="Resources/Fonts/*.ttf"` 会自动打包。

如果你希望零配置，也可以删除 `ConfigureFonts` 中的注册，并把 `Styles.xaml`
里的 `FontFamily="NotoSansSC"` 去掉，改用系统字体（iOS 上是 SF Pro + 苹方，质感同样好）。
