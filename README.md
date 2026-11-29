# AIAA4435_project

基于 VirtuWander 的电脑端虚拟博物馆项目。

从 GitHub 克隆后要运行六情境形成性访谈，请参照 [形成性访谈构建与操作手册](Formative-demo使用说明.md)。三条件正式实验的操作见 [正式实验手册](TempoGuide_Formal_Experiment_Guide.md)。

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

确认离开时，Adaptive 会优先在当前句尾结束正在播放的讲解。若句尾超出收尾时限，就在附近的自然停顿结束，或做约 1 秒的淡出。JSON 中的 `DepartureWrapUpMax` 决定确认离开后最多再播多少秒，默认 `2.0`。设为 `0` 时立即停播。`X` 仍立即停止。日志中的 `narration_wrap_up` 记录收尾方式及预计持续时间。

麦克风默认关闭。**Enable voice activity detection** 可在本轮显式启用本地语音活动检测，使用约 1 秒的内存缓冲区。它只检测语音活动，日志只保留状态和时间。关闭功能、结束导览或切出应用时停止捕获。讲解播放和紧随其后的短窗口内，检测器丢弃采样以减小扬声器回授。普通走动与听讲解全程可在麦克风关闭时完成。

## 正式三条件实验

用 `Museum > Build Windows Formal Study` 生成 `Builds/FormalStudy-v2/AIAA4435_project.exe`。运行后按 **F2 → Formal experiment**，按招募顺序使用匿名编号 `P001`、`P002` 等。先勾选 **Rehearse all three rounds with test data** 走一次同样的流程。

1. 所有参与者先用同一幅练习画熟悉 Adaptive。按 **N** 找路，在画前停稳并面向作品约 3 秒，右侧会出现无声简介邀请。按 **E** 听英文简介，**R** 听细节，**P** 暂停或继续，**X** 停止。也可以全程安静看画。完成后按 **F8** 或 **Enter**，也可按 **Esc** 释放鼠标后点击 **Continue to Round 1**。
2. 每轮显示三幅作品名单。任意顺序参观，可以回访。进入共同的看画区域后，停下来面向作品约 1 秒即可计为到访，也可按 **K** 明确标记安静到访。讲解与到访计数相互独立。**N** 显示到推荐作品的方向，抵达时箭头收起。
3. 三轮各用一种策略和一套展品，由匿名编号自动配平。三种条件共用 **E/R/P/X/N/K** 和同一幅画的简介、细节、字幕与音量。Reactive 按需播放。Fixed 在区域内满 2 秒自动播一次简介。Adaptive 在稳定观看 3 秒后可提供无声简介提示，离开后按条件简短收尾。正式版采用单人协议，麦克风和主动迷路提示留在试测中。
4. 参观三幅后按 **F8** 或 **Enter**，也可按 **Esc** 释放鼠标后点击 **Finish and answer questions**。提前按会提示还有几幅未到访。填写四项 1–7 分评分，包括使用导览看画时是否感到自在，再选择推荐作品并描述记得的细节。提交后进入下一轮。观察员可按 **F9** 插入时间标记。**Ctrl+F2** 打开中止确认，确认后用原编号重试同一轮。

单测 Adaptive 可从 **F2 → Test mode → Set A → Adaptive → Start test** 进入，第一幅是《蒙娜丽莎》。默认参数下，播放中越过原画观看点 2 米又在 4 秒内返回，语音会继续。连续离开满 4 秒后，系统优先在接下来 2 秒内的句末或停顿处结束；没有合适停顿时淡出。三轮彩排界面显示本轮策略，P001 的第一轮是 Reactive。

正式版参数随构建打包，源文件为 `Assets/Resources/TempoGuideFormalTiming.json`。正式日志位于 `%USERPROFILE%\AppData\LocalLow\DefaultCompany\CamLLM\TempoGuide\Formal-v1`，彩排位于 `TempoGuide-Test\Formal-v1`。提交后的日志名为 `P001-round-1.study.jsonl`。中断的尝试保留带 `.partial` 的原始日志。每轮记录版本、参数、到访、干预、实际播放秒数、评分和推荐理由。

从项目根目录导出一轮一行的比较数据。新版日志标记为 `TempoGuide-formal-v2`，第四题导出为 `at_ease`。原有三题日志的 `at_ease` 留空。

```powershell
$runs = "$env:USERPROFILE\AppData\LocalLow\DefaultCompany\CamLLM\TempoGuide\Formal-v1"
python Service/study_validation.py export $runs "$env:TEMP\tempoguide-rounds.csv"
```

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

`.study.jsonl` 使用轮内时间。Adaptive 还记录情境和策略依据。旧 `.adaptive.jsonl` 与研究 CSV 可以保留用于历史分析。用 `Museum > Audit Study Narration` 查看各组音频长度，用 `Museum > Run Study Trigger Check` 或 `-study-trigger-check` 验证练习、正式三轮、中断重试、共用导航和问卷提交。真实语音与环境噪声下的识别效果需要现场试测。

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
