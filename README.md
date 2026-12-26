<div align="center">

# Epic2Steam

**把 Epic 游戏库一键同步到 Steam**

已安装、未下载的游戏都会出现在 Steam 列表里。<br>
有官方中文名时优先显示中文，并自动写入 Epic 封面。

[功能](#功能) · [快速开始](#快速开始) · [配置说明](#配置说明) · [常见问题](#常见问题)

</div>

---

## 功能

| 能力 | 说明 |
| --- | --- |
| 一键导入 | 读取本机 Epic 库，写入 Steam 非 Steam 游戏快捷方式 |
| 未下载也显示 | 不只导入已安装游戏，账号里已拥有的游戏也会出现在 Steam |
| 中文标题优先 | Epic 提供官方中文名时使用中文，否则保留英文原名 |
| Epic 封面 | 使用 Epic 自己的竖图、横图和 Logo，不需要 SteamGridDB |
| 路径可改 | Steam 目录、Epic 启动器、Epic 数据目录都可以手动选择 |
| EPIC 分类 | 导入后可自动把这些游戏放进 Steam 的 `EPIC` 分类 |
| 未下载显示暗色 | Steam 打开后，持续把未下载的 Epic 游戏标成未安装 |
| 自动识别新版启动器 | 支持当前按用户安装的 Epic Games Launcher |

从 Steam 启动游戏时，会通过 Epic 打开。未下载的游戏会进入 Epic 安装流程。

Steam 启动后，工具会自动把未下载的 Epic 游戏标成未安装。已下载的游戏在列表里是亮色，未下载的是暗色；筛选“已本地安装”时，未下载的 Epic 游戏不会出现。这个标记只在 Steam 运行期间有效，所以监视程序会随 Windows 登录自动启动。

---

## 快速开始

### 环境要求

- Windows 10 / 11
- 已安装并登录 [Epic Games Launcher](https://store.epicgames.com/)
- 已安装 [Steam](https://store.steampowered.com/)
- 运行已发布程序时需要 [.NET 8 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/8.0)

### 使用步骤

1. 先打开一次 Epic Games Launcher，确保游戏库已经同步到本地。
2. 双击 `启动.bat`，或运行 `publish\Epic2Steam.exe`。
3. 确认下面三项路径，不对就点 **浏览** 手动选择：
   - Steam 目录
   - Epic 启动器
   - Epic 数据目录
4. 选择要写入的 Steam 账号。
5. 点击 **一键导入到 Steam**。

导入时工具会暂时关闭 Steam，写完后再重新打开。完成后到 Steam 库里就能看到 Epic 游戏。

---

## 配置说明

程序会自动检测路径，并保存到运行目录下的 `config.json`。下次打开会自动带出。

| 配置项 | 默认行为 | 说明 |
| --- | --- | --- |
| Steam 目录 | 自动检测 | 需要包含 `steam.exe` |
| Epic 启动器 | 自动检测 | 新版默认在 `%LOCALAPPDATA%\Epic Games\Launcher\EpicGamesLauncher.exe` |
| Epic 数据目录 | 自动检测 | 新版默认在 `%LOCALAPPDATA%\com.epicgames.eglv2` |
| Steam 账号 | 当前登录账号 | 多账号时可手动切换 |
| 导入未下载的 Epic 游戏 | 开启 | 关闭后只导入本机已安装游戏 |
| 使用 Epic 封面图 | 开启 | 写入 Steam 的 `userdata\<账号>\config\grid` |
| 有中文标题时优先使用中文 | 开启 | 没有中文名时继续使用英文 |
| 导入后放入 Steam 的 EPIC 分类 | 开启 | 勾选后会创建或更新 `EPIC` 分类，并把本次导入的游戏放进去 |
| 导入后重新打开 Steam | 开启 | 方便马上在库里查看结果 |
| 未下载游戏显示为暗色 | 开启 | Steam 打开后持续标记，已下载亮色，未下载暗色 |

也可以用命令行直接导入：

```powershell
.\publish\Epic2Steam.exe --import
```

---

## 从源码构建

需要安装 [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)。

```powershell
dotnet publish .\Epic2Steam.csproj -c Release -o .\publish
```

生成后运行：

```powershell
.\publish\Epic2Steam.exe
```

---

## 项目结构

```text
epic2steam
├─ MainForm.cs              图形界面
├─ ImportService.cs         导入流程
├─ EpicLibrary.cs           读取 Epic 游戏库
├─ ChineseTitleService.cs   获取中文标题
├─ ArtworkService.cs        写入封面
├─ SteamShortcuts.cs        读写 Steam 快捷方式
├─ PathDetector.cs          自动检测路径
├─ 启动.bat                 一键打开工具
└─ 使用说明.txt             简要说明
```

---

## 常见问题

**Steam 里没有出现游戏？**  
先确认 Epic 已经登录，并且打开过游戏库。然后重新检测路径，再导入一次。导入完成后需要等 Steam 重新启动。

**为什么有的游戏还是英文名？**  
只有 Epic 提供了官方中文标题时才会改成中文。商店页仍显示英文原名的游戏，会继续使用英文。

**会改动我自己加的 Steam 快捷方式吗？**  
不会。工具只会替换它自己写入的 Epic 快捷方式，并在导入前备份原来的 `shortcuts.vdf`。

**封面没有显示？**  
确认勾选了“使用 Epic 封面图”，并且导入时网络可以访问 Epic 的图片地址。Steam 重启后封面才会刷新。

**支持旧版 Epic 启动器吗？**  
当前版本按新版启动器的本地库来读取。如果自动检测失败，请手动选择 Epic 数据目录。

---

## 说明

- 本工具只创建 Steam 快捷方式，不会下载、移动或修改游戏文件。
- 启动游戏仍然依赖 Epic Games Launcher。
- DLC、原声、画集、编辑器这类条目不会导入。
