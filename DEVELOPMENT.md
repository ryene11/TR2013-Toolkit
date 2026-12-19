# 开发说明

## 运行方式

`TR2013.cmd` 调用 Windows PowerShell 5.1。无需管理员权限，游戏目录需可写。修改前关闭游戏和启动器。未测试其他发行平台、旧版游戏或联机模式。

- `src/Toolkit.ps1` 负责菜单、版本校验和设置还原。注册表只修改当前用户的 TextLanguage、EnableMotionBlur 和 HairQuality。首次记录原值，缺失项还原时移除。兼容已有特定版本的本地 TR2013-Backup 差分备份。请勿交替使用其他修改工具。
- `src/Chinese.cs` 校验资源包，按清单在本地生成双向差分。地图文件每行记录文件偏移、字节长度和需要替换的字符位置与 Unicode 码位。font 行标记字体块。未安装的可选语言包和 DLC 会跳过。校验通过再写入，捕获写入错误时尝试回滚。强制中断或断电可能需要 Steam 验证文件。请勿分享本地备份。
- `src/Font.cs` 在本机读取微软雅黑粗体轮廓，转换成游戏字体所需的形状数据，重新压缩并校验。没有内置游戏资源、微软字体或玩家存档。
- `src/Camera.c` 对匹配的游戏版本应用内存调整。探索镜头的水平、垂直回正改走原有的低于触发阈值分支。剧情和碰撞处理仍可能调整视角。视野调整包括瞄准。配置在游戏目录的 `TR2013.Camera.ini`，FovPercent 设为 100 可恢复原视野。重新全开会重置该配置。

## 重新编译镜头插件

在仓库根目录使用 Zig 0.13.0 运行下列命令。编译结果可能因时间戳等与预编译文件不同。替换插件时同时更新 Toolkit.ps1 里的对应 SHA-256。测试前先还原之前的版本。

```powershell
zig cc -target x86-windows-gnu -Os -shared src/Camera.c -o TR2013.Camera.asi -luser32 -s
Get-FileHash .\TR2013.Camera.asi
```

## 许可与致谢

- 自编代码使用 [MIT](LICENSE)。游戏、字体和其他第三方内容的权利归各自权利人所有。本项目为非官方玩家工具。
- 镜头去晃和视野位置参考 [PlayDay / PatchFix](https://github.com/playday3008/PatchFix/tree/master/games/tr/2013)，见 [MIT 许可](licenses/PatchFix.txt)。自动回正思路参考 [tomtee 的旧版改法](https://www.nexusmods.com/tombraider2013/mods/91)，在 838 版上重新适配。
- `bin/wininet.dll` 是 [Ultimate ASI Loader v10.1.4](https://github.com/ThirteenAG/Ultimate-ASI-Loader/releases/tag/v10.1.4) 的 Win32 版 dinput8.dll，仅改文件名。见 [MIT 许可](licenses/Ultimate-ASI-Loader.txt)。
- 简繁转换表依据 [OpenCC](https://github.com/BYVoid/OpenCC) 转换结果和人工用词调整生成。见 [NOTICE](licenses/OpenCC-NOTICE.txt) 和 [Apache 2.0](licenses/Apache-2.0.txt)。
