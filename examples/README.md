# Wood049 材质样例

样例采用 ambientCG 的 **Wood 049** 橡木材质，许可为 CC0。清单使用原包的 Color、NormalGL 和 Roughness 图。由于原始 Color 是 JPEG，BaseColor 的 Alpha 使用全不透明值。这个样例包含 3 组贴图和 8 个通道。

- [Wood 049 与 CC0 许可说明](https://ambientcg.com/view?id=Wood049)
- [1K-JPG 下载](https://ambientcg.com/get?file=Wood049_1K-JPG.zip)

从仓库根目录运行以下 PowerShell 命令。下载、解压和打包输出位于本地 `artifacts/`。

```powershell
dotnet build src/WolfMTX.csproj
$wolf = '.\src\bin\Debug\net8.0-windows\WolfMTX.exe'
New-Item -ItemType Directory -Path artifacts -Force | Out-Null
curl.exe -fL 'https://ambientcg.com/get?file=Wood049_1K-JPG.zip' -o artifacts/Wood049_1K-JPG.zip
Expand-Archive -LiteralPath artifacts/Wood049_1K-JPG.zip -DestinationPath artifacts/Wood049
& $wolf pack examples/Wood049.json artifacts/Wood049.wolfmtx
& $wolf view artifacts/Wood049.wolfmtx
```
