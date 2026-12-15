using System;

namespace CYANHEM;

public static class I18n
{
    public const string English = "en";
    public const string Chinese = "zh";
    public static string Lang { get; set; } = English;
    public static bool IsZh => string.Equals(Lang, Chinese, StringComparison.OrdinalIgnoreCase);

    public static string Normalize(string value)
    {
        string text = (value ?? "").Trim();
        if (string.Equals(text, Chinese, StringComparison.OrdinalIgnoreCase)
            || string.Equals(text, "zh-CN", StringComparison.OrdinalIgnoreCase)
            || string.Equals(text, "中文", StringComparison.OrdinalIgnoreCase)
            || string.Equals(text, "简体中文", StringComparison.OrdinalIgnoreCase))
            return Chinese;
        return English;
    }

    public static string T(string en, string zh) => IsZh ? zh : en;
    public static string RoleYou => T("You", "你");
    public static string RoleSystem => T("System", "系统");
    public static string RoleLocal => T("Local", "本机");
    public static bool IsYou(string role) => role == "You" || role == "你";
    public static bool IsNoteLabel(string label) => label == "Note" || label == "补充";
    public static bool IsPlanLabel(string label) => label == "Plan" || label == "实施计划";
    public static bool IsReworkLabel(string label) => label == "Rework" || label == "需要返工";
    public static bool IsTestLabel(string label) => label == "Test Result" || label == "测试结果";
    public static bool IsPassCheck(string text) => !string.IsNullOrEmpty(text) && (text.StartsWith("Passed · ", StringComparison.Ordinal) || text.StartsWith("通过 · ", StringComparison.Ordinal));
    public static bool IsFailCheck(string text) => !string.IsNullOrEmpty(text) && (text.StartsWith("Failed", StringComparison.Ordinal) || text.StartsWith("失败", StringComparison.Ordinal));

    public static string LensName(string key) => key switch
    {
        "Functional" or "功能" => T("Functional", "功能"),
        "Architecture" or "架构" => T("Architecture", "架构"),
        "Testing" or "测试" => T("Testing", "测试"),
        "UI" or "界面" => T("UI", "界面"),
        "Regression" or "回归" => T("Regression", "回归"),
        _ => key
    };
}
