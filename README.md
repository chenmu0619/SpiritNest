# 灵栖 Spirit Perch

版本 **0.1.0**。屏幕顶部的灵岛：收纳桌面快捷方式与网址，悬停展开，离开后收起。田字格打开栖巢，纵向看全部分组。

工程标识：`SpiritNest`（无空格）。产品名：灵栖 / Spirit Perch。

| 文档 | 内容 |
|------|------|
| [docs/DESIGN.md](docs/DESIGN.md) | 产品决策、数据、非目标 |
| [docs/INTERACTION.md](docs/INTERACTION.md) | 状态、手势、各表面行为 |
| [DESIGN_SYSTEM.md](DESIGN_SYSTEM.md) | 颜色、尺寸、动效 |

## 当前能力

- 单实例，托盘常驻。已有实例时再次启动不做任何事
- 主屏工作区顶部居中的灵岛：温度、双眼时分、天气；可切成极简细条
- 悬停展开灵岛：按分组切换的图标、搜索、天气。位置不可拖
- 栖巢：灵岛顶栏田字格打开，屏幕中间纵向列出已展示的分组，可折叠，单击与灵岛相同
- 设置分栏：通用、灵岛与栖巢（显示栖巢、每行个数、此电脑、回收站）、应用与分组（拖入收纳、添加网址、排序、删除时询问是否还原到原路径）、天气与搜索、关于
- 失效项变淡且不能启动
- 全屏时自动隐藏（可关）
- 安装包：`installer/SpiritNest.iss`，版本读取仓库根目录的 `version.txt`

## 运行

```powershell
$env:PATH = "$env:LOCALAPPDATA\Microsoft\dotnet;$env:PATH"
dotnet run --project src\SpiritNest.App\SpiritNest.App.csproj
```

日常编译输出在 `bin\`。发布到桌面快捷方式所用的 `run\` 时，用项目根目录的 `_pub.ps1`（先经命名管道优雅退出，再发布）。不要对正在运行的 `run\` 直接 `dotnet publish`，也不要强杀进程。

## 技术栈

C# + WPF（.NET 8），Windows 10 / 11。
