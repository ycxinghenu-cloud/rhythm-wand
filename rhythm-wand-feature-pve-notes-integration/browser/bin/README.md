# 随项目附带的 cloudflared

- 文件：`cloudflared.exe`
- 版本：2026.9.1，Windows amd64 / x64（Intel、AMD 64 位电脑）
- 大小：54,976,432 字节
- 官方下载：https://github.com/cloudflare/cloudflared/releases/download/2026.9.1/cloudflared-windows-amd64.exe
- 官方发布：https://github.com/cloudflare/cloudflared/releases/tag/2026.9.1
- SHA-256：`2837888cc0f5d58f15b6dc478376de90b4d3ba5241c7947455d1e0a0df429712`
- 来源：从本机已有官方二进制复制，已与官方 GitHub release asset 的 SHA-256 核对一致；仅重命名，未修改程序。
- 许可证：Apache License 2.0，原文见 `cloudflared-LICENSE.txt`，来源 https://raw.githubusercontent.com/cloudflare/cloudflared/2026.9.1/LICENSE 。

启动器会自动调用本文件建立临时 HTTPS 隧道，不需要双击或安装它。隧道用于手机网页和连接协商；实时动作仍通过局域网 WebRTC 传输。

这里只附带连接工具，不包含完整免安装环境。源码试玩仍需要匹配版本的 Unity、Windows Build Support 和 Python，详见上一级运行说明。临时隧道需要互联网访问。
