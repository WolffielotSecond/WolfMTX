# WolfMTX

MTX 指 Multi-Channel Texture Container。一个 `.wolfmtx` 文件可以存放同一材质的 BaseColor RGBA、Normal XYZ、Metalic、Roughness、MatCap 和 AO，共 13 个固定通道槽位。各组贴图可使用不同尺寸，未使用的槽位保持为空。

## Windows 快速开始

使用 .NET 8 SDK 构建。查看器和命令行共用同一个程序。

```powershell
dotnet build src/WolfMTX.csproj
$wolf = '.\src\bin\Debug\net8.0-windows\WolfMTX.exe'
& $wolf view
```

左侧固定显示 13 个槽位，未赋值的标为 **Empty**。打开 `.wolfmtx` 后点击 **Edit**，用 **Add channel…** 给空槽位赋值。选中已有通道后，可以用 **Replace channel…** 替换图像。

导入接受正方形的单帧 8 位灰度、RGB 或 RGBA 图像。彩色图可以选择灰度转换结果或单独的颜色分量。导入时自动缩放到编辑栏中的正方形分辨率。宽和高同步，点击 **Apply** 或按 Enter 将分辨率应用到文件里所有贴图组。

**Ctrl+S** 保存到当前文件，**Ctrl+Z** 撤销，**Ctrl+Y** 重做。编辑栏也提供对应按钮。点击 **Done** 返回预览。

仓库自带 Wood049 样例。可以用命令行打开、检查或解包。解包目录和打包输出应是新路径。

```powershell
New-Item -ItemType Directory -Path artifacts -Force | Out-Null
& $wolf view examples/Wood049/Wood049.wolfmtx
& $wolf info examples/Wood049/Wood049.wolfmtx
& $wolf unpack examples/Wood049/Wood049.wolfmtx artifacts/my-unpacked
& $wolf pack artifacts/my-unpacked/manifest.json artifacts/my-repacked.wolfmtx
```

- [样例复现与素材来源](examples/Wood049/README.md)
- [格式与打包清单规范](docs/FORMAT.md)
- [开发进度与 Agent 交接](docs/PROGRESS.md)

查看器首版已收尾。下一步是 UE 导入和导入设置，随后考虑 Photoshop。Krita 和 Unity 暂缓。
