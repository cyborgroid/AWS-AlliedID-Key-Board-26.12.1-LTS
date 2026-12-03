using System.Text.Json;
using System.Text.Json.Nodes;

namespace AlliedKeyBoard.Native;

/// <summary>Rust 코어 기능을 C# 객체로 감싼 진입점</summary>
public static class AlliedCore
{
    private static readonly Lazy<KeycodeTable> _keycodes = new(() =>
    {
        var t = Parse<KeycodeTable>(NativeMethods.Take(NativeMethods.Keycodes()));
        t.Index();
        return t;
    });
    private static readonly Dictionary<string, string> _labelCache = [];

    public static KeycodeTable Keycodes => _keycodes.Value;

    private static T Parse<T>(string json) =>
        JsonSerializer.Deserialize<T>(json, Json.Options) ?? throw new InvalidOperationException("코어 응답을 해석할 수 없습니다: " + json);

    public static (string App, string Version, string Channel, int FormatVersion, int Layers) Info()
    {
        var n = JsonNode.Parse(NativeMethods.Take(NativeMethods.Info()))!;
        return ((string)n["app"]!, (string)n["version"]!, (string)n["channel"]!, (int)n["formatVersion"]!, (int)n["layers"]!);
    }

    public static string ActionLabel(string action)
    {
        lock (_labelCache)
        {
            if (_labelCache.TryGetValue(action, out var l)) return l;
            return _labelCache[action] = NativeMethods.Take(NativeMethods.ActionLabel(action));
        }
    }

    public static List<PresetInfo> Presets() => Parse<List<PresetInfo>>(NativeMethods.Take(NativeMethods.Presets()));

    public static LayoutModel Preset(string id) => LayoutModel.FromJson(NativeMethods.Take(NativeMethods.Preset(id)));

    /// <summary>format: json | kle | keymap | qmkjson</summary>
    public static ExportResult Export(LayoutModel layout, string format)
    {
        var n = JsonNode.Parse(NativeMethods.Take(NativeMethods.Export(layout.ToJson(), format)))!;
        return (bool)n["ok"]!
            ? new ExportResult(true, (string)n["text"]!, n["warnings"]!.Deserialize<List<string>>()!, null)
            : new ExportResult(false, "", [], (string?)n["error"]);
    }

    public static ImportResult Import(string text)
    {
        var n = JsonNode.Parse(NativeMethods.Take(NativeMethods.Import(text)))!;
        return (bool)n["ok"]!
            ? new ImportResult(true, n["layout"]!.Deserialize<LayoutModel>(Json.Options), n["warnings"]!.Deserialize<List<string>>()!, null)
            : new ImportResult(false, null, [], (string?)n["error"]);
    }

    /// <summary>누락 값을 채우고 (옵션) 행·열 순으로 매트릭스를 지정. 읽기 순서(행→열) 인덱스도 반환.</summary>
    public static (LayoutModel Layout, List<int> ReadingOrder) Normalize(LayoutModel layout, bool autoMatrix = false)
    {
        var n = JsonNode.Parse(NativeMethods.Take(NativeMethods.Normalize(layout.ToJson(), autoMatrix)))!;
        if (!(bool)n["ok"]!) throw new InvalidOperationException((string?)n["error"]);
        return (n["layout"]!.Deserialize<LayoutModel>(Json.Options)!, n["readingOrder"]!.Deserialize<List<int>>()!);
    }
}

/// <summary>키 테스트 세션 (롤오버·채터링·누름 시간). 통계 계산은 Rust 코어가 담당.</summary>
public sealed class TestSession : IDisposable
{
    private IntPtr _h;

    public TestSession(double chatterMs = 30) => _h = NativeMethods.SessionNew(chatterMs);

    public double ChatterMs { set => NativeMethods.SessionSetChatter(Handle, value); }

    private IntPtr Handle => _h != IntPtr.Zero ? _h : throw new ObjectDisposedException(nameof(TestSession));

    public void Reset() => NativeMethods.SessionReset(Handle);

    public void ReleaseAll() => NativeMethods.SessionReleaseAll(Handle);

    /// <summary>kind: 0 뗌, 1 누름, 2 자동 반복</summary>
    public FeedResult Feed(string code, int kind, ulong tUs) =>
        JsonSerializer.Deserialize<FeedResult>(NativeMethods.Take(NativeMethods.SessionFeed(Handle, code, kind, tUs)), Json.Options)!;

    public SessionSummary Summary(IEnumerable<string> layoutCodes) =>
        JsonSerializer.Deserialize<SessionSummary>(
            NativeMethods.Take(NativeMethods.SessionSummary(Handle, JsonSerializer.Serialize(layoutCodes))), Json.Options)!;

    public void Dispose()
    {
        if (_h != IntPtr.Zero) NativeMethods.SessionFree(_h);
        _h = IntPtr.Zero;
    }
}

/// <summary>Linux evdev 하드웨어 입력 (창 포커스와 무관, 커널 타임스탬프)</summary>
public static class HardwareInput
{
    public static List<InputDevice> Devices() =>
        JsonSerializer.Deserialize<List<InputDevice>>(NativeMethods.Take(NativeMethods.InputDevices()), Json.Options) ?? [];

    /// <summary>paths가 비어 있으면 접근 가능한 모든 키보드. 실패 시 오류 메시지 반환.</summary>
    public static string? Start(IEnumerable<string> paths, bool grab)
    {
        var n = JsonNode.Parse(NativeMethods.Take(NativeMethods.InputStart(JsonSerializer.Serialize(paths), grab)))!;
        return (bool)n["ok"]! ? null : (string?)n["error"] ?? "알 수 없는 오류";
    }

    public static PollResult Poll() =>
        JsonSerializer.Deserialize<PollResult>(NativeMethods.Take(NativeMethods.InputPoll()), Json.Options) ?? new();

    public static void Stop() => NativeMethods.InputStop();
}
