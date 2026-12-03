using System.Text.Json;
using System.Text.Json.Serialization;

namespace AlliedKeyBoard.Native;

/// <summary>키 하나 (단위 u). Rust 코어·웹 버전과 같은 LTS 형식 v1 필드 이름을 사용.</summary>
public sealed class KeyModel
{
    public string Id { get; set; } = "";
    public string Label { get; set; } = "";
    public string Code { get; set; } = "";
    public double X { get; set; }
    public double Y { get; set; }
    public double W { get; set; } = 1;
    public double H { get; set; } = 1;
    public string? Color { get; set; }
    public int?[]? Matrix { get; set; }
    public List<string> Actions { get; set; } = [];

    public static string NewId() => "k" + Guid.NewGuid().ToString("N")[..10];

    public KeyModel Clone() => new()
    {
        Id = Id, Label = Label, Code = Code, X = X, Y = Y, W = W, H = H, Color = Color,
        Matrix = Matrix is null ? null : (int?[])Matrix.Clone(), Actions = [.. Actions],
    };
}

public sealed class LayoutModel
{
    public string Name { get; set; } = "";
    public List<KeyModel> Keys { get; set; } = [];

    public string ToJson() => JsonSerializer.Serialize(this, Json.Options);
    public static LayoutModel FromJson(string json) => JsonSerializer.Deserialize<LayoutModel>(json, Json.Options) ?? new();
    public LayoutModel Clone() => FromJson(ToJson());

    /// <summary>테스터 진행률 계산용 고유 code 목록</summary>
    public List<string> Codes() => Keys.Select(k => k.Code).Where(c => c.Length > 0).Distinct().ToList();
}

public sealed record PresetInfo(string Id, string Name);

public sealed record CodeInfo(string Code, string Kc, string Label);

public sealed record PaletteCategory(string Name, List<string> Items);

public sealed class KeycodeTable
{
    public List<CodeInfo> Codes { get; set; } = [];
    public List<PaletteCategory> Palette { get; set; } = [];
    public Dictionary<string, string> ActionDesc { get; set; } = [];

    [JsonIgnore] public Dictionary<string, CodeInfo> ByCode { get; private set; } = [];

    internal void Index() => ByCode = Codes.ToDictionary(c => c.Code);
}

public sealed record ExportResult(bool Ok, string Text, List<string> Warnings, string? Error);

public sealed record ImportResult(bool Ok, LayoutModel? Layout, List<string> Warnings, string? Error);

public sealed class FeedResult
{
    public bool NewPress { get; set; }
    public bool Chatter { get; set; }
    public ulong? HoldUs { get; set; }
    public uint Repeats { get; set; }
}

public sealed class KeyStat
{
    public uint Presses { get; set; }
    public uint Chatter { get; set; }
    public ulong? MinHoldUs { get; set; }
    public ulong? MaxHoldUs { get; set; }
}

public sealed class SessionSummary
{
    public int LayoutTotal { get; set; }
    public int LayoutTested { get; set; }
    public List<string> Untested { get; set; } = [];
    public List<string> Extra { get; set; } = [];
    public List<string> Pressed { get; set; } = [];
    public List<string> Tested { get; set; } = [];
    public int MaxRollover { get; set; }
    public ulong TotalPresses { get; set; }
    public ulong ChatterCount { get; set; }
    public List<string> ChatterKeys { get; set; } = [];
    public double? LastHoldMs { get; set; }
    public double? AvgHoldMs { get; set; }
    public bool Pass { get; set; }
    public Dictionary<string, KeyStat> PerKey { get; set; } = [];
}

public sealed record InputDevice(string Path, string Name, bool Keyboard, bool Accessible, string? Error);

public sealed record RawKeyEvent(string Device, int LinuxCode, string Code, int Value, ulong TUs);

public sealed class PollResult
{
    public bool Running { get; set; }
    public List<RawKeyEvent> Events { get; set; } = [];
    public List<string> Messages { get; set; } = [];
}

public static class Json
{
    public static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        PropertyNameCaseInsensitive = true,
    };
}
