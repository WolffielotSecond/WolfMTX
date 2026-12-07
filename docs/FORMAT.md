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

- `textures` 是非空有序数组。`name` 在文件内按大小写区分且唯一。宽高是整数，取值 1 到 16384。
- `colorSpace` 为 `srgb`、`linear` 或 `unspecified`。该字段描述颜色分量，Alpha 作为独立数据存储。`normalY` 可省略，也可用 `up` 或 `down` 记录法线贴图的 Y 轴约定。
- `channels` 是非空有序数组，通道名在所属组内按大小写区分且唯一。每个通道独占一块连续数据，共享所属贴图的尺寸。像素从左上角开始，每行从左往右，行从上往下。每个像素占一个字节，平面长度必须等于 `width × height`，行尾无填充。
- 各通道字节范围必须落在文件头和目录之间，且互不重叠。当前写入器按目录顺序紧密排列平面。读取器以目录中声明的偏移和长度为准。
- 名称须为非空白字符串。v1 只支持 `uint8`。遇到未知版本、其他样本类型或损坏目录时，读取器会报错。

## 首批通道约定

| 组名 | 通道名 | 常用元数据 |
|---|---|---|
| BaseColor | `R`、`G`、`B`、`A` | `srgb` |
| Normal | `X`、`Y`、`Z` | `linear`，记录 `normalY` |
| Metalic | `Metalic` | `linear` |
| Roughness | `Roughness` | `linear` |
| MatCap | `MatCapR`、`MatCapG`、`MatCapB` | 按素材指定 |
| AO | `AO` | `linear` |

这张表用于工具的预览约定。目录允许省略任意组或通道，也允许新增组或通道。查看器能逐通道显示灰度图，并按表中的分量组合 BaseColor、Normal 和 MatCap。BaseColor 具有 `A` 时使用直通 Alpha。其他组或缺少颜色分量的组默认预览首个通道。查看器按存储的样本值显示缩略预览。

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

解包为每个通道生成一个灰度 PNG 和一份可重新打包的 `manifest.json`，以保留名称、顺序、像素和组元数据。输出图像文件名使用数字编号。
