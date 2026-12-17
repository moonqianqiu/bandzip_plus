<p align="center">
  <img src="docs/images/app-icon.png" width="96" alt="BandizipPlus 图标" />
</p>

<h1 align="center">BandizipPlus</h1>

<p align="center">让 Bandizip 的主密码变得「无感」：弹窗时自动触发 Windows Hello（指纹 / 人脸 / PIN），验证通过后自动填入主密码并点击「确定」。</p>

<p align="center">
  <a href="https://github.com/moonqianqiu/bandzip_plus/actions/workflows/ci.yml"><img src="https://github.com/moonqianqiu/bandzip_plus/actions/workflows/ci.yml/badge.svg?branch=main" alt="CI" /></a>
  <a href="https://github.com/moonqianqiu/bandzip_plus/releases/latest"><img src="https://img.shields.io/github/v/release/moonqianqiu/bandzip_plus?display_name=tag&sort=semver" alt="Latest Release" /></a>
  <a href="https://github.com/moonqianqiu/bandzip_plus/releases"><img src="https://img.shields.io/github/downloads/moonqianqiu/bandzip_plus/total" alt="Downloads" /></a>
  <a href="LICENSE"><img src="https://img.shields.io/github/license/moonqianqiu/bandzip_plus" alt="License: MPL-2.0" /></a>
  <img src="https://img.shields.io/badge/Windows-10%20%2F%2011-0078D6?logo=windows&logoColor=white" alt="Windows 10 / 11" />
  <img src="https://img.shields.io/badge/.NET-10-512BD4?logo=dotnet&logoColor=white" alt=".NET 10" />
</p>

- 无托盘、无热键；后台静默运行，设置窗口关闭后继续驻留
- 设置窗口使用 .NET 10 WPF 内置 Fluent 主题，分为「主密码」和「设置」两页；外观支持跟随系统 / 浅色 / 深色
- 开机自启在「设置」页通过按钮手动设置或移除（`HKCU\Software\Microsoft\Windows\CurrentVersion\Run`）
- 主密码由 Windows Hello 保护的 RSA 密钥加密保存（CNG `Microsoft Passport Key Storage Provider`），解密时系统强制做 Hello 手势
- 可选「解锁后 N 分钟内免 Hello」内存缓存（超时 / 锁屏清零）
- 日志默认上限 512 KB（超限保留最近一半），可选日志级别（详细 / 普通 / 仅警告和错误 / 仅错误）；不记录明文主密码或密钥（CRC 校验值等细节仅在「详细」级别记录）

## 界面预览

| 主密码页（浅色） | 设置页（浅色） |
| --- | --- |
| ![主密码页（浅色）](docs/images/light-main.png) | ![设置页（浅色）](docs/images/light-settings.png) |
| **主密码页（深色）** | **设置页（深色）** |
| ![主密码页（深色）](docs/images/dark-main.png) | ![设置页（深色）](docs/images/dark-settings.png) |

## 工作原理

1. 通过 `SetWinEventHook` 监听窗口创建 / 显示事件，识别属于 `Bandizip.exe` 的主密码对话框（`#32770` + 控件 ID `0x5ba`）。
2. 命中后调用 `NCryptDecrypt`，系统自动弹出 Windows Hello；把 Hello 提示挂到 Bandizip 对话框上。
3. 成功后 `WM_SETTEXT` 填入主密码给控件 `0x5ba`，再 `BM_CLICK` 点击「确定」。
4. 取消或失败时什么都不做，不会重复骚扰；对话框留在原地可手动输入。

首次配置时用逆向出的 CRC32 公式校验主密码是否与 Bandizip 注册表数据一致，详见 [docs/reverse-engineering.md](docs/reverse-engineering.md)。

## 下载与发布

前往 [Releases](https://github.com/moonqianqiu/bandzip_plus/releases/latest) 下载最新版本：

- `BandizipPlus-<版本>-win-x64-framework-dependent.zip`：框架依赖单文件包，体积小，需要本机安装 .NET 10 Desktop Runtime
- `BandizipPlus-<版本>-win-x64-self-contained.zip`：自包含单文件包，解压即用，无需安装 .NET 运行时
- `SHA256SUMS.txt`：压缩包 SHA-256 校验值

## 环境要求

- Windows 10 / 11，已设置 Windows Hello（PIN / 指纹 / 人脸）
- Bandizip 已设置主密码并保存过密码（分析基于 Build 94496）
- 运行时：.NET 10 Desktop Runtime（使用框架依赖包时需要；开发需要 .NET 10 SDK）

## 构建

```powershell
dotnet build src/BandizipPlus/BandizipPlus.csproj -c Release

# 框架依赖的单文件发布（体积小，需要本机装有 .NET 10 Desktop Runtime）
dotnet publish src/BandizipPlus/BandizipPlus.csproj -c Release -r win-x64 -p:SelfContained=false -p:PublishSingleFile=true -o artifacts/publish
```

编译产物统一输出到仓库根目录的 `artifacts/`（由 `Directory.Build.props` 的 `ArtifactsPath` 指定），与 `src/` 源码分开；`artifacts/` 已加入 `.gitignore`。

## 发布流程

CI 会在推送到 `main` 和提交 Pull Request 时自动执行构建、格式检查、测试与单文件发布冒烟验证。

发版时更新 `src/BandizipPlus/BandizipPlus.csproj` 中的 `<Version>` 并提交，然后创建并推送对应的 `v*` 标签（例如 `v0.1.0`）。Release 工作流会校验标签与项目版本一致，运行测试后自动创建 GitHub Release，并上传上述两个单文件压缩包及 `SHA256SUMS.txt`。

## 测试

测试工程不依赖额外 NuGet 包，直接运行控制台测试程序（失败时返回非零退出码）：

```powershell
dotnet run --project tests/BandizipPlus.Tests/BandizipPlus.Tests.csproj -c Release
```

## 使用

1. 运行 `BandizipPlus.exe` 打开设置窗口。
2. 在「主密码」页输入 Bandizip 的主密码两次 →「校验并保存」。
3. 可以点「测试 Hello 解锁」验证；在「设置」页按需调整缓存分钟数、日志上限与级别、外观主题，并通过按钮设置或移除开机自启。
4. 之后打开 Bandizip 密码管理器，弹出主密码对话框时按一下 Windows Hello 即可。

绿色版，所有数据都写在 `BandizipPlus.exe` 所在目录（不写 `%LOCALAPPDATA%`，该目录需要有写权限）：

- `secret.bin`：Hello 密钥加密后的主密码
- `settings.json`：设置
- `log.txt`：运行日志（大小上限与级别可在「设置」页调整）

关闭设置窗口不会退出程序；要退出请在设置窗口点「退出程序」。

## 已知限制

- 依赖 Bandizip Build 94496 的对话框结构与密码管理器格式；Bandizip 升级后若失效会安全跳过，需要重新适配。
- 在 Bandizip 中修改主密码后，需要在设置里重新录入。
- Bandizip 解锁后本身会在进程内存中保留主密码，本工具不改变这一点。
- 同一用户会话内的恶意程序理论上可绕过「Hello 是 UI 门」的部分，本工具的目标是防误用与离线窃取，不防本机同用户木马。

## 许可证

[MPL-2.0](LICENSE)