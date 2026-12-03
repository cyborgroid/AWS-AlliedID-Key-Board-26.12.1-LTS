using System.Globalization;
using System.Text;

namespace AlliedKeyBoard.App;

/// <summary>키보드 검사 결과 한 건</summary>
public sealed class TestRecord
{
    public string KeyboardId { get; set; } = "";
    public DateTime TestedAt { get; set; } = DateTime.Now;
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
}

/// <summary>검사 결과를 로컬 CSV(엑셀·스프레드시트에서 바로 열림)에 한 줄씩 추가</summary>
public static class TestResultLog
{
    public static string FilePath => Path.Combine(AppServices.DataDir, "test-results.csv");

    private static readonly string[] Header =
    [
        "검사 시각", "키보드 ID", "결과", "레이아웃", "입력 소스", "입력 키", "전체 키", "미입력 키",
        "최대 롤오버", "총 입력", "채터링", "채터링 키", "평균 누름(ms)", "앱 버전",
    ];

    private static string Csv(string s) =>
        s.IndexOfAny([',', '"', '\n', '\r']) >= 0 ? "\"" + s.Replace("\"", "\"\"") + "\"" : s;

    /// <summary>파일 경로 반환. 처음 만들 때는 엑셀 한글 표시를 위해 UTF-8 BOM과 머리글을 씀.</summary>
    public static string Append(TestRecord r)
    {
        Directory.CreateDirectory(AppServices.DataDir);
        var isNew = !File.Exists(FilePath);
        var row = new[]
        {
            r.TestedAt.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture), r.KeyboardId.Trim(),
            r.Pass ? "PASS" : "FAIL", r.LayoutName, r.InputSource,
            r.TestedKeys.ToString(CultureInfo.InvariantCulture), r.TotalKeys.ToString(CultureInfo.InvariantCulture),
            string.Join(" ", r.UntestedKeys), r.MaxRollover.ToString(CultureInfo.InvariantCulture),
            r.TotalPresses.ToString(CultureInfo.InvariantCulture), r.ChatterCount.ToString(CultureInfo.InvariantCulture),
            string.Join(" ", r.ChatterKeys), r.AvgHoldMs?.ToString("0.0", CultureInfo.InvariantCulture) ?? "",
            AppServices.VersionText,
        };
        var sb = new StringBuilder();
        if (isNew) sb.AppendLine(string.Join(",", Header.Select(Csv)));
        sb.AppendLine(string.Join(",", row.Select(Csv)));
        File.AppendAllText(FilePath, sb.ToString(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: isNew));
        return FilePath;
    }
}
