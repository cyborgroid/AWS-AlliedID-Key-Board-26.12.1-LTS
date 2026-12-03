using AlliedKeyBoard.Cloud;
using AlliedKeyBoard.Native;
using Avalonia.Controls;

namespace AlliedKeyBoard.App.Views;

/// <summary>AWS 연동 화면: 연결 설정, S3 레이아웃 동기화, DynamoDB 검사 결과 조회</summary>
public partial class CloudView : UserControl
{
    private List<S3LayoutItem> _s3Items = [];
    private bool _loadedOnce;

    public CloudView()
    {
        InitializeComponent();
        ProfileBox.ItemsSource = CloudService.Profiles();
        Fill(AppServices.Settings);

        SaveBtn.Click += (_, _) => { AppServices.UpdateSettings(Read()); Status("설정을 저장했습니다: " + AwsSettings.SettingsPath); };
        CheckBtn.Click += async (_, _) => await Run("연결 확인 중…", async () =>
        {
            AppServices.UpdateSettings(Read());
            IdentityText.Text = await AppServices.Cloud.WhoAmIAsync();
            return "연결 성공";
        });
        OutputsBtn.Click += (_, _) =>
        {
            var path = AwsSettings.FindCdkOutputs();
            if (path == null) { Status("infra/cdk-outputs.json 이 없습니다. scripts/deploy-infra.sh 로 먼저 배포하세요.", true); return; }
            var s = Read();
            var n = s.ApplyCdkOutputs(path);
            Fill(s);
            AppServices.UpdateSettings(s);
            Status($"CDK 배포 결과에서 {n}개 항목을 불러와 저장했습니다.");
        };
        RefreshS3Btn.Click += async (_, _) => await RefreshS3Async();
        UploadBtn.Click += async (_, _) => await Run("업로드 중…", async () =>
        {
            var layout = AppServices.EditorLayout?.Invoke() ?? throw new InvalidOperationException("에디터 레이아웃이 없습니다.");
            var key = await AppServices.Cloud.UploadLayoutAsync(layout.Name, AlliedCore.Export(layout, "json").Text, AppServices.VersionText);
            await RefreshS3Async();
            return $"업로드 완료: s3://{AppServices.Settings.BucketName}/{key}";
        });
        OpenS3Btn.Click += async (_, _) => await OpenSelectedAsync();
        S3List.DoubleTapped += async (_, _) => await OpenSelectedAsync();
        QueryBtn.Click += async (_, _) => await QueryAsync();
    }

    public async void OnShown()
    {
        if (_loadedOnce || !AppServices.Settings.IsConfigured) return;
        _loadedOnce = true;
        await RefreshS3Async();
    }

    private void Fill(AwsSettings s)
    {
        ProfileBox.Text = s.Profile;
        RegionBox.Text = s.Region;
        BucketBox.Text = s.BucketName;
        TableBox.Text = s.TableName;
        NamespaceBox.Text = s.MetricsNamespace;
        StationBox.Text = s.StationId;
    }

    private AwsSettings Read() => new()
    {
        Profile = (ProfileBox.Text ?? "").Trim(),
        Region = (RegionBox.Text ?? "").Trim(),
        BucketName = (BucketBox.Text ?? "").Trim(),
        TableName = (TableBox.Text ?? "").Trim(),
        MetricsNamespace = string.IsNullOrWhiteSpace(NamespaceBox.Text) ? "AWSAlliedKeyBoard" : NamespaceBox.Text.Trim(),
        StationId = string.IsNullOrWhiteSpace(StationBox.Text) ? Environment.MachineName : StationBox.Text.Trim(),
    };

    private void Status(string msg, bool bad = false)
    {
        StatusText.Text = msg;
        StatusText.Foreground = (Avalonia.Media.IBrush)this.FindResource(bad ? "BadBrush" : "MutedBrush")!;
    }

    private async Task Run(string busy, Func<Task<string>> work)
    {
        Status(busy);
        IsEnabled = false;
        try { Status(await work()); }
        catch (Exception ex) { Status("실패: " + ex.Message, true); }
        finally { IsEnabled = true; }
    }

    private Task RefreshS3Async() => Run("S3 목록을 불러오는 중…", async () =>
    {
        _s3Items = await AppServices.Cloud.ListLayoutsAsync();
        S3List.ItemsSource = _s3Items.Select(i =>
            $"{i.Name,-32} {i.Size / 1024.0,7:0.0} KB   {i.LastModified?.ToLocalTime():yyyy-MM-dd HH:mm}").ToList();
        return $"S3 레이아웃 {_s3Items.Count}개 (s3://{AppServices.Settings.BucketName}/{CloudService.LayoutPrefix})";
    });

    private Task OpenSelectedAsync() => Run("내려받는 중…", async () =>
    {
        if (S3List.SelectedIndex < 0 || S3List.SelectedIndex >= _s3Items.Count) return "목록에서 레이아웃을 선택하세요.";
        var item = _s3Items[S3List.SelectedIndex];
        var r = AlliedCore.Import(await AppServices.Cloud.DownloadLayoutAsync(item.Key));
        if (!r.Ok || r.Layout == null) throw new InvalidOperationException(r.Error);
        AppServices.OpenInEditor?.Invoke(r.Layout, "S3");
        return $"{item.Key} 를 에디터로 열었습니다.";
    });

    private Task QueryAsync() => Run("조회 중…", async () =>
    {
        var id = (QueryIdBox.Text ?? "").Trim();
        if (id.Length == 0) return "키보드 ID를 입력하세요.";
        var rows = await AppServices.Cloud.QueryResultsAsync(id);
        ResultsList.ItemsSource = rows.Select(r =>
            $"{r.GetValueOrDefault("TestedAt"),-25} {r.GetValueOrDefault("Result"),-5} " +
            $"{r.GetValueOrDefault("TestedKeys")}/{r.GetValueOrDefault("TotalKeys")}키  롤오버 {r.GetValueOrDefault("MaxRollover")}  " +
            $"채터링 {r.GetValueOrDefault("ChatterCount")}  {r.GetValueOrDefault("StationId")}  {r.GetValueOrDefault("LayoutName")}" +
            (r.TryGetValue("UntestedKeys", out var u) && u.Length > 0 ? $"  미입력: {u}" : "")).ToList();
        return $"{id}: 검사 기록 {rows.Count}건";
    });
}
