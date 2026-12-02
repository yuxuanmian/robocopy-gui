# Robocopy GUI

Robocopy GUI 是一个 Windows 文件和文件夹复制工具，使用 C#、.NET 10 和 WPF 构建。实际复制由 Windows 自带的 `robocopy.exe` 执行。程序按需启动，关闭窗口后退出。

## 功能

- 将源目录的内容复制到目标目录，包括空子目录。
- 默认使用 8 线程复制，可在任务进行中取消。
- 默认跳过同名文件。勾选「覆盖有差异的同名文件」后，由 Robocopy 按文件差异决定是否覆盖。
- 复制任务在独立窗口中显示耗时、结果和 Robocopy 日志，完成后可手动关闭。
- 支持从界面选取目录，也支持通过命令行传入路径并启动任务。
- 支持通过 `paste` 命令复制剪贴板中选中的多个文件和文件夹。
- 支持在资源管理器的文件夹空白处通过经典右键菜单粘贴。
- 可以在主窗口启用资源管理器的 `Ctrl+V` 文件复制接管。

## 构建和运行

在 Windows 上安装 .NET 10 SDK，然后在项目目录运行以下命令。

```powershell
dotnet build -c Release
& '.\bin\Release\net10.0-windows\RobocopyGui.exe'
```

从主窗口选择源目录和目标目录，再点击「开始复制」打开独立任务窗口。目标目录不存在时，Robocopy 会在复制时创建它。取消任务后，已经写入目标目录的内容会保留。任务完成后请点击「关闭」退出任务窗口。

也可以从 PowerShell 直接传入路径。将示例路径换成自己的测试目录。

```powershell
& '.\bin\Release\net10.0-windows\RobocopyGui.exe' copy --source 'D:\CopyTest\source' --destination 'D:\CopyTest\destination'
```

在资源管理器中选中文件或文件夹并按 `Ctrl+C`，再用以下命令粘贴到已存在的目标目录。选中的文件夹会以原名称出现在目标目录中。同名文件夹合并，同名文件默认跳过。剪切的项目请使用系统粘贴移动。

```powershell
& '.\bin\Release\net10.0-windows\RobocopyGui.exe' paste --destination 'D:\CopyTest\destination'
```

## 资源管理器右键菜单

把程序放到希望长期使用的位置，从资源管理器直接打开 `RobocopyGui.exe`，然后勾选主窗口中的经典右键菜单选项。也可以运行以下命令。注册只对当前 Windows 用户生效，无需管理员权限。

```powershell
& '.\bin\Release\net10.0-windows\RobocopyGui.exe' register-menu
```

在资源管理器选中源文件或文件夹并按 `Ctrl+C`，然后打开目标文件夹，在空白处右键。在 Windows 11 默认菜单中，从「显示更多选项」选择「用 Robocopy 粘贴」。

如果移动了程序，从新位置再次运行 `register-menu` 即可更新菜单。用以下命令移除菜单项。

```powershell
& '.\bin\Release\net10.0-windows\RobocopyGui.exe' unregister-menu
```

## 资源管理器 Ctrl+V

要构建快捷键扩展，请将 x64 MinGW-w64 的 `g++.exe` 加入 PATH，再在构建或发布 .NET 程序前执行：

```powershell
.\Native\Build.ps1
dotnet build -c Release
```

快捷键接管在 Windows 11 24H2 x64 上验证，开关适用于该版本或更新的 x64 Windows 11。通过资源管理器直接打开程序，在「资源管理器集成」里勾选「接管资源管理器的 Ctrl+V（文件复制）」。启用后，普通本地文件复制粘贴会直接拉起任务窗口。剪切和其他场景由资源管理器继续处理。

设置对当前用户生效，主窗口关闭后仍能通过快捷键拉起任务。取消勾选即可恢复原生粘贴。移动程序目录前先取消勾选，移动后可在新位置重新启用。

## 发布

下方命令生成 Windows x64 自包含版本。将整个 `bin\Release\net10.0-windows\win-x64\publish` 目录打包即可。解压后运行其中的 `RobocopyGui.exe`，无需单独安装 .NET 运行库。

```powershell
dotnet publish -c Release -r win-x64 --self-contained true
```
