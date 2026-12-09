import pathlib,csv,statistics
import matplotlib
matplotlib.use('Agg')
import matplotlib.pyplot as plt
P=pathlib.Path(__file__).resolve().parent
rows=list(csv.DictReader((P/'tables/02_experiment_rounds_all.csv').open(encoding='utf-8-sig')))
plt.rcParams.update({'font.family':'DejaVu Sans','font.size':11,'axes.spines.top':False,'axes.spines.right':False})
methods=['Fixed','Reactive','Adaptive']
metrics=['interruption','availability','control','ease']
labels=['Interruption (lower is better)','Guidance availability (higher is better)','Control (higher is better)','Viewing comfort (higher is better)']
colors=['#4477AA','#EE6677','#228833','#AA3377','#CCBB44']
for scope,statuses,n in [('Main_n4',{'main'},4),('Sensitivity_n5',{'main','sensitivity'},5)]:
    rr=[x for x in rows if x['status'] in statuses]
    fig,axs=plt.subplots(2,2,figsize=(12,8))
    for ax,m,label in zip(axs.flat,metrics,labels):
        for j,eid in enumerate(sorted({x['analysis_id'] for x in rr})):
            vals={x['condition']:int(x[m]) for x in rr if x['analysis_id']==eid}
            ax.plot(range(3),[vals[k] for k in methods],'-o',color=colors[j],alpha=.65,lw=1.2,label=eid)
        means=[statistics.mean(int(x[m]) for x in rr if x['condition']==k) for k in methods]
        ax.plot(range(3),means,'D--',color='#182c40',lw=2,markersize=7,label='Mean')
        ax.set_xticks(range(3),methods);ax.set_yticks(range(1,8));ax.set_ylim(.7,7.3);ax.set_xlim(-.15,2.15);ax.set_title(label,fontsize=12);ax.grid(axis='y',alpha=.15)
    axs[0,0].legend(ncol=3,fontsize=8,loc='lower center',bbox_to_anchor=(.5,1.1))
    fig.suptitle(f'TempoGuide: within-person ratings (n={n})',fontsize=18,y=.99)
    fig.text(.5,.01,'Each coloured line is one participant record; dashed line is the mean. 1–7 ratings; descriptive results only.',ha='center',fontsize=10)
    fig.tight_layout(rect=(0,.04,1,.93))
    fig.savefig(P/(scope+'.png'),dpi=220);fig.savefig(P/(scope+'.svg'));plt.close(fig)
print('Saved four chart files.')
