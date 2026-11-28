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

`N` 显示或隐藏通往下一件画作的 NavMesh 箭头。只有在访客请求方向后才绘制箭头。长时间没有路线进展且反复折返或转向时，系统可能显示一次无声导航提示。默认将旧场景的 12 个坐标单位视为约 2 米的观看半径。初始时序为 3 秒停留后可提示，8 秒进入细看，离开额外缓冲区 3 秒标记可能离开，连续 8 秒确认离开。

直接编辑 `Assets/StreamingAssets/TempoGuideAdaptiveTiming.json` 中的数字。每次开始 Adaptive 导览时重新读取，并把实际使用的参数写入本轮日志。试测中按 `F2` 返回 **Test mode** 后重新点 **Start test** 即可应用新值。缺少的字段取 `DesktopMuseumController` 的 **Adaptive Timing** 值。如果 JSON 格式或参数有误，启动界面会显示原因。新构建的 Windows 版可直接编辑 `AIAA4435_project_Data/StreamingAssets/TempoGuideAdaptiveTiming.json`。

确认离开时，Adaptive 会优先在当前句尾结束正在播放的讲解。若句尾超出收尾时限，就在附近的自然停顿结束，或做约 0.25 秒的淡出。JSON 中的 `DepartureWrapUpMax` 决定确认离开后最多再播多少秒，默认 `2.0`。设为 `0` 时立即停播。`X` 仍立即停止。日志中的 `narration_wrap_up` 记录收尾方式及预计持续时间。

麦克风默认关闭。**Enable voice activity detection** 可在本轮显式启用本地语音活动检测，使用约 1 秒的内存缓冲区。它只检测语音活动，日志只保留状态和时间。关闭功能、结束导览或切出应用时停止捕获。讲解播放和紧随其后的短窗口内，检测器丢弃采样以减小扬声器回授。普通走动与听讲解全程可在麦克风关闭时完成。

## Stage 3 试测与标注

三种条件共用 `E` 简介、`R` 细节、`P` 暂停或恢复、`X` 停止、`N` 导航和 `K` 跳过。Reactive 等待点播，Fixed 在展品区停留 2 秒后播放简介，Adaptive 依据情境提供无声提示。三种条件都在用户请求导航时显示蓝色箭头。正式实验使用原先按匿名编号分配的条件和展品顺序，每组展品可以匹配到三种条件。导览播放同一展品时复用同一个音频和脚本。

1. 在 **Test mode** 选条件和展品组。让访客试走，观察员在情境变化时按 `F9`，结束按 `F2` 或 `F8`。返回 Test mode 后点 **Copy log path**。默认文件夹在 Windows 的 `%USERPROFILE%\AppData\LocalLow\DefaultCompany\CamLLM\TempoGuide-Test`，正式实验写入旁边的 `TempoGuide`。
2. 用下列 `template` 命令按标记生成标注表。`start_s` 和 `end_s` 从本轮导览开始计时，可以按观察记录修改。区间采用 `[start_s, end_s)`，同一时段如同时出现细看和交谈，可在同一行标记两列。用 `1`、`0` 或留空分别表示发生、未发生和未知。`left=1` 标在持续离开的那一段，把可能的系统停止延迟也包含在时间范围内。
3. `wanted_help` 填 `overview`、`detail`、`navigation`、`none`，或在不清楚时留空。向访客核实当时的意图。`unwanted_channels` 填 `visual`、`speech`、`both` 或 `none`，表示该片段内哪些主动打扰不受欢迎，未知时留空。只填写实际观察或核实的片段，`note` 可记录细节。
4. 用 `report` 对齐人工标注和系统日志，查看情境误判、漏判、主动打扰、漏掉的帮助机会和响应延迟。报告会列出对应时间和决策原因。编辑 `TempoGuideAdaptiveTiming.json` 后用另一轮试走复核，报告会注明每轮的阈值配置。

试走可从 Set B 或 C 开始。让访客先路过一件画作，再停下安静观赏，随后按 `E` 点播并短暂走开、返回，最后持续离开。用另一段测试在展品区外找路，先等提示再按 `N`。交谈场景单独测试，征得同意后在 Adaptive 面板开启语音活动检测，依次观察交谈、短暂停顿和交谈中按 `E` 的响应。观察员在每个阶段开始和结束时按 `F9`，走完后向访客确认关键时刻的意图。

在项目根目录运行，替换 `$run` 为复制的路径。只需 Python 3.10 或更新版本。

```powershell
$run = 'C:\path\to\run.study.jsonl'
python Service/study_validation.py template $run "$env:TEMP\annotations.csv"
# 填写并保存 annotations.csv 后运行
python Service/study_validation.py report $run "$env:TEMP\annotations.csv" --output "$env:TEMP\pilot-report.md"
```

`.study.jsonl` 使用轮内时间，三种条件都记录提示、点播、导航和问卷结果，Adaptive 还记录情境和策略依据。旧 `.adaptive.jsonl` 与研究 CSV 可以保留用于历史分析。用 `Museum > Audit Study Narration` 查看各组音频长度，用 `Museum > Run Study Trigger Check` 或 `-study-trigger-check` 检查三条件的播放、导航、日志和相互冲突的情境。真实语音与环境噪声下的识别效果需要现场试测。

当前音频审计中，A/B/C 三组简介总长为 69.83 / 81.95 / 70.92 秒，细节总长为 146.02 / 73.22 / 65.70 秒。正式实验若比较收听时长或内容记忆，应记录并纳入展品组差异。任意一个完整的六人分配区块里，每组展品与每种条件各配对两次。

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
