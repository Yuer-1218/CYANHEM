using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace CYANHEM;

public sealed partial class Session
{
    public static readonly string[] Providers = { "Codex", "Antigravity", "DeepSeek" };
    public bool Adaptive { get; set; }
    public bool Dynamic { get; set; }
    public bool PeerLead { get; set; }
    public string Primary { get; set; } = "";
    public string Secondary { get; set; } = "";
    public string CodexModel { get; set; } = "";
    public string AgyModel { get; set; } = "";
    public string DeepSeekModel { get; set; } = "";
    public bool Memory { get; set; }
    public bool Snapshots { get; set; }
    public int Minutes { get; set; }
    public int Calls { get; set; }
    public int CodexCalls { get; set; }
    public int AgyCalls { get; set; }
    public int DeepSeekCalls { get; set; }
    public int CallBudget { get; set; }
    public int Reworks { get; set; }
    public int ElapsedSeconds { get; set; }
    public int Current { get; set; } = 1;
    public string Response { get; set; } = "";
    public string Preferences { get; set; } = "";
    public int Lens { get; set; }
    public List<string> Focus { get; set; } = new();
    public List<string> Points { get; set; } = new();
    public string Baseline { get; set; } = "";
    public int ApprovedRevision { get; set; } = -1;
    public string ClockLimit() => Minutes>0 ? Minutes+I18n.T(" min"," 分钟") : Hours+I18n.T(" hr"," 小时");
    public TimeSpan Budget() => Minutes>0?TimeSpan.FromMinutes(Minutes):TimeSpan.FromHours(Hours);
    public bool BudgetExceeded() => CallBudget>0 && Calls>=CallBudget;
    public void RecordCall(string actor)
    {
        Calls++;
        if(actor=="Codex")CodexCalls++;
        else if(actor=="Antigravity")AgyCalls++;
        else if(actor=="DeepSeek")DeepSeekCalls++;
    }
    public static string NormalizeProvider(string name) =>
        name=="Codex" || name=="Antigravity" || name=="DeepSeek" ? name : "";
    public static string TagOf(string provider) =>
        provider=="Codex" ? "CODEX" : provider=="DeepSeek" ? "DEEPSEEK" : "AGY";
    public static string ProviderOfTag(string tag) =>
        tag=="CODEX" ? "Codex" : tag=="AGY" ? "Antigravity" : tag=="DEEPSEEK" ? "DeepSeek" : null;
    public string Lead() => NormalizeProvider(Primary)!="" ? Primary : (PeerLead?"Antigravity":"Codex");
    public static string Other(string name) => name=="Codex"?"Antigravity":"Codex";
    public string Partner() => NormalizeProvider(Secondary)!="" ? Secondary : Other(Lead());
    public string[] Participants() => new[]{Lead(),Partner()}.Distinct().ToArray();
    public string PairLabel() => Lead()+I18n.T(" guides "," 指导 ")+Partner();
    public string ModelOf(string provider) =>
        provider=="Codex" ? CodexModel : provider=="Antigravity" ? AgyModel : provider=="DeepSeek" ? DeepSeekModel : "";
    public string DisplayActor(string provider)
    {
        string model=ModelOf(provider);
        return string.IsNullOrWhiteSpace(model) ? provider : provider+"("+model+")";
    }
    public string ReviewerFor(string worker) => worker==Lead() ? Partner() : Lead();
    public string Worker()
    {
        if(!Dynamic) return Partner();
        var card=Cards.FirstOrDefault(item=>item.Group==Current);
        return card!=null ? card.ResolvedOwner() : Partner();
    }
    public string Actor() => Next switch
    {
        Stage.Plan=>Lead(), Stage.Challenge=>Partner(), Stage.Work=>Worker(),
        Stage.Verify=>I18n.RoleLocal, Stage.Approval=>I18n.RoleYou, Stage.Done=>I18n.RoleSystem,
        Stage.Special=>Dynamic && Cards.Select(card=>card.ResolvedOwner()).Distinct().Count()>1 && Lens%2==1 ? Worker() : ReviewerFor(Worker()),
        _=>ReviewerFor(Worker())
    };
    public bool Global() => Next==Stage.Special || Next==Stage.Audit;
    public List<Criterion> Scope() => Cards.Where(card=>!Adaptive || Global() || Next==Stage.Challenge || Next==Stage.Plan || card.Group==Current).ToList();
    public string Tree() => string.Join("\n",Cards.GroupBy(card=>card.Group).Select(group=>
        "M"+group.Key+"   "+group.First().ResolvedOwner()+" · "+group.First().Why+"\n"+
        string.Join("\n",group.Select(card=>"    "+card.Code+"   "+card.Title))));
    string[] AllowedTags() => Dynamic ? Participants().Select(TagOf).Distinct().ToArray() : new[]{TagOf(Partner())};

    public void ConfirmPlan()
    {
        if(Next!=Stage.Approval || Revision!=PlannedRevision || Cards.Count==0)
            throw new InvalidOperationException(I18n.T("Please review the current plan before approving.","请重新检查当前计划。"));
        ApprovedRevision=Revision;
        Next=Stage.Work;
        Add(I18n.RoleYou,I18n.T("Plan Approved","批准计划"),Tree());
    }

    public void ApplyApprovalSetting(bool requireApproval)
    {
        if(Next==Stage.Approval)return;
        ApprovePlan=requireApproval;
        if(Adaptive && ApprovePlan && Next==Stage.Work && ApprovedRevision!=Revision)
        {
            if(PlannedRevision==Revision && Cards.Count>0)
            {
                Next=Stage.Approval;
                Reason=I18n.T("Human approval enabled. Approve the current plan to continue.","已开启人工审阅，请批准当前计划后继续。");
            }
            else Replan();
        }
    }

    public bool SwitchDirectory(string directory)
    {
        if(Active || Demo || string.IsNullOrWhiteSpace(directory))return false;
        string full=Path.GetFullPath(directory);
        if(string.Equals(ProjectData.NormalizePath(full),ProjectData.NormalizePath(Directory),StringComparison.OrdinalIgnoreCase))
            return false;
        Points.Clear();
        Baseline="";
        Directory=full;
        Revision++;
        Replan();
        Add(I18n.RoleYou,I18n.T("Project Folder","项目目录"),Directory);
        return true;
    }

    void Ready()
    {
        Next=Stage.Work;
        if(!ApprovePlan)return;
        Next=Stage.Approval;
        Pause(I18n.T("Waiting for your review of the plan and assignments.","等待你审阅计划和分工。"));
    }

    void Challenge(string reply,int version)
    {
        var rows=Rows(reply);
        if(rows.Length<2 || (rows[0]!="AGREE" && rows[0]!="CHANGE"))
            throw new FormatException(I18n.T("Start with AGREE or CHANGE on the first line, followed by rationale.","首行写 AGREE 或 CHANGE，下一行写依据。"));
        if(version!=Revision || PlannedRevision!=Revision){Replan();return;}
        Response=Clip(reply,2000);
        FormatWarning="";
        Add(Actor(),I18n.T("Peer Challenge","方案评议"),Response);
        if(rows[0]=="CHANGE"){Next=Stage.Plan;return;}
        Ready();
    }

    string Instruction(string mission,string protocol,string summary)
    {
        var allowed=AllowedTags();
        string allowedText=string.Join(I18n.T(" or "," 或 "),allowed);
        string sampleTag=TagOf(Partner());
        if(!I18n.IsZh)
        {
            if(Next==Stage.Plan)
                return mission+protocol+"\nYou are the Lead Planner ("+Lead()+"), read-only. Inspect the workspace and break the task into 1 to 6 independently verifiable milestones, each with one or more acceptance criteria. "+
                    (Dynamic?"Assign each milestone to "+allowedText+" based on strengths and preferences without self-bias. ":"Assign every milestone to "+sampleTag+". ")+
                    "First line must be PLAN, followed by one row per criterion strictly formatted as: AC1 | M1 | "+sampleTag+" | Rationale | Verifiable condition. AC1..AC12 and M1..M6 must increase contiguously from 1; rows in the same milestone must be adjacent and share the same executor. Keep rationale <= 60 chars and condition <= 140 chars. Then put STEPS on its own line, followed by milestone steps, files, and tests. No code fences or extra text."+
                    (Response==""?"":"\nPrevious assignment:\n"+Tree()+"\nPeer raised objections; adjudicate using actual workspace state and explain what was adopted or rejected in STEPS. For reference only:\n"+Response);
            if(Next==Stage.Challenge)
                return mission+protocol+"\n"+Tree()+"\nYou are the independent technical advisor ("+Partner()+"), read-only. Compare requirements against the workspace and challenge gaps, over-engineering, assignments, or verification. First line must be AGREE or CHANGE, followed by concrete evidence and actionable alternatives.";
            if(Next==Stage.Work)
                return mission+protocol+summary+"\nYou are responsible for implementing M"+Current+" (only the listed criteria). Preserve existing work, inspect current files first, apply changes, and run targeted tests. For UI or visual changes, generate inspectable rendered screenshots or visual evidence. Report changed paths, test evidence, and risks by AC code. Do not alter acceptance rules. Max 1500 chars.";
            string lensLabel=Lens>=0 && Lens<Focus.Count?I18n.LensName(Focus[Lens]):"Review";
            return mission+summary+protocol+"\nPerform an independent read-only review of actual and newly created files. "+
                (Next==Stage.Special?"Special review focus: "+lensLabel+". Check all criteria. ":
                 Next==Stage.Audit?"Independent final audit: re-verify original user goals, omissions, integration, regressions, and edge cases. ":
                 "Verify only M"+Current+"; later milestones do not need to be complete yet. ")+
                "For any UI or visual criterion, you may only mark OK after actually inspecting rendered screenshots or live visuals — never claim visual pass from source code alone; write FIX or BLOCKED if visuals cannot be inspected. "+
                "Write BLOCKED if verification is impossible. First line must be PASS or REVISE. Subsequent lines must strictly follow: AC_CODE | OK or FIX | file path & evidence or fix. Include each listed AC code exactly once using ASCII pipes. Any FIX requires REVISE. No extra text.\nLocal verification log (for verification only):\n"+(LastCheck==""?"Not configured":Clip(LastCheck,1600));
        }
        if(Next==Stage.Plan)
            return mission+protocol+"\n你是规划负责人（"+Lead()+"），只读检查项目。按依赖顺序分成 1 至 6 个可独立验证的里程碑，每个里程碑可含多个验收项。"+
                (Dynamic?"结合任务特点与用户偏好选择每组执行者（可选 "+allowedText+"），避免偏袒自身。":"每组执行者固定 "+sampleTag+"。")+
                "首行 PLAN，接着每行严格写 AC1 | M1 | "+sampleTag+" | 分工理由 | 可验证条件。编号 AC1 至 AC12、组号 M1 至 M6 均从 1 连续递增，同组相邻且执行者相同。理由限 60 字，条件限 140 字。最后另起一行 STEPS，再换行按 M 编号写步骤、文件、测试。不要围栏或额外文字。"+
                (Response==""?"":"\n上一版分工：\n"+Tree()+"\n对方提出异议，结合现场裁决，在步骤中说明采纳或驳回的理由。以下仅为参考\n"+Response);
        if(Next==Stage.Challenge)
            return mission+protocol+"\n"+Tree()+"\n你是独立技术顾问（"+Partner()+"）。只读比对需求和项目，质疑遗漏、过度设计、分工及验证方法。首行只写 AGREE 或 CHANGE，下一行给出具体证据和可行替代方案。";
        if(Next==Stage.Work)
            return mission+protocol+summary+"\n你负责实施 M"+Current+"，限当前列出的验收项。保留已有成果，先检查现场，再修复问题、修改文件、运行针对性测试。涉及界面或视觉改动时同步生成可核查的渲染截图或画面证据。按编号报告路径、测试证据和风险，不得变更验收规则，限 1500 字。";
        return mission+summary+protocol+"\n只读独立审查实际文件与新增文件。"+
            (Next==Stage.Special?"专项复核："+(Lens>=0 && Lens<Focus.Count?I18n.LensName(Focus[Lens]):"复核")+"。核对全部编号。":
             Next==Stage.Audit?"全局终审，重新核对用户原始目标、遗漏、集成、回归和边界情况。":
             "仅核验 M"+Current+"，不要求后续里程碑已完成。")+
            "涉及界面或视觉验收项时，只有实际查看了渲染截图或界面画面才能判 OK，仅看源码不得声称视觉验证通过；无法查看画面时写 FIX 或 BLOCKED 并说明。"+
            "无法验证则 BLOCKED。首行只写 PASS 或 REVISE。后续每行严格写 AC编号 | OK 或 FIX | 文件位置和证据或修复办法。当前清单中每个编号恰好一行，使用英文竖线。任一项 FIX 必须 REVISE。禁止附加文字。"+
            "\n本地验证记录（仅供核实）\n"+(LastCheck==""?"未配置":Clip(LastCheck,1600));
    }

    Criterion ParseItem(string row,int number,List<Criterion> fresh)
    {
        var parts=row.Split('|').Select(part=>part.Trim()).ToArray();
        var allowed=AllowedTags();
        int last=fresh.Count==0?0:fresh.Last().Group;
        if(parts.Length!=5 || parts[0]!="AC"+number || !Regex.IsMatch(parts[1],"^M[1-6]$") ||
           !allowed.Contains(parts[2]) || parts[3].Length<1 ||
           parts[3].Length>60 || parts[4].Length<1 || parts[4].Length>140)
            throw new FormatException(I18n.T(
                "Each row must be AC1 | M1 | "+string.Join("/",allowed)+" | Rationale | Criterion, numbered contiguously.",
                "每行写 AC1 | M1 | "+string.Join("/",allowed)+" | 分工理由 | 验收条件，按编号连续排列。"));
        int group=parts[1][1]-'0';
        string owner=ProviderOfTag(parts[2]);
        if(group<last || group>last+1 || (group==last && owner!=fresh.Last().ResolvedOwner()))
            throw new FormatException(I18n.T(
                "Milestones must increase contiguously and share one executor per group.",
                "里程碑必须连续，同一组只能有一名执行者。"));
        return new Criterion{Code=parts[0],Group=group,Codex=owner=="Codex",Owner=owner,Why=parts[3],Title=parts[4]};
    }

    void Advance()
    {
        if(Next==Stage.Review)
        {
            Repeat=0; LastGap="";
            if(Current<Cards.Max(card=>card.Group))
            {
                Current++; Round++; Advice=""; Report=""; LastCheck="";
                Next=Stage.Work;
                if(Round>LastRound())Pause(I18n.T("Batch round limit reached. Resume to start the next milestone.","本批轮次已用完，继续后开始下一里程碑。"));
                return;
            }
            Lens=0;
        }
        else if(Next==Stage.Special)Lens++;
        if(Next!=Stage.Audit)
        {
            if(Lens<Focus.Count){Next=Stage.Special;return;}
            if(Deep){Next=Stage.Audit;return;}
        }
        Next=Stage.Done; Active=false;
        Reason=Deep?I18n.T("Independent audit passed","独立终审通过"):I18n.T("All milestones passed","全部里程碑通过");
    }
}
