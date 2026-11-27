# AIAA4435_project

基于 VirtuWander 的电脑端虚拟博物馆项目。

## 电脑端运行

- 原项目版本：Unity 2022.3.0f1；本机安装版本：2022.3.62f3。
- 用 Unity Hub 打开此文件夹，等待首次资源导入。
- 打开 `Assets/Scenes/DesktopMuseum.unity`，点击 Play。
- WASD 移动，鼠标转向，左 Shift 加速，Esc 释放鼠标，单击恢复控制。
- 桌面场景关闭原先的 VR 初始化和在线 AI 导览。参观和 TempoGuide 实验不需要 Python 服务或 API 密钥。
- 移动受场景已有 NavMesh 限制；原始 `Scene_2D.unity` 和 `ChatGPT Sample.unity` 保留供后续开发。
- 菜单 `Museum > Build Windows Desktop` 生成 `Builds/Windows/AIAA4435_project.exe`。

## TempoGuide Adaptive 测试

运行 `DesktopMuseum` 后按 `F2`，选择 **Test mode → Adaptive → Start test**。自主靠近画作，停下并面向画作时会出现一次无声简介提示。`E` 播放简介，`R` 请求细节，`P` 暂停或恢复，`X` 停止。简介播放完毕只显示可选的细节提示。`Esc` 释放鼠标后可直接点选面板控制，包括 **Less detail**、**Snooze cues** 和 **Never for this exhibit**。想安静看完时，可在画作前按 `K` 跳过讲解并继续，也可停留后离开，系统确认离开时记录到访。

`N` 显示或隐藏通往下一件画作的 NavMesh 箭头。只有在访客请求方向后才绘制箭头。长时间没有路线进展且反复折返或转向时，系统可能显示一次无声导航提示。自适应阈值可以在 `DesktopMuseumController` 的 **Adaptive Timing** 中设置。默认将旧场景的 12 个坐标单位视为约 2 米的观看半径。初始时序为 3 秒停留后可提示，8 秒进入细看，离开额外缓冲区 3 秒标记可能离开，连续 8 秒确认离开。

麦克风默认关闭。**Enable voice activity detection** 可在本轮显式启用本地语音活动检测，使用约 1 秒的内存缓冲区。它只检测语音活动，日志只保留状态和时间。关闭功能、结束导览或切出应用时停止捕获。讲解播放和紧随其后的短窗口内，检测器丢弃采样以减小扬声器回授。普通走动与听讲解全程可在麦克风关闭时完成。

每轮 Adaptive 在 `Application.persistentDataPath` 下的 `TempoGuide` 或 `TempoGuide-Test` 写入与研究 CSV 同名的 `.adaptive.jsonl`，包含匿名编号、情境状态、决策原因、提示、用户操作和播放事件。重新开始一轮会重置导览偏好。用 Unity 菜单 `Museum > Run Study Trigger Check` 或构建参数 `-study-trigger-check` 可验证策略时序、既有 Fixed 自动播放和 Adaptive 点播流程。真实交谈与环境噪声下的识别效果需要现场验证。

## 可选 Python AI 服务

在项目根目录使用 PowerShell：

```powershell
python -m venv Service/chatgpt_env
./Service/chatgpt_env/Scripts/python.exe -m pip install -r Service/requirements.txt
$env:OPENAI_API_KEY = "填入自己的密钥"
./Service/chatgpt_env/Scripts/python.exe Service/chatgpt_service.py
```

健康检查地址：`http://127.0.0.1:5000/chatgpt/status`。
服务沿用旧版 OpenAI SDK 接口，固定 `openai==0.28.1`；原始依赖列表留在
`Service/requirements-legacy.txt`，当前环境完整依赖记录在 `Service/requirements-lock.txt`。
AI 问答还需要可用密钥和有权限使用的模型；健康检查通过不代表在线模型调用已验证。
原 `object_detection.py` 是独立的 Mask R-CNN 实验，需要额外模型权重和依赖，不属于参观运行链路。
原语音合成改从 `AWS_ACCESS_KEY_ID`、`AWS_SECRET_ACCESS_KEY` 环境变量读取凭据。
不要把密钥写入代码或上传仓库。

## 原项目内容

保留原仓库的博物馆 FBX、画作纹理、导航网格、头像及演示场景。
电脑端入口复制自 `Scene_2D`，增加 `DesktopMuseumController`。
Unity 缓存、构建产物、Python 虚拟环境不提交 Git；Unity `.meta` 文件必须保留。

[原 README 参考视频](https://www.youtube.com/watch?v=CthF8c8qk4c&t=977s)

已移除上游失效且项目脚本未使用的 Ready Player Me WebView Git 依赖。
