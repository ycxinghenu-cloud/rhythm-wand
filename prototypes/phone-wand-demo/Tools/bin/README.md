# 本机隧道工具

从[Cloudflare官方发布页](https://github.com/cloudflare/cloudflared/releases)下载Windows x64版本`cloudflared-windows-amd64.exe`，重命名为`cloudflared.exe`放在本目录。

该程序仅用于加载手机HTTPS页面及初次连接协商，动作通过局域网WebRTC发送。也可将cloudflared加入PATH，或设置`WAND_CLOUDFLARED`为它的完整路径。

可执行文件已由工程根目录的`.gitignore`忽略，不随源码上传。首次使用步骤见[使用指南](../../README.md)。
