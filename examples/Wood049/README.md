# Wood049 材质样例

样例采用 ambientCG 的 **Wood 049** 橡木材质，许可为 CC0。清单使用原包的 Color、NormalGL 和 Roughness 图。由于原始 Color 是 JPEG，BaseColor 的 Alpha 使用全不透明值。这个样例包含 3 组贴图和 8 个通道。

- [Wood 049 与 CC0 许可说明](https://ambientcg.com/view?id=Wood049)
- [1K-JPG 下载](https://ambientcg.com/get?file=Wood049_1K-JPG.zip)

这个目录包含三张原始 JPEG、[打包清单](manifest.json)和[打包好的 Wood049.wolfmtx](Wood049.wolfmtx)。可以直接用查看器打开。要验证编辑和保存，可以先复制样例，再编辑副本。

从仓库根目录运行以下 PowerShell 命令，可从本地源图重新打包样例。

```powershell
dotnet build src/WolfMTX.csproj
$wolf = '.\src\bin\Debug\net8.0-windows\WolfMTX.exe'
New-Item -ItemType Directory -Path artifacts -Force | Out-Null
& $wolf view examples/Wood049/Wood049.wolfmtx
& $wolf pack examples/Wood049/manifest.json artifacts/Wood049-repacked.wolfmtx
```
