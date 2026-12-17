# Printer Assistant · 扫描到电脑

为 Windows 10 / 11 配置 SMB 扫描接收文件夹，并生成震旦 Aurora AD 289s 通讯簿填写信息。

[下载便携版](https://github.com/Damiyinliao/printer-assistant/releases/latest) · [使用说明](使用说明.txt) · [浏览器扩展安装](Aurora-SMB/README.md)

## 快速开始

1. 下载 ScanFolder-win.zip，解压后运行 ScanFolder.exe。程序未签名，可对照发布页的 SHA256SUMS.txt 检查文件。
2. 选择已有扫描账号，或点击「新建账号」设置独立密码。创建标准本地用户和配置共享需要管理员授权。
3. 选择专用空文件夹，填写共享名和打印机显示名称。先点「仅检查」，核对后点「配置共享」。
4. 在打印机后台选择「目的地注册 → 通讯簿 → 新注册 → SMB」。按下表填写，保存后试扫一页。

| 打印机字段 | 示例 | 来源 |
| --- | --- | --- |
| 名称 | 技术部 | 打印机显示名称 |
| 主机地址 | OFFICE-PC | 电脑名称，勾选输入主机名称 |
| 文件路径 | scan2 | 共享名称 |
| 用户 ID | ScanUser | 扫描账号 |
| 密码 | 手动输入 | 该账号密码，不能用 PIN |

「复制并打开打印机」固定访问 http://192.168.1.50/，优先使用 ego。仅在确认地址正确的可信局域网内使用。其他地址请点「复制填写信息」并自行打开后台。可选扩展 Aurora-SMB 仅匹配该地址，依赖 XSLT Browser Support。提交前请核对主机名和权限。

助手不会自动登录打印机、提交通讯簿或复制密码。删除程序后账号和共享仍然保留。若主机名无法解析，可在打印机上取消主机名选项并填写电脑局域网 IP。

## 从源码构建

在 64 位 Windows 上使用 Windows PowerShell 5.1 和 .NET Framework 4.8，在项目根目录运行以下命令。

~~~powershell
.\src\build.ps1
.\src\Checks.exe
~~~

构建生成 ScanFolder.exe。测试使用模拟的账号创建回调，读取当前电脑的账号及共享状态，并在当前目录生成含本机信息的窗口预览，请勿公开上传。浏览器扩展源码位于 Aurora-SMB，解压后可直接加载。
