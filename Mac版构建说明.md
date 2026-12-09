# Mac 版已构建

分发包：Builds/TempoGuide-macOS-Universal.zip。
应用：Builds/FormalStudy-macOS/TempoGuide.app。

Unity 2022.3.62f3 Mac Mono 模块已安装。Museum > Build macOS Formal Study 可重新构建 Intel + Apple Silicon 通用应用。用途声明已补齐；正式实验仍不启用麦克风。

已验证：Unity 构建成功、主程序及 UnityPlayer 双架构、签名资源存在、ZIP CRC、Mac 可执行权限。验证清单在 Builds/mac-package-verification.json。没有 Mac 实机，尚未验证实际运行，也没有 Apple Developer ID 公证；首次启动可能需要在隐私与安全性设置中确认打开。

完整解压 ZIP 后打开 TempoGuide.app。参与者操作与结果回传见包内使用说明.txt。Export-results.command 将正式结果导出为桌面 ZIP，不导出彩排数据。脚本尚未在 Mac 上实测；如果找不到结果，用程序保存页 Copy saved log path 手动定位。

正式发给多人之前，先在一台 Mac 上完成一轮三轮彩排，核对鼠标、音频、邀请和问卷保存。不要把构建成功等同于 Mac 实机测试通过。

## 2026-12-01 静态兼容性复查

最新分发包为 Builds/TempoGuide-macOS-Checked.zip。Mac 构建排除了正式导览不用的 Oculus LipSync 原生插件，并只在构建出的 DesktopMuseum 场景中移除嘴型组件，源场景不变。包内 6 个原生文件均包含 x86_64 和 arm64，入口和签名资源存在，静态报告见包内 Mac-package-audit.json。已添加 Self-test.command 供 Mac 本机执行真实程序自动流程检查。当前无 Mac 执行环境，mac_runtime_tested 仍为 false，不应报告实机全部通过。
