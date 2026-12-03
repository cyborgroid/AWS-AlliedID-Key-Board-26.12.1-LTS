using System.Collections.ObjectModel;
using AlliedKeyBoard.App.Controls;
using AlliedKeyBoard.Cloud;
using AlliedKeyBoard.Native;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;

namespace AlliedKeyBoard.App.Views;

/// <summary>키 입력 테스터: 창 입력(Avalonia) 또는 하드웨어 직접 입력(Rust evdev) → Rust 세션 통계</summary>
public partial class TesterView : UserControl
{
    private const string EditorLayoutId = "editor";
    private const int MaxLog = 300;

    private readonly TestSession _session = new(30);
    private readonly ObservableCollection<string> _log = [];
    private readonly HashSet<string> _winPressed = [];
    private readonly DispatcherTimer _poll;
    private List<PresetInfo> _presets = [];
    private LayoutModel _layout = new();
    private List<string> _codes = [];
    private HashSet<string> _pressed = [];
    private HashSet<string> _tested = [];
    private SessionSummary? _summary;
    private bool _active;
    private bool _hwRunning;
    private ulong _t0;
    private TopLevel? _top;

    private bool HardwareMode => SourceBox.SelectedIndex == 1;

    public TesterView()
    {
        InitializeComponent();
        LogList.ItemsSource = _log;
        Board.Painter = k => new KeyPaint { Label = k.Label, Pressed = _pressed.Contains(k.Code), Tested = _tested.Contains(k.Code) };

        _presets = AlliedCore.Presets().Where(p => p.Id != "blank").ToList();
        foreach (var p in _presets) LayoutBox.Items.Add(p.Name);
        LayoutBox.Items.Add("에디터에서 만든 레이아웃");
        LayoutBox.SelectedIndex = 0;
        LayoutBox.SelectionChanged += (_, _) => LoadLayout();

        ResetBtn.Click += (_, _) => ResetSession();
        ClearLogBtn.Click += (_, _) => _log.Clear();
        ChatterBox.ValueChanged += (_, e) => _session.ChatterMs = (double)(e.NewValue ?? 30);
        SourceBox.SelectionChanged += (_, _) => OnSourceChanged();
        HwBtn.Click += async (_, _) => await ToggleHardwareAsync();
        SaveResultBtn.Click += async (_, _) => await SaveResultAsync();

        _poll = new DispatcherTimer(TimeSpan.FromMilliseconds(8), DispatcherPriority.Input, (_, _) => PollHardware());
        _t0 = AppServices.NowUs();
        LoadLayout();
        UpdateSourceHint();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _top = TopLevel.GetTopLevel(this);
        if (_top == null) return;
        _top.AddHandler(KeyDownEvent, OnWindowKeyDown, RoutingStrategies.Tunnel, handledEventsToo: true);
        _top.AddHandler(KeyUpEvent, OnWindowKeyUp, RoutingStrategies.Tunnel, handledEventsToo: true);
        if (_top is Window w) w.Deactivated += (_, _) => { _winPressed.Clear(); if (!HardwareMode) { _session.ReleaseAll(); UpdateSummary(); } };
    }

    public void SetActive(bool active)
    {
        _active = active;
        if (active && LayoutBox.SelectedIndex == _presets.Count) LoadLayout(); // 에디터 변경 반영
    }

    /// <summary>에디터의 "테스터에서 눌러보기"</summary>
    public void UseEditorLayout()
    {
        LayoutBox.SelectedIndex = _presets.Count;
        LoadLayout();
    }

    private void LoadLayout()
    {
        var i = LayoutBox.SelectedIndex;
        _layout = i >= 0 && i < _presets.Count
            ? AlliedCore.Preset(_presets[i].Id)
            : AppServices.EditorLayout?.Invoke() ?? new LayoutModel();
        _codes = _layout.Codes();
        Board.Keys = _layout.Keys;
        Board.Refresh(layoutChanged: true);
        UpdateSummary();
    }

    private void ResetSession()
    {
        _session.Reset();
        _winPressed.Clear();
        _log.Clear();
        _t0 = AppServices.NowUs();
        BigKey.Text = "키를 눌러 보세요";
        DetailText.Text = "";
        ResultStatus.Text = "";
        UpdateSummary();
    }

    /* ---------------- 창 입력 ---------------- */

    private void OnWindowKeyDown(object? sender, KeyEventArgs e)
    {
        if (!_active || AppServices.IsTyping(_top)) return;
        e.Handled = true; // Tab 포커스 이동, 단축키 등 기본 동작 차단
        if (HardwareMode) return; // 하드웨어 모드에서는 evdev 이벤트만 사용 (중복 방지)
        var code = AppServices.ToCode(e.PhysicalKey, e.Key);
        var kind = _winPressed.Add(code) ? 1 : 2;
        Process(code, kind, AppServices.NowUs(), WindowDetail(e, code));
    }

    private void OnWindowKeyUp(object? sender, KeyEventArgs e)
    {
        if (!_active || AppServices.IsTyping(_top)) return;
        e.Handled = true;
        if (HardwareMode) return;
        var code = AppServices.ToCode(e.PhysicalKey, e.Key);
        _winPressed.Remove(code);
        Process(code, 0, AppServices.NowUs(), WindowDetail(e, code));
    }

    private static string WindowDetail(KeyEventArgs e, string code) =>
        $"Key       {e.Key}\nPhysical  {e.PhysicalKey}\n수정자    {(e.KeyModifiers == KeyModifiers.None ? "-" : e.KeyModifiers.ToString())}\n소스      창 입력 (Avalonia)";

    /* ---------------- 하드웨어 입력 (evdev) ---------------- */

    private void OnSourceChanged()
    {
        if (_hwRunning) StopHardware();
        DeviceBox.IsVisible = GrabBox.IsVisible = HwBtn.IsVisible = HardwareMode;
        if (HardwareMode) RefreshDevices();
        ResetSession(); // 입력원마다 시간 기준이 다르므로 세션을 새로 시작
        UpdateSourceHint();
    }

    private List<InputDevice> _devices = [];

    private void RefreshDevices()
    {
        _devices = HardwareInput.Devices().Where(d => d.Keyboard).ToList();
        DeviceBox.Items.Clear();
        var ok = _devices.Count(d => d.Accessible);
        DeviceBox.Items.Add($"모든 키보드 (접근 가능 {ok}/{_devices.Count})");
        foreach (var d in _devices)
            DeviceBox.Items.Add($"{Path.GetFileName(d.Path)} · {d.Name}{(d.Accessible ? "" : "  (권한 없음)")}");
        DeviceBox.SelectedIndex = 0;
    }

    private async Task ToggleHardwareAsync()
    {
        if (_hwRunning) { StopHardware(); return; }
        var paths = DeviceBox.SelectedIndex > 0 ? [_devices[DeviceBox.SelectedIndex - 1].Path] : new List<string>();
        var error = HardwareInput.Start(paths, GrabBox.IsChecked == true);
        if (error != null)
        {
            if (_top is Window w)
                await Dialogs.MessageAsync(w, "하드웨어 입력을 시작할 수 없습니다",
                    error + "\n\n키보드 장치(/dev/input/event*)를 읽으려면 권한이 필요합니다. 터미널에서 한 번 실행하세요:\n\n" +
                    "    sudo scripts/setup-input-permission.sh\n\n그다음 로그아웃 후 다시 로그인하면 적용됩니다.");
            return;
        }
        ResetSession();
        _hwRunning = true;
        _poll.Start();
        HwBtn.Content = "하드웨어 입력 중지";
        HwBtn.Classes.Remove("primary");
        HwBtn.Classes.Add("warn");
        AppServices.Toast?.Invoke(GrabBox.IsChecked == true
            ? "하드웨어 입력 시작 (grab): 키가 OS로 전달되지 않습니다. Esc를 2초 누르면 해제됩니다."
            : "하드웨어 입력 시작: 창 포커스와 관계없이 키보드를 직접 읽습니다.", false);
        UpdateSourceHint();
    }

    private void StopHardware()
    {
        HardwareInput.Stop();
        _poll.Stop();
        _hwRunning = false;
        HwBtn.Content = "하드웨어 입력 시작";
        HwBtn.Classes.Remove("warn");
        HwBtn.Classes.Add("primary");
        UpdateSourceHint();
    }

    private void PollHardware()
    {
        var r = HardwareInput.Poll();
        foreach (var ev in r.Events)
            Process(ev.Code, ev.Value, ev.TUs,
                $"Linux     KEY {ev.LinuxCode} (value {ev.Value})\n장치      {ev.Device}\n소스      하드웨어 직접 (Rust evdev, 커널 타임스탬프)", updateNow: false);
        if (r.Events.Count > 0) UpdateSummary();
        foreach (var m in r.Messages) AppServices.Toast?.Invoke(m, false);
        if (!r.Running) StopHardware();
    }

    private void UpdateSourceHint() => SourceHint.Text = HardwareMode
        ? (_hwRunning ? "· 하드웨어 직접 입력 중" : "· 하드웨어 입력 대기")
        : "· 창 입력: 이 창이 활성일 때만 감지";

    /* ---------------- 공통 처리 ---------------- */

    private void Process(string code, int kind, ulong tUs, string detail, bool updateNow = true)
    {
        var r = _session.Feed(code, kind, tUs);
        if (r.Chatter)
            foreach (var k in _layout.Keys.Where(k => k.Code == code)) Board.Flash(k.Id);

        var kc = AlliedCore.Keycodes.ByCode.TryGetValue(code, out var ci) ? ci.Kc : "-";
        BigKey.Text = ci?.Label.Replace('\n', ' ').Trim() is { Length: > 0 } l ? l : code;
        DetailText.Text = $"이벤트    {(kind switch { 1 => "누름", 0 => "뗌", _ => "자동 반복" })}\ncode      {code}\nQMK       {kc}\n{detail}";

        if (kind != 2)
        {
            var t = (tUs >= _t0 ? tUs - _t0 : 0) / 1_000_000.0;
            var tail = kind == 0 && r.HoldUs is { } h ? $"{h / 1000.0,8:0.0} ms" + (r.Repeats > 0 ? $" (반복 {r.Repeats})" : "") : "";
            if (r.Chatter) tail += "  ⚠ 채터링";
            _log.Insert(0, $"{t,9:0.000}  {(kind == 1 ? "↓ 누름" : "↑ 뗌  ")} {code,-18} {kc,-9} {tail}");
            while (_log.Count > MaxLog) _log.RemoveAt(_log.Count - 1);
        }
        if (updateNow) UpdateSummary();
    }

    private void UpdateSummary()
    {
        var s = _summary = _session.Summary(_codes);
        _pressed = [.. s.Pressed];
        _tested = [.. s.Tested];
        ProgressText.Text = $"{s.LayoutTested} / {s.LayoutTotal}";
        ProgressBar.Maximum = Math.Max(1, s.LayoutTotal);
        ProgressBar.Value = s.LayoutTested;
        ProgressCard.Classes.Set("ok", s.LayoutTotal > 0 && s.LayoutTested == s.LayoutTotal);
        NowText.Text = s.Pressed.Count.ToString();
        MaxText.Text = s.MaxRollover.ToString();
        TotalText.Text = s.TotalPresses.ToString();
        HoldText.Text = s.LastHoldMs is { } h ? $"{h:0.0} ms" : "-";
        ChatterText.Text = s.ChatterCount.ToString();
        ChatterCard.Classes.Set("alert", s.ChatterCount > 0);
        UnknownText.Text = s.Extra.Count > 0 ? string.Join("  ", s.Extra) : "없음";
        Board.Refresh();
    }

    /* ---------------- AWS 기록 ---------------- */

    private async Task SaveResultAsync()
    {
        var s = _summary ?? _session.Summary(_codes);
        var rec = new TestRecord
        {
            KeyboardId = KeyboardIdBox.Text ?? "",
            StationId = AppServices.Settings.StationId,
            LayoutName = _layout.Name,
            InputSource = HardwareMode ? "evdev" : "window",
            TotalKeys = s.LayoutTotal,
            TestedKeys = s.LayoutTested,
            UntestedKeys = s.Untested,
            MaxRollover = s.MaxRollover,
            TotalPresses = (long)s.TotalPresses,
            ChatterCount = (long)s.ChatterCount,
            ChatterKeys = s.ChatterKeys,
            AvgHoldMs = s.AvgHoldMs,
            Pass = s.Pass,
            AppVersion = AppServices.VersionText,
        };
        SaveResultBtn.IsEnabled = false;
        ResultStatus.Text = "기록 중…";
        try
        {
            await AppServices.Cloud.SaveTestResultAsync(rec);
            ResultStatus.Text = $"기록 완료: {rec.KeyboardId} · {(rec.Pass ? "PASS" : "FAIL")} · {rec.TestedKeys}/{rec.TotalKeys}키 · 채터링 {rec.ChatterCount}";
        }
        catch (Exception ex)
        {
            ResultStatus.Text = "기록 실패: " + ex.Message;
        }
        finally
        {
            SaveResultBtn.IsEnabled = true;
        }
    }
}
