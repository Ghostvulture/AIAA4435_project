# TempoGuide 正式实验操作手册

每位参与者先练习一次，再完成三轮参观。每轮参观三幅作品，使用一种导览策略。程序根据匿名编号安排 Adaptive、Fixed、Reactive 的顺序和展品组。每轮结束后填写问卷并保存。

## 1. 启动和分配编号

1. 双击 [AIAA4435_project.exe](Builds/FormalStudy-v2/AIAA4435_project.exe)。如果要搬到另一台电脑，复制整个 `Builds/FormalStudy-v2` 文件夹。
2. 在博物馆界面按 **F2**，选择 **Formal experiment**。
3. 在 **Anonymous participant code** 输入按招募顺序分配的编号，例如 `P001`、`P002`。开始新参与者时用下一个未使用的正式编号，继续同一位参与者时用原编号。
4. 自己彩排时勾选 **Rehearse all three rounds with test data**。正式收数时取消勾选。两种模式各有自己的保存目录，彩排可以使用相同的编号。
5. 点击 **Start or resume assigned session**。首次进入通常先做练习，恢复已开始的会话则按同一编号继续未提交的轮次。彩排页面会显示本轮策略，正式页面只显示轮次。

**Test mode** 用于手动选择一组画和一种策略做单轮检查。要走完整三轮并练习问卷提交，请从 **Formal experiment** 勾选彩排进入。

## 2. 让参与者完成练习

1. 按 **N**，沿蓝色箭头走到练习画前。用 **WASD** 移动，用鼠标转向。
2. 停稳并面向画作约 3 秒，右侧会出现无声简介邀请。试按 **E** 听简介、**R** 听细节、**P** 暂停或继续、**X** 停止。也可以安静看画。
3. 左侧显示 **1/1 visited** 后按 **Enter** 进入第一轮说明。用鼠标操作时，先按 **Esc** 释放鼠标，再点击 **Continue to Round 1**。

## 3. 正式参观和问卷

每轮开始时，研究员可以照读同一段说明。

> 请参观本轮列出的三幅作品，顺序由你决定。每幅画看多久、要不要听讲解，都由你决定。参观结束后，你会回答几道关于导览体验的问题，并选一幅愿意推荐给朋友的作品，说说哪个细节让你选了它。

1. 点击 **Start round**。本轮三幅画列在左侧。参与者可以按任意顺序参观，也可以回访。
2. 在画前停稳并面向作品约 1 秒会记为到访，画名旁出现 **[Visited]**。也可以进入观看区后按 **K** 标记安静到访。可以全程安静看画。按 **N** 可显示或隐藏前往下一件推荐作品的蓝色箭头。
3. 左侧显示 **3/3 visited** 后按 **Enter** 打开问卷，也可按 **Esc** 后点击 **Finish and answer questions**。提前按会显示还差几幅。此电脑曾出现单按 **F8** 无响应，现场用 **Enter** 或按钮即可。
4. 回答以下四道题，每题 **1 = 非常不同意，7 = 非常同意**。

   | 界面题目 | 评价内容 |
   | --- | --- |
   | The guide interrupted what I wanted to do. | 导览是否打断了我想做的事 |
   | I could get guidance when I wanted it. | 我想要导览帮助时能否获得 |
   | I could control when to listen and when to look quietly. | 我能否自己决定何时听讲解、何时安静看画 |
   | I felt at ease viewing the artworks with this guide. | 有这个导览在，我看画时是否觉得自在 |

5. 选一幅愿意推荐给朋友的作品，写一句关于作品细节的理由。记不起来可以如实填写。点击 **Submit responses** 保存本轮。前两轮点 **Continue to next round**。第三轮看到 **All three rounds saved.** 即完成。
6. 点击 **Return to researcher setup**，再输入下一位参与者的编号。

### 常用按键

| 按键 | 功能 |
| --- | --- |
| **WASD** / 鼠标 | 移动 / 转向 |
| **Esc** / 单击场景 | 释放鼠标 / 恢复视角控制 |
| **N** | 显示或隐藏方向箭头 |
| **E** / **R** | 听简介 / 听细节 |
| **P** / **X** | 暂停或继续 / 立即停止 |
| **K** | 在画作观看区标记安静到访 |
| **Enter** | 完成练习或进入本轮问卷 |
| **F9** | 研究员在正式参观轮或彩排轮插入一个时间标记 |
| **Ctrl+F2** | 在正式参观轮、彩排轮或问卷页打开中止确认 |

## 4. 研究员现场参考

| 条件 | 默认表现 |
| --- | --- |
| **Reactive** | 参与者按 **E** 或 **R** 后播放。走出观看区时结束当前讲解。 |
| **Fixed** | 在观看区停留满约 2 秒，未触发过讲解的作品自动播一次简介。也可点播。走出观看区时结束当前讲解。 |
| **Adaptive** | 停稳并面向作品约 3 秒后可出现无声简介邀请，参与者选择是否播放。播放中短暂走开会继续播放。距离原观看点超过 2 米并持续 4 秒后开始收尾，最多继续 2 秒。 |

正式实验是单人自由看画。向参与者说明按键和任务，让他们自行决定何时听、停多久。遇到明显打断、异常停播或找路困难时，观察员可按 **F9**，另记参与者编号、轮次和发生的事。

Adaptive 的无声简介邀请以右侧大号高对比可点击按钮显示。原有时序保持不变：稳定观看约 3 秒出现，持续观看至约 8 秒时收起。按 E 或点击 Listen 接受，点击 Dismiss 关闭；离开观看区也会收起。暂停提示、关闭该展品提醒等主动控制仍然有效。按钮不自动播放、不抢鼠标；点击前可按 Esc 释放鼠标。

### 现场遇到问题

| 看到的情况 | 怎么处理 |
| --- | --- |
| 按 Enter 后提示 `Still to visit` | 看左侧哪幅还没有 **[Visited]**。回到那幅画前停稳并面向它，或在观看区按 **K**。 |
| 点不了右侧按钮 | 按 **Esc** 释放鼠标，再点按钮。 |
| **Submit responses** 不可点 | 检查四道评分题、推荐画作和理由是否都已填写。 |
| 这一轮需要重来 | 按 **Ctrl+F2 → End attempt**，回设置页用原编号和原模式重新进入。已提交的轮次会保留，本轮从头开始。误触中止时选 **Continue attempt**。 |
| 开始时提示该编号三轮已完成 | 核对是否选对正式或彩排模式。为新参与者开场时使用下一个未使用的正式编号。 |

## 5. 核验和导出数据

在 Windows 文件资源管理器地址栏粘贴对应路径，也可以在保存页点 **Copy saved log path** 查看该轮文件。

| 模式 | 保存位置 |
| --- | --- |
| 正式采集 | `%USERPROFILE%\AppData\LocalLow\DefaultCompany\CamLLM\TempoGuide\Formal-v1` |
| 三轮彩排 | `%USERPROFILE%\AppData\LocalLow\DefaultCompany\CamLLM\TempoGuide-Test\Formal-v1` |

每位完成的参与者应有三个已提交文件，例如 `P001-round-1.study.jsonl`、`P001-round-2.study.jsonl`、`P001-round-3.study.jsonl`。带 `.partial.study.jsonl` 的是未提交的尝试。新版仍使用上述目录，日志中的 `protocol` 为 `TempoGuide-formal-v2`。

在项目根目录打开 PowerShell，运行以下命令导出正式数据，每轮一行。

```powershell
$runs = Join-Path $env:USERPROFILE 'AppData\LocalLow\DefaultCompany\CamLLM\TempoGuide\Formal-v1'
$csvPath = Join-Path $env:TEMP ('tempoguide-rounds-' + (Get-Date -Format 'yyyyMMdd-HHmmss') + '.csv')
python Service/study_validation.py export $runs $csvPath
Write-Output $csvPath
```

第四题对应 CSV 的 `at_ease` 列。早期三题日志的这一列为空。
