using System.Text.Json;
using System.Text.Json.Nodes;

namespace AlliedKeyBoard.Cloud;

/// <summary>
/// AWS 연결 설정. ~/.config/aws-allied-key-board/settings.json 에 저장.
/// 자격 증명은 저장하지 않고 ~/.aws 의 프로필(또는 기본 자격 증명 체인)을 사용.
/// </summary>
public sealed class AwsSettings
{
    public const string StackName = "AWSAlliedKeyBoard";

    public string Profile { get; set; } = "";
    public string Region { get; set; } = "";
    public string BucketName { get; set; } = "";
    public string TableName { get; set; } = "";
    public string MetricsNamespace { get; set; } = "AWSAlliedKeyBoard";
    public string StationId { get; set; } = Environment.MachineName;

    public static string ConfigDir =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "aws-allied-key-board");

    public static string SettingsPath => Path.Combine(ConfigDir, "settings.json");

    private static readonly JsonSerializerOptions Opts = new() { WriteIndented = true };

    public bool IsConfigured => BucketName.Length > 0 && TableName.Length > 0;

    public static AwsSettings Load()
    {
        try
        {
            if (File.Exists(SettingsPath))
                return JsonSerializer.Deserialize<AwsSettings>(File.ReadAllText(SettingsPath)) ?? new();
        }
        catch { /* 손상된 설정은 기본값으로 */ }
        var s = new AwsSettings();
        // 기본(default) 프로필 없이 프로필이 하나뿐이면 그것을 사용
        var profiles = CloudService.Profiles();
        if (profiles is [var only] && only != "default") s.Profile = only;
        var outputs = FindCdkOutputs();
        if (outputs != null) s.ApplyCdkOutputs(outputs);
        return s;
    }

    public void Save()
    {
        Directory.CreateDirectory(ConfigDir);
        File.WriteAllText(SettingsPath, JsonSerializer.Serialize(this, Opts));
    }

    /// <summary>scripts/deploy-infra.sh 가 만드는 infra/cdk-outputs.json 위치 탐색</summary>
    public static string? FindCdkOutputs()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
        {
            var p = Path.Combine(dir.FullName, "infra", "cdk-outputs.json");
            if (File.Exists(p)) return p;
        }
        return null;
    }

    /// <summary>CDK 배포 출력값(버킷·테이블·리전)을 설정에 반영. 반영한 항목 수 반환.</summary>
    public int ApplyCdkOutputs(string path)
    {
        var root = JsonNode.Parse(File.ReadAllText(path)) as JsonObject;
        var stack = root?[StackName] as JsonObject ?? root?.Select(kv => kv.Value).OfType<JsonObject>().FirstOrDefault();
        if (stack == null) return 0;
        var n = 0;
        string? Get(string key) => stack[key]?.GetValue<string>();
        if (Get("LayoutsBucketName") is { } b) { BucketName = b; n++; }
        if (Get("TestResultsTableName") is { } t) { TableName = t; n++; }
        if (Get("Region") is { } r) { Region = r; n++; }
        if (Get("MetricsNamespace") is { } m) { MetricsNamespace = m; n++; }
        return n;
    }
}
