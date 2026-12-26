# EzGame Blish HUD 1.4.9

2026-12-26，发布标签 `v1.4.9`。有效期至北京时间 2027 年 1 月 31 日全天，于 2027 年 2 月 1 日 00:00 到期（UTC `2027-01-31T16:00:00Z`）。实际校验、中文关于页与到期提示使用同一时间。

- 首次按顺序从 `cdn.ezgame.cc`、`origin.ezgame.cc` 读取 `/packages/blish/mirrors.json`。没有缓存且两端清单均不可用时，仍用两个内置地址尝试下载。刷新清单失败的节点本轮排到末尾，避免每个请求重复等待。成功缓存 5 分钟，失败保留旧清单并在 1 分钟后重试。磁盘清单位于 `%LOCALAPPDATA%/EzGame/Blish/mirrors.json`。
- 程序从镜像获取模块目录、模块包、禁用列表、节日、构建信息、版本、素材与时间。清单里的主站制品地址只用于校验和提取路径，禁止跟随 HTTP 跳转。校时仍最多等待 3 秒，失败使用本机时间。
- Pathing 1.14.3 和 Timers 0.4.2 分别使用镜像上的路线和 Hero 目录及文件。下载先写临时文件，完整性检查通过后再替换。Nexus 悠悠保留独立的本站线路。
- 分发和校时合约测试覆盖冷启动、CDN 不可用、双清单失败、本地缓存、下载中断及 3 秒总等待上限。未覆盖实机游戏内场景。

## 交付记录

2026-12-26 从干净的 `v1.4.9`（`f7b58a3948d43781ece695d1f367141331878f9b`）重建 Release x64，0 错误、3830 项警告。源码与标签已推送。以 1.4.8 完整包为基底替换编译产物及更新说明，保留 98 个文件，共 41,580,451 字节。已从包内程序集和中文资源核对版本、到期边界及关于页显示。

- [安装教程](https://ezgame.cc/guides/ezgame-blish-hud-pathing-guide) 已更新，提供 [主下载](https://ezgame.cc/packages/blish/artifacts/4bb9017dfb4882e53eb4157814467b53f0c217f82a7df8ff0eca55702d3437a2/Blish-HUD-EzGame-1.4.9.zip) 和 [备用下载](https://origin.ezgame.cc/packages/blish/artifacts/4bb9017dfb4882e53eb4157814467b53f0c217f82a7df8ff0eca55702d3437a2/Blish-HUD-EzGame-1.4.9.zip)。
- Pathing `v1.14.3`（`73de08038ea792ea055d686df862c444bcec68c1`）已推送。Timers `v0.4.2`（`1edfb212e8158146b099989ced426c8b3d55ad6e`）保留本地提交与标签，第三方上游无写入权限。两个模块已通过 EzGame stable 发布 427 上线。正式及预览目录分别只有一个对应版本，SHA-256 匹配。
- 网站配置 `2d9e69e8`。CDN 和 CloudCone 的清单、校时、GW2DAT 元数据、路线与 Hero 包抽样下载通过。主程序与两个 BHM 均在两个节点核对下载文件、SHA-256、两种 MD5 附属文件及分段读取。CDN 正式、预览、路线和计时目录的 552、93、46、1 条制品引用均有对应文件。
