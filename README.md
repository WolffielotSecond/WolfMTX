# WolfMTX
MTX指Multi-Channel Texture Container

该项目为新建了一种新的保存图片的格式，在一个文件里面可以存储4个channel以上的图片，用于保存多种材质所需的贴图在一个文件中，例如4个channel给rgba，3个给法线，1个给metalic，1个给roughness，3个给matcap之类的。

目前仅为新建文件夹部分，建议到时候人或者让codex claude完善一下文件的排布，例如哪些channel是给哪个贴图

该图片类型只能使用这个图片的查看器查看，不兼容windows自带的东西

本项目可以一共有4个组成，1. 图片查看器  2. PS图片制作插件 3. Krita图片制作插件 4. UE导入插件 5（看情况可选）. Unity导入插件
