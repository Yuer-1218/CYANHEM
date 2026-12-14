using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Text.RegularExpressions;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32.SafeHandles;

namespace CYANHEM;

internal sealed class ProcessGroup : IDisposable
{
    [StructLayout(LayoutKind.Sequential)]
    struct Limits
    {
        public long ProcessTime, JobTime;
        public uint Flags;
        public UIntPtr Min, Max;
        public uint ProcessCount;
        public UIntPtr Affinity;
        public uint Priority, Schedule;
        public ulong ReadOps, WriteOps, OtherOps, BytesRead, BytesWritten, OtherBytes;
        public UIntPtr ProcessMemory, JobMemory, PeakProcess, PeakJob;
    }
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern SafeFileHandle CreateJobObject(IntPtr security, string name);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool SetInformationJobObject(SafeFileHandle job, int type, ref Limits limits, int size);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool AssignProcessToJobObject(SafeFileHandle job, IntPtr process);

    readonly SafeFileHandle handle = CreateJobObject(IntPtr.Zero, null);
    public ProcessGroup()
    {
        var limits = new Limits { Flags = 0x2000 };
        if (handle.IsInvalid || !SetInformationJobObject(handle, 9, ref limits, Marshal.SizeOf(typeof(Limits))))
            throw new Win32Exception(Marshal.GetLastWin32Error());
    }
    public void Attach(Process child)
    {
        if (!AssignProcessToJobObject(handle, child.Handle) && !child.HasExited)
        {
            var error = new Win32Exception(Marshal.GetLastWin32Error());
            child.Kill();
            throw error;
        }
    }
    public void Dispose() => handle.Dispose();
}

public static class CommandLine
{
    static readonly UTF8Encoding Utf8 = new(false);
    public static string Find(string name)
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string[] standard = name == "agy" ? new[]{ Path.Combine(home,@"agy\bin") }
            : new[]{ Path.Combine(home,@"Programs\OpenAI\Codex\bin") };
        foreach (var dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';').Concat(standard))
        {
            try
            {
                string root = Environment.ExpandEnvironmentVariables(dir.Trim().Trim('"'));
                if (!Path.IsPathRooted(root)) continue;
                string path = Path.Combine(root, name + ".exe");
                if (File.Exists(path)) return path;
            }
            catch (ArgumentException) { }
        }
        return null;
    }

    static string Argument(string value)
    {
        var result = new StringBuilder("\"");
        int slashes = 0;
        foreach (char ch in value)
        {
            if (ch == '\\') { slashes++; continue; }
            if (ch == '"') slashes = slashes * 2 + 1;
            result.Append('\\', slashes).Append(ch);
            slashes = 0;
        }
        return result.Append('\\', slashes * 2).Append('"').ToString();
    }

    public static string Redact(string value)
    {
        value = Regex.Replace(value, @"\x1B\[[0-9;]*[A-Za-z]","");
        return Regex.Replace(value, @"(?i)\b(?:sk-|AIza)[a-z0-9_-]{8,}|(?:bearer|token|api[_-]?key|password|authorization)\s*[:= ]+[^,\r\n]+","[已隐藏]");
    }

    static string Failure(string error, string output)
    {
        var lines = Redact(error + "\n" + output).Split(new[]{'\r','\n'}, StringSplitOptions.RemoveEmptyEntries);
        var detail = lines.LastOrDefault(line => Regex.IsMatch(line, "(?i)error|failed|quota|unauthorized|denied|invalid|登录|错误|超时|限额|permission|not found|429|blocked"));
        return Session.Clip(detail ?? lines.LastOrDefault() ?? "未返回诊断信息。请检查登录、权限及网络状态。", 500);
    }

    static string ReadAll(StreamReader reader, bool tail, Action touch, Action<string> progress)
    {
        var buffer = new char[4096];
        var text = new StringBuilder();
        int count;
        while ((count = reader.Read(buffer,0,buffer.Length)) > 0)
        {
            touch();
            if (!tail && text.Length < 100000) text.Append(buffer,0,Math.Min(count, 100000-text.Length));
            if (tail)
            {
                text.Append(buffer,0,count);
                if (text.Length > 4096) text.Remove(0,text.Length-4096);
            }
            progress?.Invoke(new string(buffer,0,count));
        }
        return text.ToString();
    }

    public static string Login(string tool)
    {
        string exe = Find(tool) ?? throw new FileNotFoundException("未找到 " + tool + ".exe，请检查 PATH。");
        var spec = new ProcessStartInfo(exe, tool == "agy" ? "login --status" : "login status")
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
            StandardOutputEncoding = Utf8, StandardErrorEncoding = Utf8
        };
        using var child = Process.Start(spec);
        child.WaitForExit(12000);
        if (!child.HasExited) { child.Kill(); throw new TimeoutException(tool + " 登录状态检查超时。"); }
        return child.ExitCode == 0 ? "已登录" : "未登录，请在终端运行 " + (tool == "agy" ? "agy login" : "codex login");
    }

    public static Task<string> Invoke(Stage stage, string directory, string prompt, int timeout,
        TimeSpan runRemaining, bool approveTools, Action<string> progress, CancellationToken stop)
        => Task.Run(() => Run(stage,directory,prompt,timeout,runRemaining,approveTools,progress,stop),stop);

    static string Run(Stage stage, string directory, string prompt, int timeout,
        TimeSpan runRemaining, bool approveTools, Action<string> progress, CancellationToken stop)
    {
        bool work = stage == Stage.Work;
        string tool = work ? "agy" : "codex";
        string exe = Find(tool) ?? throw new FileNotFoundException("未找到 " + tool + ".exe，请检查 PATH。");
        if (!Directory.Exists(directory)) throw new DirectoryNotFoundException("项目目录已移动或不可访问。");
        string result = Path.Combine(Path.GetTempPath(), "cyanhem-" + Guid.NewGuid().ToString("N") + ".txt");
        string flags = work
            ? "--mode accept-edits --disable-slash-commands --output-format text --print "
                + Argument(prompt) + (approveTools ? " --dangerously-skip-permissions" : "")
            : "exec --sandbox read-only --skip-git-repo-check --ephemeral --color never -C " + Argument(directory) + " -o " + Argument(result) + " -";
        if (exe.Length + flags.Length > 28000)
            throw new InvalidOperationException("命令过长。请精简任务目标或补充说明后重试。");
        var spec = new ProcessStartInfo(exe,flags)
        {
            WorkingDirectory = directory, UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
            StandardOutputEncoding = Utf8, StandardErrorEncoding = Utf8
        };
        stop.ThrowIfCancellationRequested();
        using var group = new ProcessGroup();
        using var child = Process.Start(spec);
        group.Attach(child);
        using var registration = stop.Register(group.Dispose);
        var clock = Stopwatch.StartNew();
        long activity = Stopwatch.GetTimestamp();
        void Touch() => Interlocked.Exchange(ref activity, Stopwatch.GetTimestamp());
        long lastProgress = 0;
        void Report(string chunk)
        {
            if (progress==null) return;
            if(string.IsNullOrWhiteSpace(chunk)) return;
            long now=Stopwatch.GetTimestamp();
            if(Interlocked.Read(ref lastProgress)==0 ||
                (now-Interlocked.Read(ref lastProgress))/(double)Stopwatch.Frequency>=2)
            {
                Interlocked.Exchange(ref lastProgress,now);
                progress((work ? "Antigravity" : "Codex") + " 有新输出");
            }
        }
        var stdout = Task.Run(() => ReadAll(child.StandardOutput, false, Touch, Report));
        var stderr = Task.Run(() => ReadAll(child.StandardError, true, Touch, Report));
        try
        {
            var inputTask=Task.Run(() =>
            {
                try
                {
                    if(!work)
                    {
                        byte[] input=Utf8.GetBytes(prompt);
                        child.StandardInput.BaseStream.Write(input,0,input.Length);
                    }
                    child.StandardInput.Close();
                }
                catch(IOException) when(child.HasExited || stop.IsCancellationRequested) { }
            });
            Task pump = Task.WhenAll(stdout,stderr,inputTask);
            while (!child.WaitForExit(400))
            {
                stop.ThrowIfCancellationRequested();
                if (inputTask.IsFaulted) inputTask.GetAwaiter().GetResult();
                if (clock.Elapsed >= runRemaining)
                {
                    group.Dispose(); child.WaitForExit();
                    throw new TimeoutException("本次自动协作达到设置的运行时限。");
                }
                double idleSeconds = (Stopwatch.GetTimestamp()-Interlocked.Read(ref activity))/(double)Stopwatch.Frequency;
                if (idleSeconds >= TimeSpan.FromMinutes(timeout).TotalSeconds)
                {
                    group.Dispose(); child.WaitForExit();
                    throw new TimeoutException("命令行 " + timeout + " 分钟没有新输出，已自动停止。");
                }
            }
            stop.ThrowIfCancellationRequested();
            group.Dispose();
            if (!pump.Wait(TimeSpan.FromSeconds(8))) throw new IOException("命令行输出未正常结束。");
            if (child.ExitCode != 0)
                throw new InvalidOperationException($"{tool} 退出码 {child.ExitCode} · " + Failure(stderr.Result, stdout.Result));
            string response = work ? stdout.Result : File.Exists(result) ? File.ReadAllText(result) : "";
            if (string.IsNullOrWhiteSpace(response))
                throw new InvalidOperationException(tool + " 未返回结果 · " + Failure(stderr.Result, ""));
            if (response.Length > 96000) throw new InvalidOperationException("输出异常过长，本轮暂不采纳。");
            return Redact(response).Trim();
        }
        finally
        {
            try { if (!work && File.Exists(result)) File.Delete(result); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    public static Task<Tuple<int,string>> Test(string directory,string command,TimeSpan remaining,CancellationToken token)
        => Task.Run(() =>
    {
        if(string.IsNullOrWhiteSpace(command))throw new InvalidOperationException("本地验证命令为空。");
        var encoded=Convert.ToBase64String(Encoding.Unicode.GetBytes(
            "[Console]::OutputEncoding=[Text.UTF8Encoding]::new($false)\n$ErrorActionPreference='Stop'\n"+
            command+"\nif (!$?) { exit 1 }\nif ($null -ne $LASTEXITCODE) { exit $LASTEXITCODE }"));
        var shell=Path.Combine(Environment.SystemDirectory,@"WindowsPowerShell\v1.0\powershell.exe");
        var start=new ProcessStartInfo(shell,"-NoLogo -NoProfile -NonInteractive -EncodedCommand "+encoded)
        {
            WorkingDirectory=directory,UseShellExecute=false,CreateNoWindow=true,
            RedirectStandardOutput=true,RedirectStandardError=true,RedirectStandardInput=true,
            StandardOutputEncoding=Utf8,StandardErrorEncoding=Utf8
        };
        token.ThrowIfCancellationRequested();
        using var group=new ProcessGroup();
        using var child=Process.Start(start);
        group.Attach(child);
        using var registration=token.Register(group.Dispose);
        child.StandardInput.Close();
        var output=Task.Run(()=>ReadAll(child.StandardOutput,true,()=>{},null));
        var errors=Task.Run(()=>ReadAll(child.StandardError,true,()=>{},null));
        var timer=Stopwatch.StartNew();
        while(!child.WaitForExit(300))
        {
            token.ThrowIfCancellationRequested();
            if(timer.Elapsed>=remaining)throw new TimeoutException("本地验证超时。");
        }
        token.ThrowIfCancellationRequested();
        group.Dispose();
        if(!Task.WaitAll(new Task[]{output,errors},5000))throw new IOException("测试输出未关闭。");
        return Tuple.Create(child.ExitCode,Redact((output.Result+"\n"+errors.Result).Trim()));
    },token);

    public static async Task<string> Preview(Stage next, int round, CancellationToken cancel)
    {
        await Task.Delay(2100, cancel);
        return next switch
        {
            Stage.Plan => "PLAN\nAC1 | 切换筛选后保留任务顺序\nAC2 | 筛选结果为空时给出提示\nSTEPS\n1. 为任务列表增加完成状态筛选，默认展示全部。\n2. 切换筛选后保留原顺序，补充空列表测试。\n\n验收条件\n能切换「全部 / 已完成 / 未完成」，没有匹配项时显示空状态。",
            Stage.Work when round == 1 => "已模拟完成筛选逻辑和三个切换按钮。验证了全部、已完成和未完成三种筛选结果。",
            Stage.Work => "已模拟补充空状态，并对没有匹配项的列表添加回归测试。四种场景均已覆盖。",
            Stage.Review when round == 1 => "REVISE\nAC1 | OK | 筛选顺序符合预期\nAC2 | FIX | 空列表缺少提示，请补充测试。",
            Stage.Audit => "PASS\nAC1 | OK | 独立复核了三种筛选与顺序\nAC2 | OK | 空结果和恢复列表两条路径均已覆盖",
            _ => "PASS\nAC1 | OK | 顺序测试通过\nAC2 | OK | 补齐空状态和回归测试"
        };
    }
}
