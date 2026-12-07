# WolfMTX 开发进度

## 已实现

1. **格式和核心读写**。v1 使用无压缩 uint8 平面、独立贴图尺寸和 13 个固定槽位。目录只记录已赋值通道，读取空槽位得到 `null`。规范在 [FORMAT.md](FORMAT.md)，实现位于 `src/core/`。
2. **命令行**。`src/cli/` 提供 `pack`、`info` 和 `unpack`。解包生成灰度 PNG 和可重打包清单。
3. **Windows 查看器**。`src/viewer/` 使用 WPF。支持打开容器、选择贴图或通道、预览像素，以及查看尺寸、色彩空间和法线 Y 轴约定。

查看器界面已按 [Windows 11 设计原则](https://learn.microsoft.com/en-us/windows/apps/design/design-principles) 整理。打开命令位于工具栏，贴图树和预览各自分区，选中项的名称和元数据集中在预览标题下方。

查看器窗口与 Windows EXE 共用 [WolfMTX.ico](../assets/branding/WolfMTX.ico)。后续 UE 和 Photoshop 插件可从同一份 [SVG 母版](../assets/branding/WolfMTX_logo_refined.svg) 或 [透明 PNG](../assets/branding/WolfMTX_logo_refined.png) 导出需要的尺寸。

4. **通道合成编辑**。左侧固定显示 13 个槽位。Edit 可以给空槽位赋值、替换已有通道的图像、设置正方形分辨率，并用 Ctrl+S / Ctrl+Z / Ctrl+Y 保存、撤销和重做。固定清单在 `src/core/ChannelCatalog.cs`，编辑逻辑在 `src/viewer/TextureEditSession.cs`。

进入编辑模式时，以选中贴图组的较长边作为初始目标分辨率，保留文件原有尺寸。导入时只缩放目标组内的通道，点击 Apply 则统一缩放所有组。保存先写同目录临时文件，再替换原文件。CLI 的 `pack` 仍要求新路径。撤销记录在当前编辑会话内保留。

## 开发验证

- 构建应用。`dotnet build src/WolfMTX.csproj`
- 运行核心格式检查。`dotnet run --project tests/WolfMTX.FormatTests.csproj`。覆盖 13 个槽位、部分为空、全部为空、旧自定义通道读取、拒绝写入未知通道、不同尺寸、按行读取及损坏目录。
- [Wood049 样例](../examples/Wood049/README.md) 已完成打包、查看目录、解包和重打包。两个 WolfMTX 文件的 SHA-256 完全一致。查看器可启动并打开生成的样例。
- 用户确认原版样例预览正常。更新界面后，复测了空白状态、Wood049 初始预览、贴图组展开与折叠、Normal Y 单通道灰度预览和最小窗口布局。
- 用 Wood049 的副本验证了宽高联动、分辨率撤销及重做、通道替换及添加、保存和重新读取。源样例保留。
- 固定槽位上线后，用 Wood049 副本验证了 13 个槽位显示、AO 空槽赋值、撤销重做和重开。原样例可读，按原清单重打包的内容逐字节一致。CLI 也验证了全空文件的打包、读取和解包。

## 下一步

查看器首版已收尾。[Wood049](../examples/Wood049/Wood049.wolfmtx)、三张源图、清单和素材出处已归档到 `examples/Wood049/`。下一步是 UE 导入和导入设置。随后考虑 Photoshop。Krita 和 Unity 暂缓。
