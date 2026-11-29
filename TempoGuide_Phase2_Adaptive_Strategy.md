# TempoGuide Phase 2：基于 Formative Study 的 Adaptive Strategy 设计方案

**项目：** TempoGuide — When Should an AI Tour Guide Speak?  
**研究定位：** Timing-aware, mixed-initiative multimodal guidance across exhibit visits  
**原型环境：** Unity 2022.3  
**核心架构：** SENSE → ESTIMATE → DECIDE → REPAIR  
**版本说明：** 本文是 Phase 2 的设计方案。文中阈值均为原型初始参数，尚未经过验证，不应视为 Formative Study 得出的实证结论。

---

## 1. 设计目标与核心立场

TempoGuide 不应只是一个根据用户位置自动播放讲解的 Location-aware Tour Guide，而应是一个能够感知参观情境、估计当前介入是否合适、选择介入方式，并允许用户随时纠正的 Mixed-Initiative Guide。

Formative Study 最重要的设计启示是：

> **Interest ≠ Receptivity：用户对展品感兴趣，不代表用户此刻希望听 AI 讲解。**

因此，系统需要分别处理两个问题：

1. **Context Estimation：** 用户现在可能处于什么参观情境？
2. **Intervention Decision：** 在当前情境下，AI 应该讲话、提供无声提示、延迟介入，还是保持安静？

不能仅凭靠近展品、持续注视或停留时间推断用户愿意听讲解。

### 1.1 Phase 2 的目标

Phase 2 在 Unity 中实现一个轻量、透明、可解释的规则式 Adaptive Policy，验证低成本 VR 行为信号和显式用户选择能否支持适时介入。

Phase 2 不以训练新的意图识别模型或开发新的 LLM 内容生成方法为目标。系统首先采用规则和时间条件；LLM 主要负责生成展品内容及回答用户问题，Policy Engine 负责决定何时、是否以及以何种形式介入。

### 1.2 设计原则

| ID | Design Requirement | 设计要求 |
|---|---|---|
| DR1 | No Interest-to-Speech Assumption | 不允许仅凭靠近、注视或停留触发语音 |
| DR2 | User-Controlled Progression | 用户决定是否从简介进入深入讲解 |
| DR3 | Context-Sensitive Interruptibility | 交谈、欣赏等情境具有不同的语音介入门槛 |
| DR4 | Proactive but Conservative | 在可能需要帮助时提供帮助，但不确定时优先采用低干扰方式 |
| DR5 | Intent-Sensitive Departure | 区分短暂转头、疑似离开和持续离开展品 |
| DR6 | Immediate and Persistent Repair | 用户能够立即纠正系统，系统尊重其后续偏好 |

---

## 2. Formative Study 发现与证据边界

### 2.1 数据来源与注意事项

本方案依据已提供的 Formative Study 反馈汇总、F001–F003 参与者 JSON，以及 TempoGuide Revised Research Proposal。

**重要的数据质量说明：** 汇总 CSV 中 F005 的来源标注为“模拟示例／来源待核实”。因此，F005 可作为额外的设计参考，但不应与来源已确认的参与者反馈等权计入参与者数量或主题频次。正式报告中应先核实 F005 来源。

当前 Formative Study 样本规模较小，以下发现应表述为 *formative-study-informed design insights*，而不是普遍适用或已得到统计验证的用户行为规律。

### 2.2 六类参观情境的发现

| 情境 | 反馈中出现的需求与顾虑 | 对策略设计的启示 |
|---|---|---|
| A. 接近展品 | 有参与者希望及时获得简介；也有人希望先自己看一会儿。靠近可能只是路过、调整位置或等待他人 | 接近不能直接触发语音；可考虑可选的无声简介入口 |
| B. 简介之后 | 有人希望继续讲解，但也有人认为简介结束后应停下来，由自己决定是否深入 | Overview 结束后不默认自动升级为 Detailed Explanation |
| C. 细看作品 | 用户可能正在欣赏、思考、发呆，也可能想了解细节；持续朝向作品不能区分这些意图 | Focused Viewing 默认安静；细节解释由用户主动请求或选择 |
| D. 准备离开 | 有人希望立即停止，有人接受极短收尾；转身或离开展品不一定意味着完全不想了解 | 使用持续离开判断；停止或简短收尾，并保留进度 |
| E. 岔路口 | 用户可能希望知道两边分别有什么，而不希望 AI 替自己选择；折返也可能是比较作品或寻找同伴 | 提供可选的方向信息；只有明确求助时才主动提供语音导航 |
| F. 同伴交谈 | 多数反馈反对 AI 直接插话；有人接受停顿后询问，也有人更喜欢无声提示 | 交谈期间抑制非请求语音；短暂停顿不等于对话结束 |

### 2.3 关键主题

#### Finding 1：靠近和停留只能表明可能存在注意力，不能证明用户需要讲解

参与者指出，靠近可能只是路过；停留可能是发呆、休息、等朋友或调整位置。因此，不应使用简单规则：

```text
Near Exhibit + Dwell > Threshold → Speak
```

更合适的策略是把这些信号作为情境估计的输入，在不确定时提供可选提示或保持安静。

#### Finding 2：用户希望掌握讲解深度的选择权

简介结束后，用户可能想继续听，也可能想自己寻找刚才提到的细节，或已经失去兴趣。系统应把 Overview 和 Detailed Explanation 视为两个独立的交互阶段。

#### Finding 3：Silent 不等于系统没有提供帮助

无声提示、可选讲解入口、方向箭头和用户可访问的控制按钮，都是低干扰的帮助方式。系统的介入形式不应只有“语音讲解”和“完全不做任何事”两种。

#### Finding 4：不同情境的语音容忍度不同

欣赏作品时，用户可能希望安静；与同伴交谈时，不希望 AI 直接打断；寻找路线时，则可能更需要及时帮助。系统应根据当前情境调整介入方式。

#### Finding 5：Repair 是 Adaptive Strategy 的组成部分

用户提出 Pause、Stop、Less Detail、Snooze、Resume 和本展品不再提醒等控制需求。系统不仅要执行当前操作，还要区分临时暂停、当前讲解停止和对某件展品的持续 opt-out。

---

## 3. 总体架构：SENSE → ESTIMATE → DECIDE → REPAIR

```mermaid
flowchart TD
    A["SENSE<br/>VR signals and explicit input"] --> B["ESTIMATE<br/>Context, intent candidates and confidence"]
    B --> C["DECIDE<br/>Speak / Offer / Defer / Silent"]
    C --> D["REPAIR<br/>Pause / Stop / Snooze / Less Detail / Resume"]
    D --> E["Update session and exhibit preferences"]
    E --> B
```

### 3.1 SENSE — Multimodal Signals

收集低成本 VR 信号和用户显式输入：

| Signal | 获取方式 | 用途 |
|---|---|---|
| Position | Unity Transform | 用户在展厅中的位置 |
| Exhibit Proximity | 用户与展品锚点之间的距离 | 判断用户是否进入展品附近 |
| Head Direction | XR Camera Forward / 头部朝向 | 判断用户大致朝向 |
| Direction Dwell | 朝向某展品或方向的持续时间 | 判断朝向是否稳定 |
| Movement Speed | 相邻时间窗口的位置差分 | 区分移动与停留 |
| Revisiting / Path Changes | 位置轨迹与展品访问记录 | 发现折返或路径不确定的候选情况 |
| Speech Activity | 本地 Voice Activity Detection (VAD) | 判断是否存在语音活动 |
| Explicit User Input | UI 按钮或明确语音请求 | 获取用户直接表达的意图 |

**信号使用边界：**

- 如果没有 Eye Tracking，只能称为 `Head Direction` 或 `Viewing Direction`，不能称为 Eye Gaze。
- 头部朝向不等于用户正在看某个具体细节。
- Speech Activity 只用于判断是否存在语音活动，不推断谈话内容。
- 建议本地运行 VAD，只记录活动状态和时间戳，不保存原始音频、不进行语义转录；向参与者清楚说明传感器用途，并提供关闭选项。
- 位置、朝向、停留和移动应联合解释，不能将单一行为直接等同于意图。

### 3.2 ESTIMATE — Visitor Context

不建议使用一个互斥的单标签分类器。用户可能同时处于多个情境，例如一边欣赏作品一边与同伴交谈。建议维护并行状态变量：

```text
VisitorContext:
    navigation_need
    exhibit_attention
    social_activity
    departure_status
    guidance_receptivity
    confidence
```

| Variable | 候选状态 | 主要依据 |
|---|---|---|
| Navigation Need | Normal / Possible Lost / Explicitly Lost | 路径变化、折返、方向不确定、主动求助 |
| Exhibit Attention | Exploring / Approaching / Focused / Leaving | 距离、朝向、停留和移动 |
| Social Activity | Quiet / Speaking | VAD 活动状态 |
| Departure Status | At Exhibit / Possibly Leaving / Left | 距离变化、移动方向和持续时间 |
| Guidance Receptivity | Unknown / Opt-in / Opt-out / Explicit Request | 用户选择、显式请求和 Repair 操作 |
| Confidence | Low / Medium / High，或数值 | 当前判断所依据的信号一致性 |

**关键约束：** `guidance_receptivity` 必须与 `exhibit_attention` 分开。用户可以处于 `Focused`，同时 `guidance_receptivity = Unknown`。不能因为用户持续看展品，就自动把其 receptivity 更新为 Opt-in。

### 3.3 初始阈值（待验证）

以下数值是 Unity 原型的起始参数，属于设计假设，不是参与者研究得出的心理学阈值。应通过试运行和 Wizard-of-Oz 标注调整。

| Signal / Condition | 初始值 | 解释 |
|---|---:|---|
| Exhibit Proximity | 2.0 m | 进入展品附近的候选范围 |
| Direction Dwell | 3 s | 头部朝向展品持续稳定 |
| Focused Viewing Candidate | 8 s | 进入可能的细看状态 |
| Possible Lost Candidate | 15 s | 持续出现路径或方向不确定的候选状态；不能只靠静止判断 |
| Departure Candidate | 3 s | 开始疑似离开展品 |
| Confirmed Departure | 8 s | 持续远离展品或离开展品区域 |
| Speech Active | 连续 0.5 s | 确认语音活动 |
| Speech Inactive | 连续 2 s | 确认语音活动结束 |

建议对状态切换使用时间窗口、滞回（hysteresis）和最短持续时间，避免传感器噪声导致状态频繁抖动。以上阈值应集中配置，不要散落在多个脚本中。

---

## 4. DECIDE — Adaptive Intervention Policy

### 4.1 介入动作集合

策略输出不应只是 Speak / Silent 二元选择。建议定义：

| Action | 含义 | 典型用途 |
|---|---|---|
| `SPEAK` | 播放语音内容 | 用户明确请求或选择讲解 |
| `OFFER` | 显示无声、可选提示 | 可能需要帮助，但意图不确定 |
| `DEFER` | 延迟当前介入，等待更合适时机 | 用户正在交谈或当前不适合讲话 |
| `SILENT` | 不主动干预 | 默认状态、细看作品、用户 opt-out |
| `STOP` | 停止当前语音 | 用户要求停止或确认离开展品 |
| `PAUSE` | 暂停当前讲解 | 用户临时不想听 |
| `RESUME` | 恢复讲解 | 用户主动恢复 |

### 4.2 决策优先级

信号冲突时，采用明确的优先级。用户显式控制优先于系统推断。

1. **Explicit User Commands**：用户明确要求 Stop、Pause、Resume、Ask 或导航时，执行相应操作。
2. **Hard Suppression Conditions**：全局关闭、当前展品 opt-out、当前会话 snooze 或 paused 状态，阻止非必要主动语音。
3. **Social / Interruptibility Conditions**：检测到语音活动时，抑制非请求语音；不要因为短暂停顿就自动插话。
4. **Explicit Help Need**：用户明确求助或提问时提供对应帮助。若用户明确向 AI 发出请求，可回应；不能仅因检测到有人说话就假设是在向 AI 提问。
5. **Inferred Context**：根据接近展品、疑似迷路、离开展品等信号提供低干扰帮助。
6. **Default**：保持安静。

### 4.3 情境策略

#### A. Approaching Exhibit — 接近展品

**目标：** 在用户可能开始参观一件作品时，让其容易发现讲解入口，但不因为接近就自动播放语音。

| 条件 | 系统行为 |
|---|---|
| 仅仅靠近展品 | 不讲话 |
| 靠近并满足短暂停留条件 | 显示可选的无声简介提示 |
| 用户主动选择简介 | 播放简短 Overview |
| 用户继续移动离开 | 撤销或隐藏提示，不讲话 |
| 当前展品已设置 Never for This Exhibit | 不显示主动提示 |

推荐默认流程：

```text
Enter exhibit proximity
    ↓
Wait for stable dwell / orientation evidence
    ↓
Show optional silent cue
    ↓
User selects Overview → Generate and play short introduction
No response → Remain silent; do not repeatedly prompt
Leaves area → Dismiss cue
```

提示文案示例：

> Would you like a brief introduction?

这里的无声提示是可选入口，不是要求用户必须选择的确认弹窗。用户没有响应时，不应周期性重复询问。

#### B. After Overview — 简介结束之后

**目标：** 让用户决定是否深入了解，避免自动连续播放。

推荐流程：

1. Overview 播放结束。
2. 系统进入等待状态。
3. 提供可选的深入讲解入口或细节主题选项。
4. 用户选择后，才播放 Detailed Explanation。
5. 用户没有操作，则保持安静，不重复询问。

可选内容主题可以包括：

- Background
- Story
- Artistic Details
- Historical Context

这些选项对应参与者对不同讲解角度和细节选择的需求。

```mermaid
flowchart TD
    A["Overview completed"] --> B["Enter waiting state"]
    B --> C["Show optional detail entry"]
    C --> D{"User chooses a topic?"}
    D -->|Yes| E["Play selected detailed explanation"]
    D -->|No response| F["Remain silent"]
    E --> G["Wait for user control or next context"]
    F --> G
```

用户持续看着展品，不构成自动升级到详细讲解的依据。

#### C. Focused Viewing — 细看与欣赏

**默认策略：Silent。**

```text
IF exhibit_attention == Focused
AND guidance_receptivity == Unknown:
    action = SILENT
```

| 用户行为 | Adaptive Response |
|---|---|
| 长时间看同一件作品 | 不自动讲话 |
| 头部朝向作品某个方向 | 不自动解释具体细节 |
| 主动询问细节 | 回答对应问题 |
| 点击帮助入口 | 提供细节主题选项 |
| 当前展品 opt-out | 不再主动提示 |

建议保留一个用户随时可访问的入口，例如 `Ask about this artwork`。这使用户无需等待系统猜测自己是否看不懂作品。

如果用户此前主动选择了详细讲解，可以按其明确选择继续执行，但 Pause、Stop、Opt-out 和 Social Suppression 等控制仍然有效。

#### D. Leaving Exhibit — 准备离开展品

**目标：** 避免用户已经准备离开时，AI 仍继续播放长篇讲解。

| 条件 | 系统行为 |
|---|---|
| 头部短暂转向其他方向 | 不处理 |
| 短暂离开展品区域 | 延迟判断 |
| 持续远离并确认离开展品 | 停止当前讲解，或在合适边界做极短收尾 |
| 当前讲解已接近结束 | 可简短收尾 |
| 用户希望稍后继续 | 保存讲解进度 |

建议提供短收尾与进度保留，而不是强制播完全部内容。不要在已经停止后不断提醒用户回来继续。

#### E. Navigation — 岔路口与可能迷路

折返、反复转头或停留不应单独作为迷路的充分证据。用户可能在比较展品、寻找同伴或自由探索。

建议区分：

| 导航状态 | 判断 | 系统行为 |
|---|---|---|
| Normal | 正常参观 | 不干预 |
| Possible Lost | 多个路径/方向信号持续显示不确定 | 无声显示导航帮助入口 |
| Explicitly Lost | 用户明确要求找路或寻找特定展品 | 提供对应路线或语音帮助 |

在岔路口，优先介绍两侧分别有什么，而不是替用户决定走哪边。例如：

- Left: Historical Paintings
- Right: Modern Art

如果用户明确说要寻找某件作品，才提供具体路线指引。方向箭头应标明对应展区，避免让用户误以为系统要求其遵循固定路线。

#### F. Social Interaction — 同伴交谈

**默认策略：抑制非请求语音。**

```text
IF speech_activity == Active:
    Block unsolicited voice output
    Keep optional visual controls available
```

具体规则：

- 检测到语音活动时，不主动播放讲解。
- 不直接插话。
- 不因为短暂停顿就自动开口。
- 用户仍可通过明确的 UI 操作请求 AI 帮助。
- 对话结束后，不自动补播之前未播放的内容。
- VAD 只判断语音活动，不推断谈话内容或谈话对象。

即使 Speech Inactive 持续一段时间，也不应自动认定用户已经结束交流。初版更适合保持无声提示或等待用户主动操作。

### 4.4 统一策略表

| Context | 默认行为 | 可升级行为 | 禁止行为 |
|---|---|---|---|
| Approaching | 无声简介提示 | 用户选择后讲解 | 靠近即自动讲话 |
| After Overview | 可选深入入口 | 用户选择后深入讲解 | 自动连续播放 |
| Focused Viewing | 保持安静 | 用户主动询问 | 根据停留时间自动讲解 |
| Leaving | 停止或简短收尾 | 保存进度 | 忽略离开继续讲话 |
| Possible Lost | 无声导航提示 | 用户选择后提供方向 | 自动认定迷路 |
| Explicitly Lost | 提供帮助 | 按请求语音导航 | 替用户决定参观路线 |
| Social | 保持安静 | 用户明确请求时回应 | 直接插话 |

---

## 5. REPAIR — 用户纠正与偏好更新

Repair 不只是关闭当前讲解，而是让用户能够纠正当前行为，并控制后续介入。

### 5.1 Immediate Controls

| Control | 行为 |
|---|---|
| Pause | 暂时暂停当前讲解 |
| Stop Speaking | 立即停止当前语音 |
| Less Detail | 缩短后续讲解或降低细节程度 |
| Resume | 恢复已暂停的讲解 |
| Snooze | 在指定时间或当前场景窗口内暂缓主动提示 |
| Never for This Exhibit | 当前展品不再主动提示 |

Pause 与 Stop 应明确区分：Pause 保留可恢复状态；Stop 结束当前播放。Never for This Exhibit 是针对特定展品的 opt-out，不应自动变成全局静音。

### 5.2 Preference Update

| 用户操作 | 更新变量 | 后续行为 |
|---|---|---|
| Stop Speaking | Current interaction stopped | 停止当前语音 |
| Pause | `paused = true` | 暂停，等待恢复 |
| Less Detail | `detail_level = brief` | 后续内容缩短 |
| Snooze | `snooze_until` / `snooze_scope` | 在指定范围内不主动提示 |
| Never for This Exhibit | `exhibit_opt_out = true` | 当前展品不再主动提示 |
| Resume | `paused = false` | 恢复讲解 |

### 5.3 Preference Scope

建议 Phase 2 先支持三个范围：

1. **Current Interaction**：仅影响当前讲解。
2. **Current Exhibit**：影响当前展品。
3. **Current Tour**：影响本次参观剩余时间。

暂时不需要实现跨多次参观会话的长期个性化学习，以减少实现复杂度，并便于 Phase 3 控制参与者的初始条件。

---

## 6. 完整决策流程与伪代码

### 6.1 Decision Flow

```mermaid
flowchart TD
    A["Receive VR signals"] --> B["Update visitor context"]
    B --> C{"Explicit user command?"}
    C -->|Yes| D["Execute requested action"]
    C -->|No| E{"User opted out / paused / snoozed?"}
    E -->|Yes| F["Remain silent or paused"]
    E -->|No| G{"Speech activity?"}
    G -->|Yes| H["Suppress unsolicited speech"]
    G -->|No| I{"Explicitly requesting help?"}
    I -->|Yes| J["Provide requested assistance"]
    I -->|No| K{"Possible lost?"}
    K -->|Yes| L["Offer silent navigation cue"]
    K -->|No| M{"Leaving exhibit?"}
    M -->|Yes| N["Stop or briefly conclude"]
    M -->|No| O{"Near exhibit?"}
    O -->|Yes| P["Offer optional overview"]
    O -->|No| Q{"Focused viewing?"}
    Q -->|Yes| R["Stay silent"]
    Q -->|No| S["Remain available"]
    D --> T["Update state and log decision"]
    F --> T
    H --> T
    J --> T
    L --> T
    N --> T
    P --> T
    R --> T
    S --> T
    T --> B
```

### 6.2 参考伪代码

```python
def adaptive_policy(context, preferences, user_input):

    # 1. Explicit user commands have highest priority
    if user_input == "STOP":
        stop_speech()
        return "STOP"

    if user_input == "PAUSE":
        pause_speech()
        return "PAUSE"

    if user_input == "RESUME":
        resume_speech()
        return "RESUME"

    if user_input == "ASK":
        return "ANSWER_REQUEST"

    if user_input == "REQUEST_NAVIGATION":
        return "PROVIDE_NAVIGATION"

    # 2. Persistent suppression preferences
    if preferences.global_opt_out:
        return "SILENT"

    if preferences.current_exhibit_opt_out:
        return "SILENT"

    if preferences.snoozed:
        return "SILENT"

    if preferences.paused:
        return "PAUSE"

    # 3. Social / interruptibility suppression
    if context.speech_active:
        return "SILENT"

    # 4. Explicit need for navigation help
    if context.explicitly_lost:
        return "OFFER_NAVIGATION"

    # 5. Inferred navigation uncertainty
    if context.possible_lost:
        return "OFFER_SILENT_NAVIGATION"

    # 6. Departure
    if context.confirmed_departure:
        return "STOP_OR_SHORT_CONCLUDE"

    # 7. Arrival
    if context.near_exhibit:
        return "OFFER_OVERVIEW"

    # 8. Focused viewing
    if context.focused_viewing:
        return "SILENT"

    # 9. Conservative default
    return "SILENT"
```

**实现注意：**

- `near_exhibit` 应由 proximity 与稳定停留等条件共同产生，而不是只依赖距离。
- `possible_lost` 不应由静止或折返单一信号产生。
- 用户明确请求应绕过普通的推断式介入限制，但仍需尊重明确的全局关闭等控制。
- 正在交谈时抑制的是 unsolicited speech；用户明确向 AI 发出请求时，可以回应。
- Policy 每次决策应有明确原因码，便于调试和研究分析。

---

## 7. Unity 2022.3 实现结构

不建议把所有逻辑写在一个 MonoBehaviour 中。建议拆分为以下模块：

```mermaid
flowchart TD
    A["XR / Unity Sensors"] --> B["VisitorSensorManager"]
    B --> C["VisitorContextEstimator"]
    C --> D["AdaptivePolicyEngine"]
    E["PreferenceManager"] --> D
    F["User Input / Repair UI"] --> E
    F --> D
    D --> G["GuideInteractionManager"]
    G --> H["LLM Content Generation"]
    G --> I["TTS / Audio"]
    G --> J["Silent UI / Navigation Cue"]
    B --> K["EventLogger"]
    C --> K
    D --> K
    E --> K
```

### 7.1 模块职责

| Module | 职责 |
|---|---|
| `VisitorSensorManager` | 收集位置、头部朝向、移动速度、展品距离和 VAD 状态 |
| `VisitorContextEstimator` | 计算 Dwell、Navigation Need、Focused Viewing、Departure 等候选状态 |
| `AdaptivePolicyEngine` | 执行优先级规则、时间条件和介入决策 |
| `GuideInteractionManager` | 管理 LLM 请求、TTS、UI 提示、讲解播放和停止 |
| `PreferenceManager` | 保存当前交互、当前展品和当前 Tour 的用户偏好 |
| `EventLogger` | 记录信号、状态估计、策略决策、原因码和用户操作 |

### 7.2 LLM 的职责边界

**不要让 LLM 决定是否应该主动讲话。**

建议职责划分：

| Component | Responsibility |
|---|---|
| Adaptive Policy Engine | 决定何时介入、是否介入、采用何种形式 |
| LLM | 生成展品介绍、回答问题、组织不同深度的内容 |
| TTS | 将文本转换为语音 |
| Unity UI | 展示无声提示、方向箭头和用户控制选项 |

示例：

```text
Policy:
    action = OFFER_OVERVIEW

User:
    accepts overview

LLM:
    generate short introduction

TTS:
    play introduction
```

这样可以避免 LLM 在内容生成过程中自行决定是否打断用户，也能使 Phase 3 的三个实验条件更容易保持内容一致。

### 7.3 Event Logging

每次策略决策至少记录：

```json
{
  "timestamp": 123.45,
  "exhibit_id": "exhibit_01",
  "signals": {
    "distance": 1.5,
    "dwell_time": 12.0,
    "movement_speed": 0.02,
    "speech_active": false
  },
  "estimated_context": {
    "exhibit_attention": "focused",
    "navigation_need": "normal",
    "social_activity": "quiet"
  },
  "decision": "silent",
  "reason": "focused_viewing_default_silent",
  "user_action": null
}
```

建议记录：

- 时间戳与展品 ID；
- 原始或预处理后的非敏感行为信号；
- Context Estimator 输出及置信度；
- Policy Action 与 Reason Code；
- 用户是否接受、忽略、关闭或修正；
- 讲解开始、结束、暂停和恢复时间；
- 当前偏好范围与状态。

不要记录非研究所需的原始语音内容。事件日志应使用参与者匿名 ID，并按研究伦理和数据管理要求保存。

---

## 8. Wizard-of-Oz 与规则验证

Phase 2 的规则不能仅凭设计者直觉认定有效。建议将系统状态估计与人工标注对照。

### 8.1 验证流程

1. 系统运行并记录传感器信号、状态估计和策略决策。
2. 研究人员根据现场观察或经同意的视频记录，对参观情境进行独立标注。
3. 对照系统估计与人工标注。
4. 检查错误判断是否导致不必要的主动介入或错过帮助。
5. 调整阈值、持续时间和优先级规则，再进行试运行。

### 8.2 重点验证问题

| 需要验证的问题 | 可能的错误 |
|---|---|
| Focused Viewing 是否可靠？ | 将发呆或等待误判为细看 |
| Possible Lost 是否可靠？ | 将自由探索、比较作品或找朋友误判为迷路 |
| Social Activity 是否可靠？ | 将环境声音误判为用户交谈，或漏检交谈 |
| Departure Detection 是否可靠？ | 因短暂转头或移动过早停止讲解 |
| Arrival Detection 是否合适？ | 用户只是路过或调整位置，却收到提示 |

建议使用混淆矩阵、Precision / Recall 或逐情境错误分析描述状态估计表现。对于小样本的原型验证，应强调错误案例和可解释性，不要过度声称分类准确率具有普遍性。

---

## 9. Phase 3 Evaluation：与 RQ3 对齐

Phase 3 计划采用 within-subjects evaluation，让参与者完成三个 counterbalanced tours：

| Condition | 策略 | 预期特点 |
|---|---|---|
| A. Reactive-only | 只有用户主动请求时才讲解 | 用户控制强，但可能错过主动帮助机会 |
| B. Fixed-proactive | 每件展品固定触发简介，或在固定停留时间后触发 | 主动性强，但可能造成不必要打扰 |
| C. Adaptive TempoGuide | 使用 Context + Preferences + Repair Policy | 根据情境调整介入方式 |

尽可能在三种条件下匹配展品事实、可用解释层级和讲解长度，避免将内容差异误认为策略差异。

### 9.1 建议评估指标

| Dimension | Metric | 研究目的 |
|---|---|---|
| Experience | Perceived Disruption | 是否减少不必要打扰 |
| Experience | Helpfulness | 提供的帮助是否有用 |
| Experience | Agency | 用户是否保留主动权 |
| Experience | Trust | 用户是否信任系统 |
| Experience | IPQ / NASA-TLX | Presence 与 workload |
| Performance | Wayfinding Success / Time | 是否保留及时导航能力 |
| Performance | Exhibit Recall | 是否影响展品信息记忆 |
| Behavior | Unsolicited Interventions | 主动干预次数 |
| Behavior | Dismissal / Snooze / Stop Rate | 是否存在错误介入 |
| Behavior | Help Delay | 用户需要帮助到获得帮助的时间 |

### 9.2 两个关键行为指标

**Unnecessary Intervention Rate**

\[
\text{Unnecessary Intervention Rate}
=
\frac{\text{Unwanted unsolicited interventions}}
{\text{Total unsolicited interventions}}
\]

用于衡量主动介入中有多少是不受欢迎的。需要通过用户反馈或人工标注判断“unwanted”，不能仅凭系统自己的判断。

**Missed-help Opportunity Rate**

\[
\text{Missed-help Opportunity Rate}
=
\frac{\text{Missed help opportunities}}
{\text{Total annotated help opportunities}}
\]

用于衡量系统是否因为过于保守而错过必要帮助。需要先定义并人工标注 help opportunity。

应分别报告各条件的干预暴露量。否则 Adaptive 可能只是因为讲话更少而获得较低的打扰评分，不能据此证明其时机判断更准确。

---

## 10. Phase 2 开发优先级

建议分三个阶段开发，避免一开始实现过多复杂功能。

### Stage 1 — Core Adaptive Timing（P0）

最小可验证原型：

- [ ] Position / Proximity / Head Direction
- [ ] Dwell Time / Movement Detection
- [ ] Approaching Exhibit Detection
- [ ] Overview → Optional Detail
- [ ] Focused Viewing → Silent
- [ ] Pause / Stop / Less Detail / Resume
- [ ] Event Logging
- [ ] 基本的状态时间窗口与防抖逻辑

### Stage 2 — Context-aware Assistance（P1）

- [ ] VAD / Social Interaction Detection
- [ ] Departure Detection
- [ ] Possible Lost Detection
- [ ] Silent Navigation Cue
- [ ] Snooze / Never for This Exhibit
- [ ] Preference Management
- [ ] 隐私说明与 VAD 开关

### Stage 3 — Validation & Refinement（P2）

- [ ] Wizard-of-Oz Annotation
- [ ] Estimated Context 与 Human Labels 对照
- [ ] Tune Temporal Thresholds
- [ ] Test Conflicting Signals
- [ ] Analyze False Positive / False Negative Cases
- [ ] Prepare Reactive / Fixed / Adaptive Conditions
- [ ] 检查三种条件的讲解内容与时长匹配

**优先级建议：** 先完成 Stage 1，再加入 Social 和 Lost 两种情境。Stage 1 已足以验证核心问题：当用户可能对展品感兴趣、但没有明确表示想听讲解时，系统能否避免不必要的主动介入。

---

## 11. 预期设计贡献

不建议将工作概括为“AI 根据用户位置自动讲解”，因为这会弱化研究问题。更准确的贡献表述是：

> **TempoGuide introduces a context-aware, preference-sensitive intervention policy that separates visitor attention from guidance receptivity, adapting not only when to speak but also whether to speak, offer a silent cue, defer assistance, or remain silent.**

三个核心设计贡献：

1. **Decoupling Attention from Receptivity**  
   将用户对展品的注意力与用户接受讲解的意愿分开建模，避免把注视或停留直接视为讲解请求。

2. **Adaptive Intervention Modality**  
   不只决定何时讲解，还决定采用语音、无声提示、延迟介入或保持安静。

3. **User-controllable Adaptive Guidance**  
   通过 Repair Mechanism 让用户随时纠正系统，并影响当前交互、当前展品或本次 Tour 的后续介入策略。

### 11.1 研究表述边界

Formative Study 样本量较小，且 F005 来源尚待核实。因此，当前策略应描述为 *formative-study-informed design hypotheses*。Social Interaction 与 Lost Detection 是值得在原型中验证的候选情境，不应声称已被证明能够准确识别。

---

## 12. 最终策略摘要

### 核心逻辑

> **Sense the context. Respect the moment. Let visitors lead.**

系统通过低成本行为信号估计用户当前的参观情境，通过明确的用户偏好和交互选择决定是否以及如何介入；在不确定时优先保持安静或提供可选帮助，并允许用户随时纠正系统。

### 核心规则

- **Attention is not consent.**
- **Interest is not receptivity.**
- **Silence is also an interaction choice.**
- **User correction overrides system inference.**

### 最终实现取舍

Phase 2 应优先实现一个透明、可解释、可记录、可验证的规则式 Adaptive Policy，而不是过早引入复杂的黑盒意图识别。核心研究价值在于验证系统是否能在保留及时帮助能力的同时，尊重用户选择并减少不必要的打扰。
