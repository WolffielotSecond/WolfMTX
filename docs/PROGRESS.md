# WolfMTX 开发进度

## 已实现

1. **格式和核心读写**。v1 使用无压缩 uint8 平面、动态通道目录、独立贴图尺寸。规范在 [FORMAT.md](FORMAT.md)，实现位于 `src/core/`。核心项目面向 .NET 8，格式代码独立于 WPF。
2. **命令行**。`src/cli/` 提供 `pack`、`info` 和 `unpack`。解包生成灰度 PNG 和可重打包清单。
3. **Windows 查看器**。`src/viewer/` 使用 WPF。支持打开容器、选择贴图或通道、预览像素，以及查看尺寸、色彩空间和法线 Y 轴约定。

## 开发验证

- 构建应用。`dotnet build src/WolfMTX.csproj`
- 运行核心格式检查。`dotnet run --project tests/WolfMTX.FormatTests.csproj`。覆盖所有 13 个约定通道、自定义通道、不同尺寸、按行读取及损坏目录。
- [Wood049 样例](../examples/README.md) 已完成打包、查看目录、解包和重打包。两个 WolfMTX 文件的 SHA-256 完全一致。查看器可启动并打开生成的样例。

## 下一步

第四步由用户手动验收。可打开本地 `artifacts/Wood049.wolfmtx`，在查看器中切换 BaseColor、Normal、Roughness 和各单通道。验收通过后接手 UE 导入和导入设置。随后考虑 Photoshop。Krita 和 Unity 暂缓。
