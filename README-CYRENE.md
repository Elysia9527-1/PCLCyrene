# PCL 昔涟版（PCL Cyrene）

基于 [PCL-CE](https://github.com/PCL-Community/PCL-CE) 修改的 Minecraft 启动器，
界面与工具围绕「昔涟」做了一整套定制。

> 遵循上游《PCL 分发有限许可》：名称以 PCL 开头、默认主色相为蓝色、源码公开。

## 功能

- 当前版本 V1.26.1：修复远程桌面 / 录屏下的窗口黑边；18 项功能补全（基岩版本地安装/资源导入、自检与崩溃一键禁用、下载源权重、皮肤增强、实例标签、模组筛选、资源包管理、存档校验、日志过滤、壁纸取色、账号清单）
- 粉色 / 蓝色主题可切换（默认蓝），配色实验室支持自定义色相、彩度、明暗、压暗和圆角
- 首页时光 Hero、下载指挥台、种子地图 / 种子手账、版本回滚保险箱
- 在线更新（GitHub Releases / Gitee 双源）与本地更新包
- 樱花穿透联机（内置 frpc）
- 整合包直装（.mrpack → 完全离线包）与实例导出
- 存档备份 / 启动前自检 / 日志翻译 / 崩溃诊断
- 简单开服（自动 eula、后台运行、显示控制台）
- 资源库（光影、资源包一键部署）
- 微软正版登录开箱可用

## 下载

见 [Releases](https://github.com/Elysia9527-1/PCLCyrene/releases)：
CyreneLauncher-Setup-1.26.1.exe（安装包）、CyreneLauncher-Update-1.26.1.zip（更新包）。

国内源码镜像：[gitee.com/ggoidzuuen/pcl-cryene](https://gitee.com/ggoidzuuen/pcl-cryene)；启动器内检查更新会同时查询 Gitee 与 GitHub，下载时 Gitee 优先、失败自动回退 GitHub。

## 结构

`
Plain Craft Launcher 2\   主程序（上游代码 + 少量接入点）
PCL.Cyrene\               定制模块（窗口、工具、版本与更新公告）
PCL.Core\                 核心库（上游）
`

## 致谢

- [Plain Craft Launcher](https://github.com/Meloong-Git/PCL) —— 龙腾猫跃
- [PCL-CE](https://github.com/PCL-Community/PCL-CE) —— PCL 社区

本版本仅做界面与工具层修改，未移除任何上游署名。