# 完整项目下载

## 2026-12-10 · PICO 12.12 停止制作归档

[本次 Release](https://github.com/JavonLoong/suzume-visionpro/releases/tag/pico-12.12-archive-2026-12-10) · [归档源码与恢复说明](archives/2026-12-10-pico-12.12/README.md) · [核验记录](archives/2026-12-10-pico-12.12/docs/归档核验.md)

| 下载 | 大小 | 内容 |
| --- | ---: | --- |
| [SuzumePortal-12.12-build1216.apk](https://github.com/JavonLoong/suzume-visionpro/releases/download/pico-12.12-archive-2026-12-10/SuzumePortal-12.12-build1216.apk) | 203.1 MiB | 停止时已有安装包；不是修订 1217 的新构建 |
| [suzume-archive-001.zip](https://github.com/JavonLoong/suzume-visionpro/releases/download/pico-12.12-archive-2026-12-10/suzume-archive-001.zip) | 260.5 MiB | 归档文件对象（独立 ZIP） |
| [suzume-archive-002.zip](https://github.com/JavonLoong/suzume-visionpro/releases/download/pico-12.12-archive-2026-12-10/suzume-archive-002.zip) | 222.6 MiB | 归档文件对象（独立 ZIP） |
| [suzume-archive-003.zip](https://github.com/JavonLoong/suzume-visionpro/releases/download/pico-12.12-archive-2026-12-10/suzume-archive-003.zip) | 376.1 MiB | 归档文件对象（独立 ZIP） |
| [suzume-archive-004.zip](https://github.com/JavonLoong/suzume-visionpro/releases/download/pico-12.12-archive-2026-12-10/suzume-archive-004.zip) | 168.1 MiB | 归档文件对象（独立 ZIP） |
| [suzume-archive-005.zip](https://github.com/JavonLoong/suzume-visionpro/releases/download/pico-12.12-archive-2026-12-10/suzume-archive-005.zip) | 216.5 MiB | 归档文件对象（独立 ZIP） |
| [restore-kit.zip](https://github.com/JavonLoong/suzume-visionpro/releases/download/pico-12.12-archive-2026-12-10/restore-kit.zip) | 0.25 MiB | 恢复脚本、完整文件清单、校验目录及交接文档 |
| [SHA256SUMS.txt](https://github.com/JavonLoong/suzume-visionpro/releases/download/pico-12.12-archive-2026-12-10/SHA256SUMS.txt) | — | 所列文件的 SHA-256 |

完整恢复：下载五个 ZIP 和 `restore-kit.zip`，解压恢复工具包，进入它的根目录，使用 Python 3.9 或以上运行 `python tools/restore_archive.py --assets D:/下载的资料包 --destination D:/恢复的铃芽之旅`。五个 ZIP 彼此独立，不需要拼接；工具按清单恢复原始文件名，直接解压不会得到原工程目录。

本次保存的源码含修订 1217，已有最新 APK 为构建 1216。最终离线检查在 `FreeDoorControlCheck` 失败；场景稳定性、真实门角度和遮挡仍待头显验收。本次只追加当前 12.12 工程和对应交付，历史版本及其下载入口继续保留。

## 最新软件：PICO 实体门联调 1.13.5

[下载 APK](https://github.com/JavonLoong/suzume-visionpro/releases/download/pico-v1.13.5-physical-door-2026-11-27/SuzumePortal-PICO-PhysicalDoor-v1.13.5.apk) · [发布说明](docs/PICO-v1.13.5.md)。2026-11-27 预发布，待头显与实体门验收；不覆盖正式主应用。


## 2026-11-24 · 最新源码、模型与 PICO 1.13.0

[本次 Release](https://github.com/JavonLoong/suzume-visionpro/releases/tag/project-update-2026-11-24) · [发布和测试说明](docs/PICO-v1.13.0-project-update.md) · [SHA-256](https://github.com/JavonLoong/suzume-visionpro/releases/download/project-update-2026-11-24/SHA256SUMS.txt)

| 下载 | 大小 | 内容 |
| --- | ---: | --- |
| [SuzumePortal-PICO-v1.13.0.apk](https://github.com/JavonLoong/suzume-visionpro/releases/download/project-update-2026-11-24/SuzumePortal-PICO-v1.13.0.apk) | 107.1 MiB | 识别固定与四角微调；待头显实测 |
| [project-assets-20261124-01.zip](https://github.com/JavonLoong/suzume-visionpro/releases/download/project-update-2026-11-24/project-assets-20261124-01.zip) | 49.2 MiB | 4 个项目文件；路径见清单 |
| [project-assets-20261124-02.zip](https://github.com/JavonLoong/suzume-visionpro/releases/download/project-update-2026-11-24/project-assets-20261124-02.zip) | 508.1 MiB | 204 个项目文件；路径见清单 |
| [project-assets-20261124-03.zip](https://github.com/JavonLoong/suzume-visionpro/releases/download/project-update-2026-11-24/project-assets-20261124-03.zip) | 526.0 MiB | 419 个项目文件；路径见清单 |
| [project-assets-20261124-04.zip](https://github.com/JavonLoong/suzume-visionpro/releases/download/project-update-2026-11-24/project-assets-20261124-04.zip) | 589.3 MiB | 181 个项目文件；路径见清单 |
| [project-assets-20261124-05.zip](https://github.com/JavonLoong/suzume-visionpro/releases/download/project-update-2026-11-24/project-assets-20261124-05.zip) | 24.7 MiB | 36 个项目文件；路径见清单 |

五个 ZIP 是独立归档，不是需要拼接的分卷。九块底座在 `project-assets-20261124-05.zip` 的 `suzume-scene-prep/print-deliverables/` 内。完整恢复还会使用先前未改变的归档，运行 `python tools/project_assets.py --restore` 自动按清单获取；只取打印相关资料可加 `--scope print`。

## 2026-11-18 · PICO v1.12 门框视觉定位

[本次 Release](https://github.com/JavonLoong/suzume-visionpro/releases/tag/pico-v1.12-door-vision-2026-11-18) · [发布与验收记录](docs/PICO-v1.12-door-vision.md) · [SHA-256](https://github.com/JavonLoong/suzume-visionpro/releases/download/pico-v1.12-door-vision-2026-11-18/SHA256SUMS.txt)

| 下载 | 大小 | 内容 |
| --- | ---: | --- |
| [SuzumePortal-PICO-v1.12.apk](https://github.com/JavonLoong/suzume-visionpro/releases/download/pico-v1.12-door-vision-2026-11-18/SuzumePortal-PICO-v1.12.apk) | 101.3 MiB | PICO 4 Ultra 安装包；已构建，尚未在本次更新中真机运行 |
| [door-keypoint-train-20261118.zip](https://github.com/JavonLoong/suzume-visionpro/releases/download/pico-v1.12-door-vision-2026-11-18/door-keypoint-train-20261118.zip) | 137.2 MiB | 3,600 张 960×720 训练图、标注和叠加检查图 |
| [door-keypoint-independent500-20261118.zip](https://github.com/JavonLoong/suzume-visionpro/releases/download/pico-v1.12-door-vision-2026-11-18/door-keypoint-independent500-20261118.zip) | 11.6 MiB | 与训练集分开的 500 张渲染评估图和标注 |

模型代码、ONNX、PyTorch 权重和训练检查点直接在 [door-keypoint-model-20261118](suzume-scene-prep/door-keypoint-model-20261118/)；Unity 接入代码在 [picounity](suzume-scene-prep/picounity/)。大数据包放 Release，不会随普通 `git clone` 下载。

---

2026-10-30 历史快照时间：`2026-10-30T23:44:43.714920+08:00`。共 3,187 个项目文件，其中 1,903 个随 Git 提供。官方 PICO SDK 另按固定提交拉取。

[本次 Release](https://github.com/JavonLoong/suzume-visionpro/releases/tag/complete-project-2026-10-30) · [协同开发说明](COLLABORATION.md) · [逐文件清单](PROJECT_MANIFEST.json)

Pico / Unity 的场景、模型、贴图、脚本和项目设置已直接入库。大型制作文件与安装包按下表下载。

| 下载 | 大小 | 内容 |
| --- | ---: | --- |
| [scene-updates-01.zip](https://github.com/JavonLoong/suzume-visionpro/releases/download/complete-project-2026-10-30/scene-updates-01.zip) | 468.9 MiB | 新增或更新的 Blender / 场景制作资料 |
| [print-project-01.zip](https://github.com/JavonLoong/suzume-visionpro/releases/download/complete-project-2026-10-30/print-project-01.zip) | 461.2 MiB | 打印模型、切片文件和检查资料；具体状态见包内记录 |
| [print-project-02.zip](https://github.com/JavonLoong/suzume-visionpro/releases/download/complete-project-2026-10-30/print-project-02.zip) | 839.3 MiB | 打印模型、切片文件和检查资料；具体状态见包内记录 |
| [print-project-03.zip](https://github.com/JavonLoong/suzume-visionpro/releases/download/complete-project-2026-10-30/print-project-03.zip) | 60.3 MiB | 打印模型、切片文件和检查资料；具体状态见包内记录 |
| [pico-installers-v1.11-01.zip](https://github.com/JavonLoong/suzume-visionpro/releases/download/complete-project-2026-10-30/pico-installers-v1.11-01.zip) | 74.5 MiB | Pico APK 安装包；版本与实测状态见 Release 说明 |
| [print-updates-evening-01.zip](https://github.com/JavonLoong/suzume-visionpro/releases/download/complete-project-2026-10-30/print-updates-evening-01.zip) | 541.7 MiB | 项目资料 |
| [print-updates-evening-02.zip](https://github.com/JavonLoong/suzume-visionpro/releases/download/complete-project-2026-10-30/print-updates-evening-02.zip) | 769.8 MiB | 项目资料 |
| [print-updates-evening-03.zip](https://github.com/JavonLoong/suzume-visionpro/releases/download/complete-project-2026-10-30/print-updates-evening-03.zip) | 15.1 MiB | 项目资料 |

每个 ZIP 都是独立文件，不是需要拼接的分卷。旧归档中未改动的文件继续引用原下载地址。

推荐按本次清单恢复，避免把历史包里的旧文件覆盖到当前代码上：

```shell
python tools/project_assets.py
python tools/project_assets.py --restore
python tools/project_assets.py --verify
```

下载工具会校验整个压缩包和恢复后的文件，不覆盖已有修改。PICO SDK 使用 `python tools/prepare_pico.py` 准备。

[本次下载文件校验值](https://github.com/JavonLoong/suzume-visionpro/releases/download/complete-project-2026-10-30/SHA256SUMS.txt)

## 2026-10-11 历史完整归档


代码、当前 visionOS 资源与工程文件已在 Git 中。以下大文件归档在同一仓库的 Release。

| 下载 | 大小 | 内容 |
| --- | ---: | --- |
| [01-source-v56.zip](https://github.com/JavonLoong/suzume-visionpro/releases/download/project-snapshot-2026-10-11/01-source-v56.zip) | 414.6 MiB | v56 原始与中文版 Blender 源模型、相关几何数据 |
| [02-offline-html.zip](https://github.com/JavonLoong/suzume-visionpro/releases/download/project-snapshot-2026-10-11/02-offline-html.zip) | 407.5 MiB | v49 / v38 / v37 / 合集离线 HTML 及原校验记录 |
| [03-blender-history-01.zip](https://github.com/JavonLoong/suzume-visionpro/releases/download/project-snapshot-2026-10-11/03-blender-history-01.zip) | 1312.3 MiB | 历代 Blender 场景（独立 ZIP，按需下载） |
| [03-blender-history-02.zip](https://github.com/JavonLoong/suzume-visionpro/releases/download/project-snapshot-2026-10-11/03-blender-history-02.zip) | 1364.4 MiB | 历代 Blender 场景（独立 ZIP，按需下载） |
| [03-blender-history-03.zip](https://github.com/JavonLoong/suzume-visionpro/releases/download/project-snapshot-2026-10-11/03-blender-history-03.zip) | 1296.8 MiB | 历代 Blender 场景（独立 ZIP，按需下载） |
| [03-blender-history-04.zip](https://github.com/JavonLoong/suzume-visionpro/releases/download/project-snapshot-2026-10-11/03-blender-history-04.zip) | 1373.4 MiB | 历代 Blender 场景（独立 ZIP，按需下载） |
| [03-blender-history-05.zip](https://github.com/JavonLoong/suzume-visionpro/releases/download/project-snapshot-2026-10-11/03-blender-history-05.zip) | 269.9 MiB | 历代 Blender 场景（独立 ZIP，按需下载） |
| [04-scene-assets-01.zip](https://github.com/JavonLoong/suzume-visionpro/releases/download/project-snapshot-2026-10-11/04-scene-assets-01.zip) | 893.8 MiB | 纹理、参考图、GLB、BIN、几何中间数据等 |
| [04-scene-assets-02.zip](https://github.com/JavonLoong/suzume-visionpro/releases/download/project-snapshot-2026-10-11/04-scene-assets-02.zip) | 529.8 MiB | 纹理、参考图、GLB、BIN、几何中间数据等 |
| [VisionPro-preview-offline.html](https://github.com/JavonLoong/suzume-visionpro/releases/download/project-snapshot-2026-10-11/VisionPro-preview-offline.html) | 19.5 MiB | 当前 Vision Pro 适配桌面离线预览 |

所有 ZIP 的目录从 `suzume-scene-prep/` 开始，解压到仓库根目录即可恢复，彼此不需要拼接。
只查看模型可按需下载；恢复所有历史版本需要下载全部 ZIP。

[SHA256SUMS.txt](https://github.com/JavonLoong/suzume-visionpro/releases/download/project-snapshot-2026-10-11/SHA256SUMS.txt) · [逐文件清单](PUBLICATION_MANIFEST.json)

归档项目文件共 2,245 个，原始总大小 8.67 GiB。清单中的 `storage` 为 `git` 时，文件随仓库提供；否则对应同名 ZIP。

GitHub 网页中的 HTML 文件展示的是源码，下载到本地再用浏览器打开。离线预览用于桌面检查，不代表已完成头显适配。

归档保留原版本文件，未纳入自动备份、日志、缓存、本机依赖和个人配置。历史代码可能需要调整本机路径。
