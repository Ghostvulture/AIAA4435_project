import csv, json, re, hashlib, statistics as st, collections, pathlib, html
P=pathlib.Path(__file__).resolve().parent
R=P/'raw'
T=P/'tables'; T.mkdir(exist_ok=True)
def csvout(name, rows):
    if not rows: return
    with (T/(name+'.csv')).open('w',encoding='utf-8-sig',newline='') as f:
        w=csv.DictWriter(f,fieldnames=list(rows[0]));w.writeheader();w.writerows(rows)
def md(rows):
    if not rows:return ''
    cols=list(rows[0]);return '| '+' | '.join(cols)+' |\n|'+ '|'.join(['---']*len(cols))+'|\n'+'\n'.join('| '+' | '.join(str(r[k]).replace('|',' / ').replace('\n',' ') for k in cols)+' |' for r in rows)
mapping={('Formal-P003','P003'):('E01','main'),('Formal-P006','P006'):('E02','main'),('Formal-P008','P003'):('E03','main'),('Formal-v1','P002'):('E04','main'),('localtest','P002'):('E05','sensitivity'),('Formal-v1','P001'):('E06','rehearsal'),('Formal-v1','P003'):('E07','rehearsal'),('Formal-v1','P004'):('E08','rehearsal'),('Formal-v1','P005'):('E09','rehearsal'),('Formal-v1','P006'):('E10','rehearsal'),('local','P001'):('E11','rehearsal')}
metrics=['interruption','availability','control','ease']
cn=['被打断感↓','获取帮助方便↑','控制感↑','观赏舒适感↑']
rounds=[]; inventory=[]; seen=set()
for f in sorted(R.glob('*.study.jsonl')):
    if '__' not in f.name: continue  # duplicate local copies; use source-prefixed file
    digest=hashlib.sha256(f.read_bytes()).hexdigest()
    if digest in seen:continue
    seen.add(digest)
    rows=[json.loads(s) for s in f.read_text(encoding='utf-8-sig').splitlines() if s.strip()]
    ratings=[x for x in rows if x.get('kind')=='ratings']
    if not ratings:continue
    a=ratings[-1]; source=f.name.split('__')[0]
    if source not in ['Formal-P003','Formal-P006','Formal-P008','Formal-v1','localtest','local']:continue
    eid,status=mapping[(source,a['participant'])]
    v=a.get('recall_detail',''); counts=collections.Counter(x['kind'] for x in rows)
    start=next((x['time_s'] for x in rows if x['kind']=='tour_start'),None)
    end=next((x['time_s'] for x in reversed(rows) if x['kind']=='tour_end'),None)
    d=dict(analysis_id=eid,original_id=a['participant'],source=source,status=status,round=a['round'],condition=a['condition'],exhibit_set=a.get('exhibit_set',''),protocol=a.get('protocol',''),run_mode=a.get('run_mode',''),build_id=a.get('build_id',''))
    d.update({m:a['ratings'][i] if len(a['ratings'])>i else '' for i,m in enumerate(metrics)})
    d.update(recall_detail=v,duration_seconds=round(end-start,2) if start is not None and end is not None else '',visited_count=len({x['exhibit_id'] for x in rows if x['kind']=='visited'}),narration_starts=counts['narration_start'],cue_shown=counts['cue_shown'],event_count=len(rows),file=f.name)
    rounds.append(d)
rounds.sort(key=lambda x:(x['analysis_id'],x['round']))
for key,(eid,status) in sorted(mapping.items(),key=lambda x:x[1][0]):
    rr=[x for x in rounds if x['analysis_id']==eid]
    inventory.append(dict(analysis_id=eid,source=key[0],original_id=key[1],status=status,rounds=len(rr),sequence=' → '.join(x['condition'] for x in rr),note={'main':'正式记录；不同来源作为不同记录集，见原编号映射','sensitivity':'用户确认真实受试者，但日志为 rehearsal；仅敏感性分析','rehearsal':'用户确认占位答案为彩排，整套排除'}[status]))
legacy=[]
for f in sorted(R.glob('legacy__*.csv')):
    rows=list(csv.DictReader(f.open(encoding='utf-8-sig')))
    for a in rows:
        if a['event']=='ratings':legacy.append(dict(file=f.name,participant=a['participant'],round=a.get('round',''),condition=a['policy'],ratings=a['value'],status='排除：旧版本；P001明确为测试，P004仅一轮且来源待确认'))
csvout('01_record_inventory',inventory);csvout('02_experiment_rounds_all',rounds);csvout('03_legacy_excluded',legacy)
summary=[];paired=[]
for scope,statuses in [('main_n4',{'main'}),('sensitivity_n5',{'main','sensitivity'})]:
    rr=[x for x in rounds if x['status'] in statuses]
    for method in ['Fixed','Reactive','Adaptive']:
        for m,c in zip(metrics,cn):
            vv=[x[m] for x in rr if x['condition']==method]
            summary.append(dict(sample=scope,condition=method,metric=c,n=len(vv),mean=round(st.mean(vv),3),sd=round(st.stdev(vv),3),median=st.median(vv),minimum=min(vv),maximum=max(vv)))
    for base in ['Fixed','Reactive']:
        for m,c in zip(metrics,cn):
            dd=[]
            for eid in sorted({x['analysis_id'] for x in rr}):
                vals={x['condition']:x[m] for x in rr if x['analysis_id']==eid};dd.append(vals['Adaptive']-vals[base])
            better=sum(d<0 if m=='interruption' else d>0 for d in dd)
            paired.append(dict(sample=scope,comparison='Adaptive minus '+base,metric=c,n=len(dd),mean_difference=round(st.mean(dd),3),median_difference=st.median(dd),adaptive_better=better,tied=dd.count(0),adaptive_worse=len(dd)-better-dd.count(0)))
csvout('04_condition_summary',summary);csvout('05_paired_comparisons',paired)
behavior=[]
for method in ['Fixed','Reactive','Adaptive']:
    rr=[x for x in rounds if x['status']=='main' and x['condition']==method]
    behavior.append({'方法':method,'轮数':len(rr),'平均轮次时长秒':round(st.mean(x['duration_seconds'] for x in rr),2),'平均播放开始次数':round(st.mean(x['narration_starts'] for x in rr),2),'平均提示显示次数':round(st.mean(x['cue_shown'] for x in rr),2),'三件均被标记visited的轮数':sum(x['visited_count']==3 for x in rr)})
csvout('10_behavior_summary',behavior)
protocol=(P.parent/'Assets/Scripts/Camera/FormativeProtocol.cs').read_text(encoding='utf-8-sig')
qblock=protocol.split('Questions = {')[1].split('public static readonly string[] Probes')[0]
questions=re.findall(r'"([^"\n]*)"',qblock)
closing=re.findall(r'"([^"\n]*)"',protocol.split('Closing = {')[1])
options=[['自动简介','无声可选简介'],['继续深入','自主选择更多细节'],['主动解释细节','完全安静','轻微无声提示'],['继续讲完','立即停止','简短收尾'],['主动语音指路','无声箭头','安静'],['立即加入','停顿后询问','无声可选提示']]
codes={'F001':[0,1,1,2,-1,2],'F002':[1,1,2,2,1,2],'F003':[1,1,2,1,1,2],'F004':[0,1,0,2,0,1],'F005':[1,1,1,2,1,2],'F006':[0,1,0,2,0,1]}
interviews=[];prefs=[];interview_index=[]
for f in sorted(R.glob('*.json')):
    d=json.loads(f.read_text(encoding='utf-8-sig')); fid=d['id'];stat='synthetic_excluded' if fid=='F005' else 'included'
    interview_index.append(dict(id=fid,status=stat,background=d.get('background',''),protocol=d['protocol'],source=f.name))
    for i,resp in enumerate(d['responses']):
        for j,k in enumerate(['open','preference','interpretation']):
            interviews.append(dict(id=fid,status=stat,question=questions[i*3+j],answer=resp.get(k,''),display_order=json.dumps(resp['order']),file=f.name))
        ix=codes[fid][i]
        prefs.append(dict(id=fid,status=stat,scenario='ABCDEF'[i],coded_preference=options[i][ix] if ix>=0 else '提供目的地/帮助选项（自定义）',original_answer=resp['preference'],display_order=json.dumps(resp['order']),coding_note='按原回答语义与展示顺序人工编码，单人编码；未做独立编码一致性检验'))
    for q,a in zip(closing,d['closing']):interviews.append(dict(id=fid,status=stat,question=q,answer=a,display_order='',file=f.name))
csvout('06_interview_inventory',interview_index);csvout('07_interview_responses',interviews);csvout('08_interview_preferences',prefs)
prefsummary=[]
for i,s in enumerate('ABCDEF'):
    cc=collections.Counter(x['coded_preference'] for x in prefs if x['status']=='included' and x['scenario']==s)
    prefsummary.append({'情境':s,'有效访谈数':5,'回答分布':'；'.join(f'{k} {v}/5' for k,v in cc.items())})
csvout('09_interview_summary',prefsummary)
compact=[]
for method in ['Fixed','Reactive','Adaptive']:
    d={'方法':method}
    for c in cn:
        a=next(x for x in summary if x['sample']=='main_n4' and x['condition']==method and x['metric']==c)
        d[c]=f"{a['mean']:.2f} ± {a['sd']:.2f}"
    compact.append(d)
sens=[]
for method in ['Fixed','Reactive','Adaptive']:
    d={'方法':method}
    for c in cn:d[c]=f"{next(x['mean'] for x in summary if x['sample']=='sensitivity_n5' and x['condition']==method and x['metric']==c):.2f}"
    sens.append(d)
report='''# TempoGuide 用户研究：整理结果与报告用表

整理日期：2026-12-01。所有原始文件保留于 raw；分析不修改原数据。以下是探索性描述分析，不是已证明的方法优势。

## 1. 先把人数说清楚

- 收到 6 份访谈；F005 为此前 AI 虚构示例，单列排除；有效访谈材料为 5 份。
- 主分析为 4 套完整三条件记录（12 轮）。本机 P002 用户确认真实，但误用 rehearsal 入口，作为第 5 套做敏感性分析（15 轮）。
- 本机 res/P003 与 Formal-P003.zip 三个文件逐字节相同，不重复计数。Formal-P008.zip 内部 P003 按用户确认视作另一来源，映射 E03，保留真实记录的条件顺序，不修改历史日志。
- Formal-v1.zip 的 P001、P003、P004、P005、P006 按用户确认数字占位答案为彩排排除；P005 混合有意义和占位回答，整人排除配对主分析。本机 P001 明确为测试。
- 旧 CSV P001 三轮为测试；旧 P004 只有 Fixed 一轮，无可核实的三条件完整数据，不纳入比较。
- 当前不能写“12 位正式参与者”。11 套 JSONL 来源记录并不等于 11 位独立真实参与者；另有旧 CSV。编号 E01–E11 是来源映射，E01–E05 是保留分析的记录，后六套用于审计。

## 2. 来源与编号

'''+md(inventory)+'''

## 3. 访谈：用户希望什么时候开口？

这是对桌面模拟情境的自述偏好，不是实际博物馆中的行为频率。先读开放回答，再展示候选反应；下表编码采用偏好回答，并按每人的展示顺序还原选项。

'''+md(prefsummary)+'''

可以支持的设计依据：

1. **简介结束后交还决定权**：5/5 倾向自己决定是否继续深入，支持将 intro 与 detail 分开，让用户可选择。
2. **接近和细看时没有统一答案**：接近时 3/5 喜欢自动简介、2/5 喜欢可选提示；细看时 2/5 想自动解释、2/5 想无声提示、1/5 想完全安静。不能把持续朝向直接等同于想听。
3. **离开时结束当前介入**：4/5 选简短收尾，1/5 选立即停止；没人选择强行讲完。支持短收尾与保留后续内容。
4. **交谈时避免直接插话**：3/5 选无声提示，2/5 选停顿后询问；没人选立即加入。停顿也不一定代表愿意被打断。
5. **导航也涉及自主性**：2/5 选箭头、2/5 选语音、1/5 要自定义帮助选项；其中语音偏好者希望说明两边有什么，而不是替其选路线。

可引用的原话（保留语气，不做事实推广）：

> F003：“不要擅自进行讲解，保护人的主动性。”

> F004：“让我决定，因为我有时候可能不想听。”

> F006：“停留 发呆和在看展品。”

限制：单人主题编码，未测编码者一致性；部分回答谈的是 VR 想象而非桌面操作感受；传感器问题中多位回答了传感器用途，不等于明确隐私授权。F005 的流畅回答不能当真实证据引用。

## 4. 实验：三种方法的评分

量表为 1–7 分；第一项越低越好，其余越高越好。题目原文分别为 The guide interrupted what I wanted to do；I could get guidance when I wanted it；I could control when to listen and when to look quietly；I felt at ease viewing the artworks with this guide。这里都是单题评分，不称为经过验证的多题量表。

主分析 n=4，每人三条件。单元格为均值 ± 样本标准差；中位数与范围另见 CSV。

'''+md(compact)+'''

控制感均值上 Reactive 最高，Adaptive 居中，Fixed 最低。Adaptive 相对 Fixed 的控制感配对差值平均为 +0.75，4 人中 3 人更高、1 人更低；相对 Reactive 平均为 −0.50。Adaptive 没有显示更低的被打断感。舒适感的平均差距很小，且个体方向不一致，不能说 Adaptive 优于所有基线。

配对比较（差值为 Adaptive − 基线；打断感负值更好，其他正值更好）：

'''+md([x for x in paired if x['sample']=='main_n4'])+'''

## 5. 敏感性分析：加入误用测试入口的真实 P002

下面 n=5，仅报告均值。保留 rehearsal 标记，不把日志伪装成 formal。此人有三轮完整评分，但与正式入口体验是否完全相同尚未证明。

'''+md(sens)+'''

加入本机 P002 后，Adaptive 相对 Fixed 的被打断感均值差从 +0.50 变为 0（持平），因此差异幅度依赖样本构成。最稳妥的表述是：当前证据支持“保留选择权的设计需求”，但尚不能证明“Adaptive 能稳定减少打断”。

## 6. 行为记录与推荐理由能说明什么

- rounds_all 表保留开始到 tour_end 的时长、visited 数、narration_start 次数和 cue_shown 次数。时长包含可能的暂停或失焦，不直接称为专注时长；visited 是程序标记，不保证听完或理解。
- cue_shown 只证明系统显示过提示，不证明受试者看见；narration_start 只证明触发过播放，不证明完整收听。
- 推荐理由包含“famous”“special”“do not remember”、画风偏好和声音评价，不能据此构造准确的知识记忆得分，也不能将导览偏好解释为学习效果。
- 本机 P002 的中文反馈认为走近或后退仍面向画作时应更及时开口。这是一例可用性线索，支持检查响应窗口，不能据此把所有人的阈值统一缩短。

## 7. 如何写进 report

**方法段示例：**我们采用桌面博物馆情境访谈收集用户对导览介入时机的偏好。整理后的访谈分析包括五份真实来源记录，另一个合成示例未参与分析。后续原型比较采用被试内设计，比较 Fixed、Reactive 和 Adaptive，每轮以不同作品组开展。剔除彩排与重复文件后，主分析包含四套完整三条件记录；另一位误用测试入口的真实参与者纳入敏感性分析。每轮收集四个 1–7 分单题评分，采用描述统计及参与者内差值呈现结果。

**结果段示例：**所有五份有效访谈均倾向在简介结束后自主选择是否获取更多细节，而接近和持续观看时的偏好存在分歧。在四套正式实验记录中，Reactive 的平均控制感较高，Adaptive 未表现出一致的打断感优势。加入误用测试入口的第五套记录后，部分比较方向发生变化。因此结果应视为小规模原型的探索性证据，而非对自适应方法有效性的确定验证。

**局限段示例：**样本较少、彩排较多，且重复原编号与实际条件顺序需要保留来源映射。当前样本并未形成完整的六顺序平衡设计；不同作品组与方法、顺序的效应无法充分分离。访谈偏好不能替代实际使用行为，单题评分不能覆盖完整的自主感构念。本研究没有隔离 LLM 与规则系统的效果，因此不能由这些数据得出 LLM 判断优于阈值策略的结论。未来应统一版本与入口，补足平衡顺序，预先固定排除标准与主指标。

## 8. 复核与更新

tables 中的原始回答表包含个人表达，只用于授权的研究整理，公开汇报建议引用匿名短句。raw 完整保留收到的记录；manifest 包含文件哈希。analyze.py 可重建派生表和报告。尚未找到另一套独立本机 P003；找到新文件时应先检查哈希和来源再增加人数。
'''
report=report.replace('部分比较方向发生变化','部分比较从差异变为持平')
report=report.replace('## 7. 如何写进 report',md(behavior)+'\n\n行为核对：主分析 12 轮都记录了三件作品 visited。E02 的 Fixed 轮只有 33.12 秒，说明完成标记不等于充分观看；本次未事后以时长剔除参与者。不同方法的播放次数与提示次数受到方法本身设计影响，不能把次数多直接解释为更好。\n\n## 7. 如何写进 report')
(P/'Report_分析报告.md').write_text(report,encoding='utf-8')
ppt='''# Presentation 可直接使用的五页内容

## 第 1 页：我们想解决什么问题

**标题：导览的问题不仅是讲什么，还有何时开口**

- 桌面模拟访谈：5 份真实访谈材料，1 份合成示例排除。
- 被试内原型比较：Fixed / Reactive / Adaptive；主分析 4 人、12 轮。
- 另 1 位真实参与者误用测试入口，仅纳入敏感性分析。

讲稿：我们先了解用户在哪些时刻希望被帮助，再比较三种介入方式。这里报告的是小样本探索，不是大规模效果验证。

## 第 2 页：访谈给出的设计依据

'''+md(prefsummary)+'''

**核心信息：简介之后要交还选择权；持续看画不等于希望继续听。**

讲稿：简介结束后五人都偏好自己决定，但刚接近和细看时意见不同，所以不宜只凭朝向或停留自动追加讲解。交谈时没人喜欢立即插话。

## 第 3 页：三种方法的评分

'''+md(compact)+'''

页脚：主分析 n=4；1–7 分；均值 ± SD；↓ 越低越好，↑ 越高越好。小样本描述结果，不作显著性声明。

**核心信息：Reactive 的控制感更高；Adaptive 暂未显示稳定减少打断的优势。**

讲稿：这里不应该挑一个均值就宣布 ours 最好。不同参与者对自动开口的接受度不同，我们更需要把控制权与响应时机分开看。

## 第 4 页：结论是否稳健？

加入误用测试入口的真实参与者后（n=5，均值）：

'''+md(sens)+'''

**核心信息：部分比较会随样本构成改变；不能声称 Adaptive 已被证明更好。**

讲稿：本机参与者还提到开口等待太久。这个反馈说明交互实现可能影响体验，但单个意见不能代表所有人，也不能证明 LLM 的判断效果。

## 第 5 页：我们学到了什么，下一步做什么

- 需求：简介与细节分层，提供明显的请求入口和停止控制。
- 实现：检查邀请是否被看见、响应是否过慢，离开和交谈时减少持续讲话。
- 验证：统一程序版本和实验入口，补足方法顺序平衡，并保留作品组分配记录。
- 结论边界：这批数据支持设计迭代，尚不足以证明 LLM 或 Adaptive 的因果优势。

避免使用的句子：“12 人完成正式实验”“6 位真实访谈”“Adaptive 显著减少打断”“LLM 提高学习效果”。
'''
ppt=ppt.replace('部分比较会随样本构成改变','Adaptive 与 Fixed 的打断感从有差异变为持平')
(P/'PPT_逐页表格与讲稿.md').write_text(ppt,encoding='utf-8')
# A browser-readable table book, avoiding dependence on spreadsheet software.
parts=['<!doctype html><meta charset="utf-8"><title>TempoGuide 数据表</title><style>body{font:15px Arial,sans-serif;margin:35px;color:#182c40}table{border-collapse:collapse;margin:18px 0;width:100%}td,th{border:1px solid #ccd5dd;padding:8px;text-align:left}th{background:#eaf0f5}h2{margin-top:40px}td{max-width:550px;overflow-wrap:anywhere}</style><h1>TempoGuide 汇报数据表</h1><p>2026-12-01｜主分析 n=4，敏感性 n=5；真实来源访谈 n=5。彩排和合成示例排除。所有数字为描述结果。</p>']
for title,rows in [('正式实验：均值 ± SD',compact),('敏感性分析：均值',sens),('访谈情境偏好',prefsummary),('编号与来源',inventory),('正式实验逐轮原始评分',[x for x in rounds if x['status'] in {'main','sensitivity'}]),('访谈逐人偏好（排除合成示例）',[x for x in prefs if x['status']=='included'])]:
    parts.append('<h2>'+title+'</h2><table><tr>'+''.join('<th>'+html.escape(k)+'</th>' for k in rows[0])+'</tr>')
    for r in rows:parts.append('<tr>'+''.join('<td>'+html.escape(str(v))+'</td>' for v in r.values())+'</tr>')
    parts.append('</table>')
(P/'汇报数据表.html').write_text('\n'.join(parts),encoding='utf-8')
manifest=json.loads((P/'manifest.json').read_text(encoding='utf-8'))
known={x['file'] for x in manifest}
for f in R.iterdir():
    if f.name not in known:
        source='C:/Users/14483/AppData/LocalLow/DefaultCompany/CamLLM/'
        source+=('TempoGuide-Test/Formal-v1/'+f.name.split('__')[-1]) if f.name.startswith(('localtest','P002-')) else ('TempoGuide/'+f.name.removeprefix('legacy__'))
        manifest.append(dict(file=f.name,source=source,sha256=hashlib.sha256(f.read_bytes()).hexdigest()))
(P/'manifest.json').write_text(json.dumps(manifest,ensure_ascii=False,indent=2),encoding='utf-8')
assert len([x for x in rounds if x['status']=='main'])==12
assert len([x for x in rounds if x['status']=='sensitivity'])==3
assert len(interviews)==144
assert all(len({x['condition'] for x in rounds if x['analysis_id']==eid})==3 for eid in ['E01','E02','E03','E04','E05'])
print(json.dumps(compact,ensure_ascii=False,indent=2));print('Validated: main 12 rounds; sensitivity 3 rounds; 144 interview answers including synthetic.')
