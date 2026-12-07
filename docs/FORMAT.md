# WolfMTX v1 格式

文件扩展名为 `.wolfmtx`。文件从前到后依次为 24 字节固定头、无压缩像素平面和 UTF-8 JSON 目录。头部整数使用小端序。所有偏移从文件开头计数。

| 字节偏移 | 长度 | 类型 | 说明 |
|---:|---:|---|---|
| 0 | 8 | 字节串 | `57 4F 4C 46 4D 54 58 00`，即 `WOLFMTX` 加 NUL |
| 8 | 4 | int32 | 格式版本，v1 固定为 1 |
| 12 | 8 | int64 | 目录起始偏移，最小为 24 |
| 20 | 4 | int32 | 目录字节数，范围 1 至 4 MiB，目录必须正好到文件结尾 |

## 目录与像素

```json
{
  "sampleType": "uint8",
  "textures": [
    {
      "name": "AO",
      "width": 2,
      "height": 1,
      "colorSpace": "linear",
      "channels": [{ "name": "AO", "offset": 24, "length": 2 }]
    }
  ]
}
```

- `textures` 是有序数组，全部槽位为空时写为 `[]`。`name` 在文件内按大小写区分且唯一。宽高是整数，取值 1 到 16384。
- `colorSpace` 为 `srgb`、`linear` 或 `unspecified`。该字段描述颜色分量，Alpha 作为独立数据存储。`normalY` 可省略，也可用 `up` 或 `down` 记录法线贴图的 Y 轴约定。
- `channels` 是非空有序数组，通道名在所属组内按大小写区分且唯一。每个通道独占一块连续数据，共享所属贴图的尺寸。像素从左上角开始，每行从左往右，行从上往下。每个像素占一个字节，平面长度必须等于 `width × height`，行尾无填充。
- 各通道字节范围必须落在文件头和目录之间，且互不重叠。当前写入器按目录顺序紧密排列平面。读取器以目录中声明的偏移和长度为准。
- 名称须为非空白字符串。v1 只支持 `uint8`。遇到未知版本、其他样本类型或损坏目录时，读取器会报错。

## 固定槽位和空值

| 组名 | 通道名 | 常用元数据 |
|---|---|---|
| BaseColor | `R`、`G`、`B`、`A` | `srgb` |
| Normal | `X`、`Y`、`Z` | `linear`，记录 `normalY` |
| Metalic | `Metalic` | `linear` |
| Roughness | `Roughness` | `linear` |
| MatCap | `MatCapR`、`MatCapG`、`MatCapB` | 按素材指定 |
| AO | `AO` | `linear` |

新文件只写入表中的 13 个固定槽位。槽位由组名和通道名共同标识，例如 `Normal / X`。未赋值的槽位在目录中省略，整组为空时省略该组。没有空像素记录，也没有指向占位数据的偏移。全黑通道仍具有完整的像素记录，与空槽位含义不同。

导入器应先查询槽位。目录中找不到的槽位视为 `null`，直接跳过；C# 核心库可使用 `WolfFile.GetChannel(group, channel)`。该方法返回记录后才读取像素。生成 RGBA 纹理时可按需把缺失的 `BaseColor/A` 当作全不透明，容器中的槽位仍保持为空。生成法线纹理前应确认 X、Y、Z 都存在。

查看器固定显示全部槽位。它能逐通道显示灰度图，也能组合已有的 BaseColor、Normal 和 MatCap 分量。缺少组合所需的颜色分量时预览首个已赋值通道。

旧版自定义通道文件仍可由 CLI 查看和解包。这样的文件在桌面工具中以固定槽位预览，并禁用 Edit。迁移时先解包，再把需要的源图映射到固定清单后打包。

## pack 清单

```json
{
  "textures": [
    {
      "name": "BaseColor",
      "colorSpace": "srgb",
      "sources": [
        {
          "file": "wood.jpg",
          "channels": [
            { "name": "R", "band": "R" },
            { "name": "G", "band": "G" },
            { "name": "B", "band": "B" },
            { "name": "A", "band": "opaque" }
          ]
        }
      ]
    }
  ]
}
```

源图路径相对于清单。源图支持 Windows 解码器提供的单帧 8 位灰度、RGB 或 RGBA 像素，样例使用 JPEG，解包输出无损灰度 PNG。图像的 ICC 配置不参与像素转换，色彩空间由清单显式声明。导入支持灰度图的 `L`、彩色图的 `R`、`G`、`B`、带 Alpha 图的 `A`，以及生成全 255 平面的 `opaque`。一个组可从多个同尺寸源图提取通道，组尺寸取自源图。通道顺序由清单决定。

解包为每个已赋值通道生成一个灰度 PNG，并输出保留名称、顺序、像素和组元数据的 `manifest.json`。输出图像文件名使用数字编号。打包清单只接受固定槽位。
