using System;
using System.Linq;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace CYANHEM;

public sealed class Criterion
{
    public string Code { get; set; } = "";
    public string Title { get; set; } = "";
    public string Evidence { get; set; } = "";
    public int Group { get; set; } = 1;
    public bool Codex { get; set; }
    public string Owner { get; set; } = "";
    public string Why { get; set; } = "";
    public bool Passed { get; set; }
    public string ResolvedOwner() => !string.IsNullOrEmpty(Owner) ? Owner : (Codex ? "Codex" : "Antigravity");
}

public sealed partial class Session
{
    public bool Structured { get; set; }
    public bool Deep { get; set; }
    public string Command { get; set; } = "";
    public string LastCheck { get; set; } = "";
    public string LastGap { get; set; } = "";
    public int Repeat { get; set; }
    public List<Criterion> Cards { get; set; } = new();

    public Stage AfterWork() => string.IsNullOrWhiteSpace(Command) ? Stage.Review : Stage.Verify;
    public string Progress() => Cards.Count==0?I18n.T("Awaiting plan","等待计划"):Cards.Count(card=>card.Passed)+" / "+Cards.Count+I18n.T(" passed"," 项通过");

    string Brief(string mission)
    {
        string summary=I18n.T("\nCurrent Acceptance Criteria\n","\n当前验收项\n")+string.Join("\n",Scope().Select(card=>card.Code+" "+card.Title));
        if(Command!="" && Next!=Stage.Audit)summary+=I18n.T("\nLocal verify command run by CYANHEM after each build (for context): ","\n每轮实施后由 CYANHEM 运行的本地验证命令（仅供了解测试范围）：")+Command;
        string protocol=I18n.T("\nIf human intervention is required, write BLOCKED on line 1 followed by the reason.","\n如需人工介入，单独首行写 BLOCKED，另起一行写原因。")
            +(FormatWarning==""?"":I18n.T("\nPrevious output violated format; fix: ","\n上次输出不合规，请修正。")+FormatWarning);
        if(Adaptive)return Instruction(mission,protocol,summary);
        if(!I18n.IsZh)
        {
            if(Next==Stage.Plan)
                return mission+protocol+"\nYou are Codex, read-only planner. Inspect the project and preserve existing work. Line 1: PLAN, then AC1 | condition, AC2 | condition (contiguous 1..12, <= 140 chars each). Then STEPS on its own line, followed by ordered steps, files, and tests. Plain text only, no code fences.";
            if(Next==Stage.Work)
                return mission+summary+protocol+"\nYou are Antigravity, sole builder. Inspect files, fix failed items first, preserve passing work, modify files, and run targeted tests. Report paths, evidence, and risks by AC code within 1500 chars. Do not alter acceptance rules.";
            if(Next==Stage.Audit)
                mission+="\nYou are Codex independent auditor in a fresh session. Re-check actual files for omissions, regressions, edge cases, and test coverage without relying on prior review verdicts.";
            return mission+summary+protocol+"\nLocal verify: "+(LastCheck==""?"Not configured — inspect independently":Clip(LastCheck,1800))
                +"\nYou are Codex, read-only reviewer. Inspect actual changes including new files. Write BLOCKED if unable to inspect. Line 1: PASS or REVISE. Subsequent lines: AC_CODE | OK or FIX | file & evidence or fix. Exactly one row per criterion using ASCII pipes, no extra text. Any FIX requires REVISE.";
        }
        if(Next==Stage.Plan)
            return mission+protocol+"\n你是 Codex，只读规划负责人。核对当前项目，保留已有成果。首行写 PLAN，随后每行写一个可验证条件，格式为 AC1 | 条件，AC2 | 条件。编号从 1 连续，最多 12 项，每项不超过 140 字。最后另起一行写 STEPS，再换行给出有序实施步骤、涉及文件与测试方法。输出纯文本，不加代码围栏。";
        if(Next==Stage.Work)
            return mission+summary+protocol+"\n你是 Antigravity，唯一实施者。先核对现场，优先修复未通过项，保留已完成的改动。实际修改文件、运行针对性测试。按编号报告变更路径、测试证据和剩余风险，控制在 1500 字内。不能用文字承诺代替改动。不要改动验收规则。";
        if(Next==Stage.Audit)
            mission+="\n你是新会话中的 Codex 终审员。独立重查实际文件，重点检查遗漏、回归、边界和测试充分性。不依赖之前的审阅结论。";
        return mission+summary+protocol+"\n本地验证："+(LastCheck==""?"未配置，需独立检查":Clip(LastCheck,1800))
            +"\n你是 Codex，只读检查项目实际改动，包括新文件。逐项验证且报告证据，不要只相信实施者。不能检查时写 BLOCKED。"
            +"首行只写 PASS 或 REVISE，之后每行严格写 编号 | OK 或 FIX | 具体文件和证据或修复办法。每项恰好一行，使用英文竖线，不要额外文字或代码围栏。例：AC1 | OK | 列表页已处理空结果。任一项需要修复必须 REVISE。";
    }

    static string[] Rows(string text) => text.Replace("\r","").Split(new[]{'\n'},StringSplitOptions.RemoveEmptyEntries)
        .Select(line=>line.Trim()).Where(line=>line.Length>0).ToArray();

    void ReadDecision(string reply,int version)
    {
        var rows=Rows(reply);
        if(rows.Length<2)throw new FormatException(I18n.T("Complete numbered checklist required.","需要完整的编号清单。"));
        if(Next==Stage.Plan)
        {
            int split=Array.IndexOf(rows,"STEPS");
            if(rows[0]!="PLAN" || split<2 || split>13 || split>=rows.Length-1)
                throw new FormatException(I18n.T("Expected PLAN, 1–12 numbered criteria, STEPS, and implementation steps.","需要 PLAN、1 至 12 条编号条件、STEPS 和步骤。"));
            var fresh=new List<Criterion>();
            for(int number=1;number<split;number++)
            {
                if(Adaptive){fresh.Add(ParseItem(rows[number],number,fresh));continue;}
                var parts=rows[number].Split(new[]{'|'},2);
                if(parts.Length!=2 || parts[0].Trim()!="AC"+number || string.IsNullOrWhiteSpace(parts[1]) || parts[1].Trim().Length>140)
                    throw new FormatException(I18n.T("Criteria must be numbered contiguously as AC1 | condition (<= 140 chars).","验收项需连续编号，写为 AC1 | 条件，每项不超过 140 字。"));
                fresh.Add(new Criterion{Code="AC"+number,Title=parts[1].Trim()});
            }
            if(version!=Revision){Replan();return;}
            Cards=fresh;
            Plan=string.Join("\n",rows.Skip(split+1));
            Advice=""; FormatWarning=""; PlannedRevision=version;
            if(Adaptive)
            {
                Add(Actor(),Response==""?I18n.T("Milestone Plan","里程碑计划"):I18n.T("Revised Plan","裁决与修订"),Tree()+"\n\n"+Plan);
                if(Response=="")Next=Stage.Challenge;
                else Ready();
                return;
            }
            Add("Codex",I18n.T("Plan","实施计划"),string.Join("\n",Cards.Select(item=>item.Code+"  "+item.Title))+"\n\n"+Plan);
            Next=Stage.Work;
            if(ApprovePlan) Pause(I18n.T("Plan created. Resume when ready.","计划已生成，确认后继续。"));
            return;
        }
        bool audit=Next==Stage.Audit;
        var scope=Scope();
        if(!Global() && Next!=Stage.Review)throw new InvalidOperationException(I18n.T("Stage does not support review.","阶段不支持审阅。"));
        if(scope.Count==0 || rows.Length!=scope.Count+1 || (rows[0]!="PASS" && rows[0]!="REVISE"))
            throw new FormatException(I18n.T("First line must be PASS or REVISE, followed by each AC code exactly once.","首行只写 PASS 或 REVISE，后续每个验收编号必须恰好出现一次。"));
        var seen=new Dictionary<string,string[]>();
        foreach(string row in rows.Skip(1))
        {
            var parts=row.Split(new[]{'|'},3).Select(part=>part.Trim()).ToArray();
            if(parts.Length!=3 || !scope.Any(card=>card.Code==parts[0]) || seen.ContainsKey(parts[0])
                || (parts[1]!="OK" && parts[1]!="FIX") || parts[2].Length<2)
                throw new FormatException(I18n.T("Each row must be AC_CODE | OK or FIX | evidence, with no omissions or duplicates.","每行写 AC编号 | OK 或 FIX | 依据，不可缺项或重复。"));
            seen.Add(parts[0],parts);
        }
        bool pass=seen.Values.All(item=>item[1]=="OK");
        if(pass!=(rows[0]=="PASS"))throw new FormatException(I18n.T("Verdict conflicts with criterion statuses; re-check.","结论与验收清单冲突，请重新检查。"));
        if(version!=Revision || PlannedRevision!=Revision)
        {
            Add(Actor(),I18n.T("Prior-Goal Check","旧目标检查"),reply);
            Replan();
            return;
        }
        foreach(var item in scope)
        {
            item.Passed=seen[item.Code][1]=="OK";
            item.Evidence=seen[item.Code][2];
        }
        Advice=reply; FormatWarning="";
        Add(Actor(),audit?I18n.T("Independent Audit","独立终审"):Next==Stage.Special?Phase():pass?I18n.T("Review Passed","逐项通过"):I18n.T("Rework","需要返工"),
            string.Join("\n",scope.Select(item=>(item.Passed?"✓  ":"×  ")+item.Code+"   "+item.Evidence)));
        if(!pass)
        {
            if(Adaptive && Global())
            {
                Current=scope.First(card=>!card.Passed).Group;
                Lens=0;
                foreach(var pending in Cards.Where(card=>card.Group>Current))pending.Passed=false;
            }
            Rework(string.Join(",",scope.Where(card=>!card.Passed).Select(card=>card.Code)));
            return;
        }
        if(Command!="" && !I18n.IsPassCheck(LastCheck))
        {
            Next=Stage.Verify;
            Pause(I18n.T("Local verification result missing; resume to run verification.","缺少本地验证结果，请继续运行验证。"));
            return;
        }
        if(Adaptive){Advance();return;}
        if(Deep && !audit){Next=Stage.Audit;return;}
        Next=Stage.Done; Active=false; Reason=audit?I18n.T("Independent audit passed","独立终审通过"):I18n.T("All acceptance criteria passed","全部验收项通过");
    }

    void Rework(string gap)
    {
        Repeat=gap==LastGap?Repeat+1:1;
        LastGap=gap;
        Reworks++;
        Round++;
        Next=Stage.Work;
        if(Repeat>=3)
        {
            Repeat=0;
            Pause(I18n.T("Stuck on the same criteria for 3 consecutive rounds. Add notes or adjust the plan to resume.","连续三轮未解决相同验收项。请补充要求或调整方案后继续。"));
        }
        else if(Round>LastRound())Pause(I18n.T("Batch round limit reached. Resume for the next batch.","本批轮次已用完，可继续下一批。"));
    }

    public void Verify(int exitCode,string detail,int version)
    {
        if(Next!=Stage.Verify)throw new InvalidOperationException(I18n.T("Verification is not pending.","当前无需验证。"));
        LastCheck=(exitCode==0?I18n.T("Passed","通过"):I18n.T("Failed","失败"))+I18n.T(" · Exit code "," · 退出码 ")+exitCode+"\n"+Clip(detail,2400);
        Add(I18n.RoleLocal,I18n.T("Test Result","测试结果"),LastCheck);
        if(version!=Revision || Revision!=PlannedRevision){Replan();return;}
        if(exitCode==0){Next=Stage.Review;return;}
        Advice=I18n.T("Fix the failing local test before returning to review.\n","先解决测试失败，再回到逐项审阅。\n")+LastCheck;
        Rework("test:"+exitCode);
    }
}
