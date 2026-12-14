# 组件与来源

飞投的 Windows 桌面端和本地改动按 [GPL-2.0-only](LICENSE) 提供。保留的第三方源文件及从上游提取的组件各自遵循原始许可，见文件头和 [licenses](licenses/)。

| 组件 | 来源与使用方式 |
| --- | --- |
| Rust 服务与 Intel 无线组件 | 基于 [nekodrop 3.0.8](https://github.com/zheznanohana/nekodrop/tree/v3.0.8)，提交 `250159b8385f31d4ebb378bcb55ad7f63f2811e2`。在 core/rust 和 radio-src 中提供本地适配源码。 |
| AirDrop 引擎、AWDL 进程、Wintun、代理驱动、Realtek 和联发科无线程序、无线固件及签名工具 | 从 [nekodrop 3.1.2](https://github.com/zheznanohana/nekodrop/releases/tag/v3.1.2) 的原始安装包提取。版本与安装包摘要见 [构建指南](BUILD.md)。相关 [源码和构建脚本](https://github.com/zheznanohana/nekodrop/tree/v3.1.2) 可从上游获取。 |
| AWDL 依赖 | [winawdl](https://github.com/raph559/winawdl/tree/0db7031589dc2bca03c0893db341176376962047)、[OWL](https://github.com/seemoo-lab/owl/tree/da255a70f221784c836d943dd3f243bc798f223b)、[radiotap](https://github.com/radiotap/radiotap-library/tree/94984dd829a605a2d7af55241145c159607f3b30)。构建补丁见 [patch-awdl.py](https://github.com/zheznanohana/nekodrop/blob/v3.1.2/scripts/patch-awdl.py)。 |
| 安装向导简体中文翻译 | 保留 ChineseSimplified.isl 原始署名及说明。 |

本地修改包括PCI 网卡自动匹配、AX203 特定子系统识别、按安装记录限定单网卡手动会话、独立命名管道、准备文件阶段的信道保护、兼容重试、空闲归还和驱动恢复。安装程序仅筛选本机所需组件。当前源码仓库不分发安装包或第三方依赖压缩包。
