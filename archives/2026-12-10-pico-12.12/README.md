# 铃芽之旅 · PICO 12.12 制作归档

按用户要求，于 2026-12-10（Asia/Taipei）停止主线程制作并保存现有成果。本归档追加到用户指定的公开仓库 `JavonLoong/suzume-visionpro`，位于 `archives/2026-12-10-pico-12.12/`。`12.12` 是应用名称，不是本次归档日期。

| 内容 | 位置 | 用途 |
| --- | --- | --- |
| 当前 Unity 工程 | `unity/` | 使用工程指定的 Unity `2022.3.62f3` 打开 |
| 停止时的状态 | `docs/停止制作交接.md` | 区分当前源码、已有 APK 和未完成验证 |
| 需求与视频方案 | `docs/需求与拍摄讨论.md` | 保存软件要求和已读取的 DeepSeek 讨论要点 |
| 12.12 检查、截图、记录 | `reports/12.12/` | 保存已有证据，包括失败项 |
| 完整文件清单 | `archive/files.jsonl` | 原始相对路径、大小、SHA-256、对应资料包 |
| 工程资源、12.12 历次安装包和完整交付 | [本次 Release](https://github.com/JavonLoong/suzume-visionpro/releases/tag/pico-12.12-archive-2026-12-10) | 下载五个 `suzume-archive-*.zip` 和 `restore-kit.zip` |
| 恢复工具 | `tools/restore_archive.py` | 核验并恢复原来的目录结构 |

当前源码含修订 1217 工作内容，已有最新 APK 为构建 1216。停止时的完整模型预览产出了四张截图，但检查在 `FreeDoorControlCheck` 失败；不能视为全部检查通过，也不能把旧 APK 当成当前源码的新构建。

归档范围为本次停止的 PICO 12.12 Unity 工程和对应的完整 `12.12` 交付目录，包含已有 APK、模型、截图和检查资料。它不包含 12.10/12.11 工程、12.12 以外的旧视频/打印/训练项目，也不打包整台电脑的 50GB 旧工作资料。逐项排除见 `archive/exclusions.jsonl`：Unity `Library`、`Temp` 及 SDK 内的 `.git`。原目录保持原样；仓库已有项目和历史发布保留，本次仅追加归档和入口。

资料包按内容去重：相同文件只存一份内容，清单保留每个版本的全部原始路径。下载 [本次归档 Release](https://github.com/JavonLoong/suzume-visionpro/releases/tag/pico-12.12-archive-2026-12-10) 中的五个资料包和 `restore-kit.zip` 后，解压工具包，使用 Python 3.9 或以上在其中运行：

```powershell
python tools/restore_archive.py --assets D:/下载的资料包 --destination D:/恢复的铃芽之旅
```

工具核验哈希后恢复，遇到已存在且内容不同的文件会停止。不要把恢复目标设成原工程。只需安装时，下载同一 Release 中的 `SuzumePortal-12.12-build1216.apk`。归档核验结果及下载方法见 `docs/归档核验.md`。

工具包包含清单、校验结果、恢复脚本和交接文档，无需为恢复先下载整个历史仓库。已有仓库副本时，也可直接在本归档目录执行恢复命令。
