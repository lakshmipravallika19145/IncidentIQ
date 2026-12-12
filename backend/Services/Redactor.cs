using System.Text.RegularExpressions;

namespace IncidentIQ.Services;

/// <summary>Best-effort removal of secrets/PII from logs before they are stored or sent to an LLM.</summary>
public static partial class Redactor
{
    [GeneratedRegex(@"(?i)\b(password|passwd|pwd|secret|token|authorization|api[_-]?key|access[_-]?key|client[_-]?secret)\b(\s*[:=]\s*)(""[^""]*""|'[^']*'|[^\s,;&]+)")]
    private static partial Regex KeyValue();

    [GeneratedRegex(@"(?i)\bBearer\s+[A-Za-z0-9\-._~+/]+=*")]
    private static partial Regex Bearer();

    [GeneratedRegex(@"\beyJ[A-Za-z0-9_-]{8,}\.[A-Za-z0-9_-]{8,}\.[A-Za-z0-9_-]{8,}\b")]
    private static partial Regex Jwt();

    [GeneratedRegex(@"[A-Za-z0-9._%+\-]+@[A-Za-z0-9.\-]+\.[A-Za-z]{2,}")]
    private static partial Regex Email();

    [GeneratedRegex(@"(?i)(Password|Pwd)=[^;""']+")]
    private static partial Regex ConnectionPassword();

    [GeneratedRegex(@"\biq_[A-Za-z0-9]{8}_[A-Za-z0-9]{20,}")]
    private static partial Regex IncidentIqKey();

    public static string Redact(string input)
    {
        if (string.IsNullOrEmpty(input)) return input;
        var s = KeyValue().Replace(input, "$1$2[REDACTED]");
        s = Bearer().Replace(s, "Bearer [REDACTED]");
        s = Jwt().Replace(s, "[REDACTED_JWT]");
        s = ConnectionPassword().Replace(s, "$1=[REDACTED]");
        s = IncidentIqKey().Replace(s, "[REDACTED_API_KEY]");
        s = Email().Replace(s, "[EMAIL]");
        return s;
    }
}
