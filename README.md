# Robocopy GUI

Robocopy GUI 是一个 Windows 文件和文件夹复制工具，使用 C#、.NET 10 和 WPF 构建。实际复制由 Windows 自带的 `robocopy.exe` 执行。程序按需启动，关闭窗口后退出。

## 功能

- 将源目录的内容复制到目标目录，包括空子目录。
- 默认使用 8 线程复制，可在任务进行中取消。
- 默认跳过同名文件。勾选「覆盖有差异的同名文件」后，由 Robocopy 按文件差异决定是否覆盖。
- 窗口显示任务结果，可打开 Robocopy 的原始日志。
- 支持从界面选取目录，也支持通过命令行传入路径并启动任务。
- 支持通过 `paste` 命令复制剪贴板中选中的多个文件和文件夹。
- 支持在资源管理器的文件夹空白处通过经典右键菜单粘贴。

## 构建和运行

在 Windows 上安装 .NET 10 SDK，然后在项目目录运行以下命令。

```powershell
dotnet build -c Release
& '.\bin\Release\net10.0-windows\RobocopyGui.exe'
```

启动后选择源目录和目标目录，再点击「开始复制」。目标目录不存在时，Robocopy 会在复制时创建它。取消任务后，已经写入目标目录的内容会保留。

也可以从 PowerShell 直接传入路径。将示例路径换成自己的测试目录。

```powershell
& '.\bin\Release\net10.0-windows\RobocopyGui.exe' copy --source 'D:\CopyTest\source' --destination 'D:\CopyTest\destination'
```

在资源管理器中选中文件或文件夹并按 `Ctrl+C`，再用以下命令粘贴到已存在的目标目录。选中的文件夹会以原名称出现在目标目录中。同名文件夹合并，同名文件默认跳过。剪切的项目请使用系统粘贴移动。

```powershell
& '.\bin\Release\net10.0-windows\RobocopyGui.exe' paste --destination 'D:\CopyTest\destination'
```

## 资源管理器右键菜单

把程序放到希望长期使用的位置，再运行以下命令。注册只对当前 Windows 用户生效，无需管理员权限。

```powershell
& '.\bin\Release\net10.0-windows\RobocopyGui.exe' register-menu
```

在资源管理器选中源文件或文件夹并按 `Ctrl+C`，然后打开目标文件夹，在空白处右键。在 Windows 11 默认菜单中，从「显示更多选项」选择「用 Robocopy 粘贴」。

如果移动了程序，从新位置再次运行 `register-menu` 即可更新菜单。用以下命令移除菜单项。

```powershell
& '.\bin\Release\net10.0-windows\RobocopyGui.exe' unregister-menu
```

## 发布

下方命令生成 Windows x64 自包含版本。将整个 `bin\Release\net10.0-windows\win-x64\publish` 目录打包即可。解压后运行其中的 `RobocopyGui.exe`，无需单独安装 .NET 运行库。

```powershell
dotnet publish -c Release -r win-x64 --self-contained true
```
