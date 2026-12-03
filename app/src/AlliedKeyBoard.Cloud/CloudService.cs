using System.Globalization;
using System.Text;
using Amazon;
using Amazon.CloudWatch;
using Amazon.CloudWatch.Model;
using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.Model;
using Amazon.Runtime;
using Amazon.Runtime.CredentialManagement;
using Amazon.S3;
using Amazon.S3.Model;
using Amazon.SecurityToken;
using Amazon.SecurityToken.Model;

namespace AlliedKeyBoard.Cloud;

public sealed record S3LayoutItem(string Key, string Name, long Size, DateTime? LastModified);

/// <summary>DynamoDB에 저장하는 키보드 검사 결과 한 건</summary>
public sealed class TestRecord
{
    public string KeyboardId { get; set; } = "";
    public DateTime TestedAt { get; set; } = DateTime.UtcNow;
    public string StationId { get; set; } = "";
    public string LayoutName { get; set; } = "";
    public string InputSource { get; set; } = "";
    public int TotalKeys { get; set; }
    public int TestedKeys { get; set; }
    public List<string> UntestedKeys { get; set; } = [];
    public int MaxRollover { get; set; }
    public long TotalPresses { get; set; }
    public long ChatterCount { get; set; }
    public List<string> ChatterKeys { get; set; } = [];
    public double? AvgHoldMs { get; set; }
    public bool Pass { get; set; }
    public string AppVersion { get; set; } = "";
}

/// <summary>S3(레이아웃), DynamoDB(검사 결과), CloudWatch(지표) 연동</summary>
public sealed class CloudService : IDisposable
{
    public const string LayoutPrefix = "layouts/";
    private readonly AwsSettings _s;
    private readonly AWSCredentials? _creds;
    private readonly RegionEndpoint? _region;
    private AmazonS3Client? _s3;
    private AmazonDynamoDBClient? _ddb;
    private AmazonCloudWatchClient? _cw;

    public CloudService(AwsSettings settings)
    {
        _s = settings;
        var chain = new CredentialProfileStoreChain();
        if (!string.IsNullOrWhiteSpace(settings.Profile))
        {
            if (!chain.TryGetAWSCredentials(settings.Profile, out _creds))
                throw new InvalidOperationException($"AWS 프로필 '{settings.Profile}'을(를) 찾을 수 없습니다 (~/.aws/credentials, ~/.aws/config 확인).");
            if (string.IsNullOrWhiteSpace(settings.Region) && chain.TryGetProfile(settings.Profile, out var p) && p.Region != null)
                _region = p.Region;
        }
        if (!string.IsNullOrWhiteSpace(settings.Region)) _region = RegionEndpoint.GetBySystemName(settings.Region.Trim());
    }

    public static List<string> Profiles()
    {
        try { return new CredentialProfileStoreChain().ListProfiles().Select(p => p.Name).Distinct().Order().ToList(); }
        catch { return []; }
    }

    private T Make<T>(Func<AWSCredentials?, RegionEndpoint?, T> f) => f(_creds, _region);

    private AmazonS3Client S3 => _s3 ??= Make((c, r) =>
        c != null ? (r != null ? new AmazonS3Client(c, r) : new AmazonS3Client(c)) : (r != null ? new AmazonS3Client(r) : new AmazonS3Client()));

    private AmazonDynamoDBClient Ddb => _ddb ??= Make((c, r) =>
        c != null ? (r != null ? new AmazonDynamoDBClient(c, r) : new AmazonDynamoDBClient(c)) : (r != null ? new AmazonDynamoDBClient(r) : new AmazonDynamoDBClient()));

    private AmazonCloudWatchClient Cw => _cw ??= Make((c, r) =>
        c != null ? (r != null ? new AmazonCloudWatchClient(c, r) : new AmazonCloudWatchClient(c)) : (r != null ? new AmazonCloudWatchClient(r) : new AmazonCloudWatchClient()));

    private void RequireBucket()
    {
        if (string.IsNullOrWhiteSpace(_s.BucketName)) throw new InvalidOperationException("S3 버킷 이름이 설정되지 않았습니다.");
    }

    private void RequireTable()
    {
        if (string.IsNullOrWhiteSpace(_s.TableName)) throw new InvalidOperationException("DynamoDB 테이블 이름이 설정되지 않았습니다.");
    }

    /* ---------------- 연결 확인 ---------------- */

    public async Task<string> WhoAmIAsync(CancellationToken ct = default)
    {
        using var sts = Make((c, r) =>
            c != null ? (r != null ? new AmazonSecurityTokenServiceClient(c, r) : new AmazonSecurityTokenServiceClient(c))
                      : (r != null ? new AmazonSecurityTokenServiceClient(r) : new AmazonSecurityTokenServiceClient()));
        var id = await sts.GetCallerIdentityAsync(new GetCallerIdentityRequest(), ct);
        return $"계정 {id.Account} · {id.Arn} · 리전 {sts.Config.RegionEndpoint?.SystemName ?? "(기본값)"}";
    }

    /* ---------------- S3 레이아웃 ---------------- */

    public static string LayoutKey(string name)
    {
        var sb = new StringBuilder();
        foreach (var ch in name.Trim())
            sb.Append(char.IsLetterOrDigit(ch) || ch is '-' or '_' or '.' ? ch : '_');
        var slug = sb.ToString().Trim('_');
        return LayoutPrefix + (slug.Length > 0 ? slug : "layout") + ".json";
    }

    public async Task<string> UploadLayoutAsync(string name, string json, string appVersion, CancellationToken ct = default)
    {
        RequireBucket();
        var key = LayoutKey(name);
        var req = new PutObjectRequest
        {
            BucketName = _s.BucketName, Key = key, ContentBody = json, ContentType = "application/json; charset=utf-8",
        };
        req.Metadata.Add("layout-name", Uri.EscapeDataString(name));
        req.Metadata.Add("app-version", appVersion);
        req.Metadata.Add("station", Uri.EscapeDataString(_s.StationId));
        await S3.PutObjectAsync(req, ct);
        return key;
    }

    public async Task<List<S3LayoutItem>> ListLayoutsAsync(CancellationToken ct = default)
    {
        RequireBucket();
        var items = new List<S3LayoutItem>();
        string? token = null;
        do
        {
            var resp = await S3.ListObjectsV2Async(new ListObjectsV2Request
            {
                BucketName = _s.BucketName, Prefix = LayoutPrefix, ContinuationToken = token,
            }, ct);
            foreach (var o in resp.S3Objects ?? [])
            {
                if (!o.Key.EndsWith(".json", StringComparison.OrdinalIgnoreCase)) continue;
                items.Add(new S3LayoutItem(o.Key, Path.GetFileNameWithoutExtension(o.Key), o.Size ?? 0, o.LastModified));
            }
            token = resp.IsTruncated == true ? resp.NextContinuationToken : null;
        } while (token != null);
        return items.OrderByDescending(i => i.LastModified).ToList();
    }

    public async Task<string> DownloadLayoutAsync(string key, CancellationToken ct = default)
    {
        RequireBucket();
        using var resp = await S3.GetObjectAsync(new GetObjectRequest { BucketName = _s.BucketName, Key = key }, ct);
        using var reader = new StreamReader(resp.ResponseStream, Encoding.UTF8);
        return await reader.ReadToEndAsync(ct);
    }

    /* ---------------- 검사 결과: DynamoDB + CloudWatch ---------------- */

    private static AttributeValue S(string v) => new() { S = v };
    private static AttributeValue N(double v) => new() { N = v.ToString("0.###", CultureInfo.InvariantCulture) };

    public async Task SaveTestResultAsync(TestRecord r, CancellationToken ct = default)
    {
        RequireTable();
        if (string.IsNullOrWhiteSpace(r.KeyboardId)) throw new InvalidOperationException("키보드 ID를 입력하세요.");
        var item = new Dictionary<string, AttributeValue>
        {
            ["KeyboardId"] = S(r.KeyboardId.Trim()),
            ["TestedAt"] = S(r.TestedAt.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture)),
            ["StationId"] = S(string.IsNullOrWhiteSpace(r.StationId) ? "unknown" : r.StationId),
            ["LayoutName"] = S(r.LayoutName),
            ["InputSource"] = S(r.InputSource),
            ["TotalKeys"] = N(r.TotalKeys),
            ["TestedKeys"] = N(r.TestedKeys),
            ["MaxRollover"] = N(r.MaxRollover),
            ["TotalPresses"] = N(r.TotalPresses),
            ["ChatterCount"] = N(r.ChatterCount),
            ["Result"] = S(r.Pass ? "PASS" : "FAIL"),
            ["AppVersion"] = S(r.AppVersion),
        };
        if (r.AvgHoldMs is { } h) item["AvgHoldMs"] = N(h);
        // 빈 문자열 집합(SS)은 허용되지 않으므로 값이 있을 때만 저장
        if (r.UntestedKeys.Count > 0) item["UntestedKeys"] = new AttributeValue { SS = r.UntestedKeys.Distinct().ToList() };
        if (r.ChatterKeys.Count > 0) item["ChatterKeys"] = new AttributeValue { SS = r.ChatterKeys.Distinct().ToList() };

        await Ddb.PutItemAsync(new PutItemRequest { TableName = _s.TableName, Item = item }, ct);

        var dims = new List<Dimension> { new() { Name = "StationId", Value = item["StationId"].S } };
        var now = DateTime.UtcNow;
        MetricDatum M(string name, double v, StandardUnit unit) =>
            new() { MetricName = name, Value = v, Unit = unit, Dimensions = dims, Timestamp = now };
        await Cw.PutMetricDataAsync(new PutMetricDataRequest
        {
            Namespace = _s.MetricsNamespace,
            MetricData =
            [
                M("TestsRun", 1, StandardUnit.Count),
                M("TestsFailed", r.Pass ? 0 : 1, StandardUnit.Count),
                M("ChatterCount", r.ChatterCount, StandardUnit.Count),
                M("UntestedKeys", r.TotalKeys - r.TestedKeys, StandardUnit.Count),
                M("MaxRollover", r.MaxRollover, StandardUnit.Count),
            ],
        }, ct);
    }

    public async Task<List<Dictionary<string, string>>> QueryResultsAsync(string keyboardId, int limit = 25, CancellationToken ct = default)
    {
        RequireTable();
        var resp = await Ddb.QueryAsync(new QueryRequest
        {
            TableName = _s.TableName,
            KeyConditionExpression = "KeyboardId = :id",
            ExpressionAttributeValues = new() { [":id"] = S(keyboardId.Trim()) },
            ScanIndexForward = false,
            Limit = limit,
        }, ct);
        return (resp.Items ?? []).Select(it => it.ToDictionary(
            kv => kv.Key,
            kv => kv.Value.S ?? kv.Value.N ?? (kv.Value.SS is { Count: > 0 } ss ? string.Join(", ", ss) : ""))).ToList();
    }

    public void Dispose()
    {
        _s3?.Dispose();
        _ddb?.Dispose();
        _cw?.Dispose();
    }
}
