# WolfMTX

MTX 指 Multi-Channel Texture Container。一个 `.wolfmtx` 文件可以存放同一材质的多张贴图，例如 BaseColor RGBA、Normal XYZ、Metalic、Roughness、MatCap 和 AO。各组贴图可使用不同尺寸，容器可加入自定义通道。

## Windows 快速开始

使用 .NET 8 SDK 构建。查看器和命令行共用同一个程序。

```powershell
dotnet build src/WolfMTX.csproj
$wolf = '.\src\bin\Debug\net8.0-windows\WolfMTX.exe'
& $wolf view
```

已有 `.wolfmtx` 文件时，也可以用命令行直接打开、检查或解包。解包目录和打包输出应是新路径。

```powershell
& $wolf view artifacts/Wood049.wolfmtx
& $wolf info artifacts/Wood049.wolfmtx
& $wolf unpack artifacts/Wood049.wolfmtx artifacts/my-unpacked
& $wolf pack artifacts/my-unpacked/manifest.json artifacts/my-repacked.wolfmtx
```

- [样例复现与素材来源](examples/README.md)
- [格式与打包清单规范](docs/FORMAT.md)
- [开发进度与 Agent 交接](docs/PROGRESS.md)

文件阶段由用户手动验收后，下一步是 UE 导入和导入设置，随后考虑 Photoshop。Krita 和 Unity 暂缓。
