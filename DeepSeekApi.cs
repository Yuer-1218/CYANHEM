using System;
using System.IO;
using System.Net;
using System.Text;
using System.Linq;
using System.Diagnostics;
using System.Collections;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace CYANHEM;

public sealed class DeepSeekConfig
{
    public const string DefaultBaseUrl = "https://api.deepseek.com";
    public const string DefaultModel = "deepseek-reasoner";
    public string ApiKey { get; set; } = "";
    public string BaseUrl { get; set; } = DefaultBaseUrl;
    public string Model { get; set; } = DefaultModel;
}

public static class DeepSeekApi
{
    static readonly byte[] Entropy = Encoding.UTF8.GetBytes("CYANHEM.DeepSeek.v1");
    static readonly UTF8Encoding Utf8 = new(false);
    static readonly string[] IgnoredDirs = { ".git", "node_modules", "bin", "obj", ".vs", "__pycache__", ".venv", "venv" };

    static DeepSeekApi()
    {
        try { ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12 | SecurityProtocolType.Tls11 | SecurityProtocolType.Tls; }
        catch { }
    }

    static JavaScriptSerializer Json() => new() { MaxJsonLength = 32 * 1024 * 1024 };

    public static string ProtectKey(string plain)
    {
        if (string.IsNullOrWhiteSpace(plain)) return "";
        byte[] encrypted = ProtectedData.Protect(Utf8.GetBytes(plain.Trim()), Entropy, DataProtectionScope.CurrentUser);
        return Convert.ToBase64String(encrypted);
    }

    public static string UnprotectKey(string cipher)
    {
        if (string.IsNullOrWhiteSpace(cipher)) return "";
        try
        {
            byte[] plain = ProtectedData.Unprotect(Convert.FromBase64String(cipher.Trim()), Entropy, DataProtectionScope.CurrentUser);
            return Utf8.GetString(plain).Trim();
        }
        catch { return ""; }
    }

    public static string ResolveKey(string storedCipher)
    {
        string key = UnprotectKey(storedCipher);
        if (!string.IsNullOrWhiteSpace(key)) return key;
        return (Environment.GetEnvironmentVariable("DEEPSEEK_API_KEY") ?? "").Trim();
    }

    public static string NormalizeBaseUrl(string url)
    {
        string cleaned = string.IsNullOrWhiteSpace(url) ? DeepSeekConfig.DefaultBaseUrl : url.Trim().TrimEnd('/');
        if (!Uri.TryCreate(cleaned, UriKind.Absolute, out Uri parsed) ||
            (parsed.Scheme != Uri.UriSchemeHttp && parsed.Scheme != Uri.UriSchemeHttps))
            throw new InvalidOperationException(I18n.T("DeepSeek Base URL must start with http:// or https://.","DeepSeek 接口地址必须以 http:// 或 https:// 开头。"));
        return cleaned;
    }

    static string Endpoint(string baseUrl, string suffix)
    {
        string root = NormalizeBaseUrl(baseUrl);
        if (root.EndsWith("/chat/completions", StringComparison.OrdinalIgnoreCase))
            return suffix == "/chat/completions" ? root : root.Substring(0, root.Length - "/chat/completions".Length) + suffix;
        return root + suffix;
    }

    static string RedactWithKey(string text, string apiKey)
    {
        if (string.IsNullOrEmpty(text)) return "";
        if (!string.IsNullOrEmpty(apiKey)) text = text.Replace(apiKey, "[已隐藏]");
        return CommandLine.Redact(text);
    }

    static string HttpJson(string method, string url, string apiKey, string body, int timeoutMs, CancellationToken stop)
    {
        stop.ThrowIfCancellationRequested();
        var request = (HttpWebRequest)WebRequest.Create(url);
        request.Method = method;
        request.Timeout = Math.Max(3000, timeoutMs);
        request.ReadWriteTimeout = Math.Max(3000, timeoutMs);
        request.Headers["Authorization"] = "Bearer " + apiKey;
        request.Accept = "application/json";
        if (body != null) request.ContentType = "application/json; charset=utf-8";
        using var reg = stop.Register(() => { try { request.Abort(); } catch { } });
        try
        {
            if (body != null)
            {
                byte[] bytes = Utf8.GetBytes(body);
                request.ContentLength = bytes.Length;
                using var stream = request.GetRequestStream();
                stream.Write(bytes, 0, bytes.Length);
            }
            using var response = (HttpWebResponse)request.GetResponse();
            using var reader = new StreamReader(response.GetResponseStream(), Utf8);
            return reader.ReadToEnd();
        }
        catch (WebException error)
        {
            stop.ThrowIfCancellationRequested();
            if (error.Status == WebExceptionStatus.Timeout)
                throw new TimeoutException(I18n.T("DeepSeek API request timed out and was stopped.","DeepSeek API 请求超时，已自动停止。"));
            if (error.Status == WebExceptionStatus.RequestCanceled)
                throw new OperationCanceledException(stop);
            int code = 0;
            string detail = "";
            if (error.Response is HttpWebResponse failed)
            {
                code = (int)failed.StatusCode;
                try
                {
                    using var reader = new StreamReader(failed.GetResponseStream(), Utf8);
                    detail = reader.ReadToEnd();
                }
                catch { }
            }
            string clean = Session.Clip(RedactWithKey(string.IsNullOrWhiteSpace(detail) ? error.Message : detail, apiKey), 420);
            if (code == 401 || code == 403)
                throw new InvalidOperationException(I18n.T($"Invalid DeepSeek API key or unauthorized (HTTP {code}). Check Settings.",$"DeepSeek API 密钥无效或无权限（HTTP {code}），请在运行设置中核对 API Key。"));
            if (code == 402)
                throw new InvalidOperationException(I18n.T($"DeepSeek insufficient balance (HTTP 402 · quota): {clean}",$"DeepSeek 账户余额不足（HTTP 402 · insufficient balance / quota）：{clean}"));
            if (code == 429)
                throw new InvalidOperationException(I18n.T($"DeepSeek rate or quota limit reached (HTTP 429 · rate limit): {clean}",$"DeepSeek API 触发速率或额度限制（HTTP 429 · rate limit）：{clean}"));
            if (code > 0)
                throw new HttpStatusException(code, $"DeepSeek API HTTP {code} · {clean}");
            throw new IOException(I18n.T("Cannot reach DeepSeek API · ","无法连接 DeepSeek API · ") + clean);
        }
    }

    sealed class HttpStatusException : InvalidOperationException
    {
        public int StatusCode { get; }
        public HttpStatusException(int code, string message) : base(message) { StatusCode = code; }
    }

    public static Task<string> TestConnection(DeepSeekConfig config, CancellationToken stop) => Task.Run(() =>
    {
        if (string.IsNullOrWhiteSpace(config?.ApiKey))
            throw new InvalidOperationException(I18n.T("Enter a DeepSeek API Key or set DEEPSEEK_API_KEY first.","请先填写 DeepSeek API Key，或设置环境变量 DEEPSEEK_API_KEY。"));
        string raw = HttpJson("GET", Endpoint(config.BaseUrl, "/models"), config.ApiKey.Trim(), null, 15000, stop);
        var parsed = Json().DeserializeObject(raw) as Dictionary<string, object>;
        var names = new List<string>();
        if (parsed != null && parsed.TryGetValue("data", out object dataObj) && dataObj is object[] list)
        {
            foreach (var item in list)
            {
                if (item is Dictionary<string, object> dict && dict.TryGetValue("id", out object idObj) && idObj != null)
                    names.Add(idObj.ToString());
            }
        }
        return names.Count > 0
            ? I18n.T("Connected · Models: ","连接成功 · 可用模型：") + string.Join(", ", names.Take(6))
            : I18n.T("Connected · Endpoint OK","连接成功 · 接口响应正常");
    }, stop);

    public static string ResolveWorkspacePath(string root, string relative, bool forWrite)
    {
        string rootFull = ProjectData.NormalizePath(root);
        if (string.IsNullOrWhiteSpace(rootFull)) throw new InvalidOperationException(I18n.T("Invalid workspace directory.","无效工作区目录。"));
        string rel = (relative ?? "").Trim();
        if (rel == "" || rel == ".")
        {
            if (forWrite) throw new InvalidOperationException(I18n.T("Target file path cannot be empty.","写入文件路径不能为空。"));
            return rootFull;
        }
        if (Path.IsPathRooted(rel)) throw new UnauthorizedAccessException(I18n.T("Absolute paths outside workspace are blocked: ","禁止访问工作区之外的绝对路径：") + rel);
        string combined = Path.GetFullPath(Path.Combine(rootFull, rel));
        string prefix = rootFull.EndsWith("\\", StringComparison.Ordinal) ? rootFull : rootFull + "\\";
        bool inside = string.Equals(combined, rootFull, StringComparison.OrdinalIgnoreCase)
            || combined.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
        if (!inside) throw new UnauthorizedAccessException(I18n.T("Path escapes project directory: ","禁止越出项目目录访问：") + rel);
        string tail = combined.Length > rootFull.Length ? combined.Substring(rootFull.Length).TrimStart('\\', '/') : "";
        if (forWrite && (string.Equals(tail, ".git", StringComparison.OrdinalIgnoreCase)
            || tail.StartsWith(".git\\", StringComparison.OrdinalIgnoreCase)
            || tail.StartsWith(".git/", StringComparison.OrdinalIgnoreCase)))
            throw new UnauthorizedAccessException(I18n.T("Modifying .git directory directly is blocked.","禁止直接修改 .git 目录。"));
        return combined;
    }

    static string ListFiles(string root, string subPath, int maxEntries)
    {
        string target = ResolveWorkspacePath(root, subPath, false);
        if (!Directory.Exists(target)) return "目录不存在：" + subPath;
        int limit = Math.Max(10, Math.Min(250, maxEntries <= 0 ? 120 : maxEntries));
        var results = new List<string>();
        string rootFull = ProjectData.NormalizePath(root);
        void Walk(string current)
        {
            if (results.Count >= limit) return;
            foreach (string file in Directory.EnumerateFiles(current).OrderBy(p => p, StringComparer.OrdinalIgnoreCase))
            {
                if (results.Count >= limit) return;
                string rel = file.Substring(rootFull.Length).TrimStart('\\', '/').Replace('\\', '/');
                long size = 0;
                try { size = new FileInfo(file).Length; } catch { }
                results.Add($"{rel} ({size}B)");
            }
            foreach (string dir in Directory.EnumerateDirectories(current).OrderBy(p => p, StringComparer.OrdinalIgnoreCase))
            {
                if (results.Count >= limit) return;
                string name = Path.GetFileName(dir);
                if (IgnoredDirs.Any(ig => string.Equals(ig, name, StringComparison.OrdinalIgnoreCase))) continue;
                Walk(dir);
            }
        }
        Walk(target);
        if (results.Count == 0) return "(空目录)";
        return string.Join("\n", results) + (results.Count >= limit ? "\n…（已截断，最多列出 " + limit + " 项）" : "");
    }

    static string ReadWorkspaceFile(string root, string path, int startLine, int maxLines)
    {
        string target = ResolveWorkspacePath(root, path, false);
        if (!File.Exists(target)) return "文件不存在：" + path;
        var info = new FileInfo(target);
        if (info.Length > 2 * 1024 * 1024) return "文件超过 2 MB，请先用 search_text 定位。";
        byte[] sample = new byte[(int)Math.Min(4096, info.Length)];
        using (var fs = File.OpenRead(target)) fs.Read(sample, 0, sample.Length);
        if (sample.Any(b => b == 0)) return "检测到二进制文件，无法以文本读取：" + path;
        string[] lines = File.ReadAllLines(target, Encoding.UTF8);
        int start = Math.Max(1, startLine <= 0 ? 1 : startLine);
        int count = Math.Max(1, Math.Min(250, maxLines <= 0 ? 200 : maxLines));
        if (start > lines.Length && lines.Length > 0) return $"文件共 {lines.Length} 行，起始行 {start} 超出范围。";
        var sb = new StringBuilder();
        int end = Math.Min(lines.Length, start + count - 1);
        sb.AppendLine($"[{path} 第 {start}-{end} 行 / 共 {lines.Length} 行]");
        for (int i = start - 1; i < end; i++)
        {
            sb.Append(i + 1).Append(": ").AppendLine(lines[i]);
            if (sb.Length > 22000) { sb.AppendLine("…（内容已截断）"); break; }
        }
        return sb.ToString();
    }

    static string SearchText(string root, string query, string subPath)
    {
        if (string.IsNullOrWhiteSpace(query)) return "搜索词不能为空。";
        string target = ResolveWorkspacePath(root, subPath, false);
        string rootFull = ProjectData.NormalizePath(root);
        var hits = new List<string>();
        void ScanFile(string file)
        {
            if (hits.Count >= 60) return;
            try
            {
                var info = new FileInfo(file);
                if (info.Length > 1024 * 1024) return;
                string rel = file.Substring(rootFull.Length).TrimStart('\\', '/').Replace('\\', '/');
                int lineNo = 0;
                foreach (string line in File.ReadLines(file, Encoding.UTF8))
                {
                    lineNo++;
                    if (line.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        hits.Add($"{rel}:{lineNo}: {Session.Clip(line.Trim(), 180)}");
                        if (hits.Count >= 60) return;
                    }
                }
            }
            catch { }
        }
        void Walk(string dir)
        {
            if (hits.Count >= 60) return;
            foreach (string file in Directory.EnumerateFiles(dir)) ScanFile(file);
            foreach (string sub in Directory.EnumerateDirectories(dir))
            {
                string name = Path.GetFileName(sub);
                if (IgnoredDirs.Any(ig => string.Equals(ig, name, StringComparison.OrdinalIgnoreCase))) continue;
                Walk(sub);
            }
        }
        if (File.Exists(target)) ScanFile(target);
        else if (Directory.Exists(target)) Walk(target);
        else return "路径不存在：" + subPath;
        return hits.Count == 0 ? "未找到匹配项。" : string.Join("\n", hits);
    }

    static string GitDiff(string root, CancellationToken stop)
    {
        string git = CommandLine.Find("git");
        if (git == null) return "未检测到 git，请使用 list_files 和 read_file 检查文件。";
        string RunGit(string args)
        {
            var spec = new ProcessStartInfo(git, args)
            {
                WorkingDirectory = root, UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardOutput = true, RedirectStandardError = true,
                StandardOutputEncoding = Utf8, StandardErrorEncoding = Utf8
            };
            spec.EnvironmentVariables["GIT_TERMINAL_PROMPT"] = "0";
            using var group = new ProcessGroup();
            using var p = Process.Start(spec);
            group.Attach(p);
            using var reg = stop.Register(group.Dispose);
            var stdout = p.StandardOutput.ReadToEndAsync();
            var stderr = p.StandardError.ReadToEndAsync();
            if (!p.WaitForExit(15000)) { group.Dispose(); return "(git 超时)"; }
            return p.ExitCode == 0 ? stdout.Result.Trim() : "";
        }
        if (RunGit("rev-parse --is-inside-work-tree") != "true") return "当前目录不是 Git 仓库。";
        string status = RunGit("status --short");
        string diff = RunGit("diff --no-color");
        return "【git status】\n" + (status == "" ? "(无变更)" : Session.Clip(status, 2000))
            + "\n【git diff】\n" + (diff == "" ? "(无未暂存差异)" : Session.Clip(diff, 8000));
    }

    static string WriteWorkspaceFile(string root, string path, string content)
    {
        string target = ResolveWorkspacePath(root, path, true);
        string parent = Path.GetDirectoryName(target);
        if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);
        File.WriteAllText(target, content ?? "", Utf8);
        return $"已写入 {path}（{(content ?? "").Length} 字符）。";
    }

    static string ReplaceWorkspaceText(string root, string path, string oldText, string newText)
    {
        string target = ResolveWorkspacePath(root, path, true);
        if (!File.Exists(target)) return "文件不存在：" + path;
        if (string.IsNullOrEmpty(oldText)) return "old_text 不能为空。";
        string original = File.ReadAllText(target, Utf8);
        int idx = original.IndexOf(oldText, StringComparison.Ordinal);
        if (idx < 0) return "未在文件中找到完全匹配的 old_text，请先 read_file 核对内容。";
        string updated = original.Substring(0, idx) + (newText ?? "") + original.Substring(idx + oldText.Length);
        File.WriteAllText(target, updated, Utf8);
        return $"已更新 {path}。";
    }

    static string DeleteWorkspaceFile(string root, string path)
    {
        string target = ResolveWorkspacePath(root, path, true);
        if (!File.Exists(target)) return "文件不存在：" + path;
        File.Delete(target);
        return $"已删除 {path}。";
    }

    static string BuildSnapshotFallback(string root)
    {
        var sb = new StringBuilder();
        sb.AppendLine(I18n.T("[Workspace Snapshot (read-only fallback)]","【工作区文件概览（回退只读快照）】"));
        string listing = ListFiles(root, "", 80);
        sb.AppendLine(listing);
        string rootFull = ProjectData.NormalizePath(root);
        int budget = 16000;
        foreach (string line in listing.Split('\n'))
        {
            if (budget <= 0) break;
            int idx = line.LastIndexOf(" (", StringComparison.Ordinal);
            if (idx <= 0) continue;
            string rel = line.Substring(0, idx).Trim();
            string full = Path.Combine(rootFull, rel.Replace('/', '\\'));
            if (!File.Exists(full)) continue;
            var info = new FileInfo(full);
            if (info.Length == 0 || info.Length > 24000) continue;
            string excerpt = ReadWorkspaceFile(root, rel, 1, 120);
            if (excerpt.StartsWith("检测到二进制", StringComparison.Ordinal)) continue;
            sb.AppendLine("\n" + Session.Clip(excerpt, Math.Min(3500, budget)));
            budget -= Math.Min(3500, excerpt.Length);
        }
        return sb.ToString();
    }

    static object[] ToolDefinitions(bool writing)
    {
        object Param(string type, string desc) => new Dictionary<string, object> { ["type"] = type, ["description"] = desc };
        object Fn(string name, string desc, Dictionary<string, object> props, string[] req) => new Dictionary<string, object>
        {
            ["type"] = "function",
            ["function"] = new Dictionary<string, object>
            {
                ["name"] = name,
                ["description"] = desc,
                ["parameters"] = new Dictionary<string, object>
                {
                    ["type"] = "object",
                    ["properties"] = props,
                    ["required"] = req
                }
            }
        };
        var tools = new List<object>
        {
            Fn("list_files", "列出项目工作区内的文件列表（只读）", new Dictionary<string, object> {
                ["path"] = Param("string", "相对路径，留空表示根目录"),
                ["max_entries"] = Param("integer", "最多返回条目数，默认 120")
            }, new string[0]),
            Fn("read_file", "读取项目工作区内指定文本文件（只读）", new Dictionary<string, object> {
                ["path"] = Param("string", "相对文件路径"),
                ["start_line"] = Param("integer", "起始行号（从 1 开始）"),
                ["max_lines"] = Param("integer", "最多读取行数，默认 200")
            }, new[] { "path" }),
            Fn("search_text", "在工作区文本文件中搜索关键字（只读）", new Dictionary<string, object> {
                ["query"] = Param("string", "要搜索的关键字"),
                ["path"] = Param("string", "可选相对子目录或文件")
            }, new[] { "query" }),
            Fn("git_diff", "查看当前项目目录的 git status 与 git diff（只读）", new Dictionary<string, object>(), new string[0])
        };
        if (writing)
        {
            tools.Add(Fn("write_file", "创建或覆盖工作区内的文本文件", new Dictionary<string, object> {
                ["path"] = Param("string", "相对文件路径"),
                ["content"] = Param("string", "完整文件内容（UTF-8）")
            }, new[] { "path", "content" }));
            tools.Add(Fn("replace_text", "精确替换工作区内文本文件中的一段内容", new Dictionary<string, object> {
                ["path"] = Param("string", "相对文件路径"),
                ["old_text"] = Param("string", "原文件中需要被替换的精确片段"),
                ["new_text"] = Param("string", "替换后的新片段")
            }, new[] { "path", "old_text", "new_text" }));
            tools.Add(Fn("delete_file", "删除工作区内的指定文件", new Dictionary<string, object> {
                ["path"] = Param("string", "相对文件路径")
            }, new[] { "path" }));
        }
        return tools.ToArray();
    }

    static string ExecuteTool(string root, bool writing, string name, string rawArgs, CancellationToken stop)
    {
        var args = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
        if (!string.IsNullOrWhiteSpace(rawArgs))
        {
            try
            {
                if (Json().DeserializeObject(rawArgs) is Dictionary<string, object> dict)
                    foreach (var kv in dict) args[kv.Key] = kv.Value;
            }
            catch (Exception ex) { return "工具参数 JSON 解析失败：" + ex.Message; }
        }
        string Str(string key) => args.TryGetValue(key, out object v) && v != null ? Convert.ToString(v) : "";
        int Int(string key) => args.TryGetValue(key, out object v) && v != null && int.TryParse(Convert.ToString(v), out int n) ? n : 0;
        try
        {
            return name switch
            {
                "list_files" => ListFiles(root, Str("path"), Int("max_entries")),
                "read_file" => ReadWorkspaceFile(root, Str("path"), Int("start_line"), Int("max_lines")),
                "search_text" => SearchText(root, Str("query"), Str("path")),
                "git_diff" => GitDiff(root, stop),
                "write_file" when writing => WriteWorkspaceFile(root, Str("path"), Str("content")),
                "replace_text" when writing => ReplaceWorkspaceText(root, Str("path"), Str("old_text"), Str("new_text")),
                "delete_file" when writing => DeleteWorkspaceFile(root, Str("path")),
                "write_file" or "replace_text" or "delete_file" => "当前阶段为只读阶段，禁止修改文件。",
                _ => "未知工具：" + name
            };
        }
        catch (Exception ex) { return "工具执行失败：" + CommandLine.Redact(ex.Message); }
    }

    public static Task<string> Invoke(Stage stage, string directory, string prompt, DeepSeekConfig config,
        int timeoutMinutes, TimeSpan runRemaining, Action<string> progress, CancellationToken stop, TimeSpan? idleLimit = null)
        => Task.Run(() => Run(stage, directory, prompt, config, timeoutMinutes, runRemaining, progress, stop, idleLimit), stop);

    static string Run(Stage stage, string directory, string prompt, DeepSeekConfig config,
        int timeoutMinutes, TimeSpan runRemaining, Action<string> progress, CancellationToken stop, TimeSpan? idleLimit)
    {
        if (config == null || string.IsNullOrWhiteSpace(config.ApiKey))
            throw new InvalidOperationException(I18n.T("DeepSeek API Key not configured. Enter it in Settings or set DEEPSEEK_API_KEY.","未配置 DeepSeek API Key。请在「运行设置」中填写 API Key，或配置环境变量 DEEPSEEK_API_KEY。"));
        if (!Directory.Exists(directory))
            throw new DirectoryNotFoundException(I18n.T("Project directory is missing or inaccessible.","项目目录已移动或不可访问。"));

        string apiKey = config.ApiKey.Trim();
        string model = string.IsNullOrWhiteSpace(config.Model) ? DeepSeekConfig.DefaultModel : config.Model.Trim();
        string url = Endpoint(config.BaseUrl, "/chat/completions");
        bool writing = stage == Stage.Work;
        var clock = Stopwatch.StartNew();
        TimeSpan perCallLimit = idleLimit ?? TimeSpan.FromMinutes(Math.Max(1, timeoutMinutes));

        string overview = Session.Clip(ListFiles(directory, "", 80), 3500);
        string sysPrompt = writing
            ? I18n.T("You are DeepSeek builder. Use the workspace-sandboxed file tools to inspect and edit files strictly within the project directory. Never fabricate edits. Report results concisely.",
                "你是 DeepSeek 协作实施者。你可以通过提供的受限工作区工具读取和修改当前项目目录内的文件，禁止编造未实际修改的结果。完成后严格按要求给出简洁报告。")
            : I18n.T("You are DeepSeek read-only architect and reviewer. Use the read-only tools to inspect actual project files and git diff. Never fabricate file contents. Follow the exact output protocol with no extra text or code fences.",
                "你是 DeepSeek 只读架构与审阅专家。你可以调用提供的只读工具检查当前项目文件与 git diff，严禁编造未读取过的文件内容。最终答复必须严格遵守用户提示中的输出协议格式，不加多余文字或代码围栏。");

        var messages = new List<Dictionary<string, object>>
        {
            new() { ["role"] = "system", ["content"] = sysPrompt },
            new() { ["role"] = "user", ["content"] = prompt + I18n.T("\n\n[Workspace File Overview]\n","\n\n【当前工作区文件列表（供快速定位）】\n") + overview }
        };

        var serializer = Json();
        object[] tools = ToolDefinitions(writing);
        bool useTools = true;
        const int maxTurns = 24;

        for (int turn = 0; turn < maxTurns; turn++)
        {
            stop.ThrowIfCancellationRequested();
            TimeSpan remaining = runRemaining - clock.Elapsed;
            if (remaining <= TimeSpan.Zero)
                throw new TimeoutException(I18n.T("Single-run duration limit reached.","本次自动协作达到设置的运行时限。"));
            int reqMs = (int)Math.Min(int.MaxValue / 2, Math.Max(3000, Math.Min(remaining.TotalMilliseconds, perCallLimit.TotalMilliseconds)));

            var payload = new Dictionary<string, object>
            {
                ["model"] = model,
                ["messages"] = messages
            };
            if (useTools) payload["tools"] = tools;

            progress?.Invoke(I18n.T($"DeepSeek ({model}) working (step {turn + 1})",$"DeepSeek ({model}) 正在处理（第 {turn + 1} 步）"));
            string raw;
            try
            {
                raw = HttpJson("POST", url, apiKey, serializer.Serialize(payload), reqMs, stop);
            }
            catch (HttpStatusException ex) when (useTools && turn == 0 && ex.StatusCode == 400
                && (ex.Message.IndexOf("tool", StringComparison.OrdinalIgnoreCase) >= 0
                    || ex.Message.IndexOf("function", StringComparison.OrdinalIgnoreCase) >= 0))
            {
                if (writing)
                    throw new InvalidOperationException(I18n.T("This DeepSeek model/endpoint does not support tool calling and cannot edit workspace files directly. Switch to deepseek-chat / deepseek-reasoner or use DeepSeek as read-only Guide.",
                        "当前 DeepSeek 模型或接口不支持工具调用，无法直接写入项目文件。请切换为 deepseek-chat 或 deepseek-reasoner，或将 DeepSeek 设为只读指导方。"));
                useTools = false;
                messages[1]["content"] = prompt + "\n\n" + BuildSnapshotFallback(directory);
                progress?.Invoke(I18n.T("Endpoint does not support tools; retrying with read-only workspace snapshot","当前接口不支持工具调用，改用只读文件快照重试"));
                continue;
            }

            var rootObj = serializer.DeserializeObject(raw) as Dictionary<string, object>;
            if (rootObj == null || !rootObj.TryGetValue("choices", out object choicesObj) || !(choicesObj is object[] choices) || choices.Length == 0)
                throw new InvalidOperationException(I18n.T("Invalid DeepSeek API response: missing choices.","DeepSeek API 返回格式异常，缺少 choices。"));
            var firstChoice = choices[0] as Dictionary<string, object>;
            var msg = firstChoice != null && firstChoice.TryGetValue("message", out object msgObj) ? msgObj as Dictionary<string, object> : null;
            if (msg == null) throw new InvalidOperationException(I18n.T("Invalid DeepSeek API response: missing message.","DeepSeek API 返回格式异常，缺少 message。"));

            string content = msg.TryGetValue("content", out object cObj) && cObj != null ? Convert.ToString(cObj) : "";
            string reasoning = msg.TryGetValue("reasoning_content", out object rObj) && rObj != null ? Convert.ToString(rObj) : null;
            object[] toolCalls = msg.TryGetValue("tool_calls", out object tcObj) ? tcObj as object[] : null;

            if (useTools && toolCalls != null && toolCalls.Length > 0)
            {
                var assistantTurn = new Dictionary<string, object>
                {
                    ["role"] = "assistant",
                    ["content"] = content,
                    ["tool_calls"] = toolCalls
                };
                if (reasoning != null) assistantTurn["reasoning_content"] = reasoning;
                messages.Add(assistantTurn);

                foreach (var callObj in toolCalls)
                {
                    stop.ThrowIfCancellationRequested();
                    var call = callObj as Dictionary<string, object>;
                    if (call == null) continue;
                    string callId = call.TryGetValue("id", out object idObj) && idObj != null ? Convert.ToString(idObj) : Guid.NewGuid().ToString("N");
                    var fn = call.TryGetValue("function", out object fnObj) ? fnObj as Dictionary<string, object> : null;
                    string fnName = fn != null && fn.TryGetValue("name", out object nObj) && nObj != null ? Convert.ToString(nObj) : "";
                    string fnArgs = fn != null && fn.TryGetValue("arguments", out object aObj) && aObj != null ? Convert.ToString(aObj) : "";
                    progress?.Invoke(I18n.T("DeepSeek tool · ","DeepSeek 调用工具 · ") + fnName);
                    string toolResult = Session.Clip(ExecuteTool(directory, writing, fnName, fnArgs, stop), 16000);
                    messages.Add(new Dictionary<string, object>
                    {
                        ["role"] = "tool",
                        ["tool_call_id"] = callId,
                        ["content"] = toolResult
                    });
                }
                continue;
            }

            if (string.IsNullOrWhiteSpace(content))
                throw new InvalidOperationException(I18n.T("DeepSeek API returned empty text.","DeepSeek API 未返回有效文本结果。"));
            if (content.Length > 96000)
                throw new InvalidOperationException(I18n.T("DeepSeek response exceeded safe length limit.","DeepSeek 输出异常过长，本轮暂不采纳。"));
            return RedactWithKey(content, apiKey).Trim();
        }

        throw new InvalidOperationException(I18n.T("DeepSeek reached max tool steps (24) for a single stage and paused safely.","DeepSeek 单阶段工具调用步数达到上限（24 步），已安全暂停。"));
    }
}
