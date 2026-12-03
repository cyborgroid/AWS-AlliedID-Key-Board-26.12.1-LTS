using AlliedKeyBoard.Native;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;

namespace AlliedKeyBoard.App;

internal static class Program
{
    /// <summary>
    /// 실행 옵션
    ///   (없음)                  GUI 실행
    ///   --selftest              Rust 코어 연동 점검 (CI용, 화면 없음)
    ///   --snapshot &lt;폴더&gt;   화면 없이 각 탭을 PNG로 렌더링 (UI 점검용)
    /// </summary>
    [STAThread]
    public static int Main(string[] args)
    {
        if (args.Contains("--selftest")) return SelfTest();
        var snap = Array.IndexOf(args, "--snapshot");
        if (snap >= 0) return Snapshot(snap + 1 < args.Length ? args[snap + 1] : ".");
        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        return 0;
    }

    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>().UsePlatformDetect().LogToTrace();

    private static int SelfTest()
    {
        var fail = 0;
        void Check(string name, bool ok, string detail = "")
        {
            Console.WriteLine($"{(ok ? "  OK " : "FAIL")}  {name}{(detail.Length > 0 ? "  — " + detail : "")}");
            if (!ok) fail++;
        }
        try
        {
            var info = AlliedCore.Info();
            Check("코어 정보", info.Version.Length > 0, $"{info.App} {info.Version} {info.Channel}, 형식 v{info.FormatVersion}");
            var presets = AlliedCore.Presets();
            Check("프리셋", presets.Count == 6, string.Join(", ", presets.Select(p => p.Id)));
            var full = AlliedCore.Preset("full104");
            Check("풀배열 104키", full.Keys.Count == 104);
            Check("키코드 테이블", AlliedCore.Keycodes.Codes.Count > 100 && AlliedCore.Keycodes.Palette.Count > 5);
            Check("레이블", AlliedCore.ActionLabel("LT(1, KC_SPC)") == "L1/Space");
            foreach (var f in new[] { "json", "kle", "keymap", "qmkjson" })
            {
                var r = AlliedCore.Export(full, f);
                Check($"내보내기 {f}", r.Ok && r.Text.Length > 100, $"{r.Text.Length} bytes");
            }
            var back = AlliedCore.Import(AlliedCore.Export(full, "kle").Text);
            Check("KLE 왕복", back.Ok && back.Layout!.Keys.Count == 104 && back.Warnings.Count == 0);
            var json = AlliedCore.Import(AlliedCore.Export(full, "json").Text);
            Check("JSON 왕복", json.Ok && json.Layout!.Keys.Select(k => k.Code).SequenceEqual(full.Keys.Select(k => k.Code)));
            var norm = AlliedCore.Normalize(full, autoMatrix: true);
            Check("매트릭스 자동 지정", norm.Layout.Keys.All(k => k.Matrix is [not null, not null]) && norm.ReadingOrder.Count == 104);
            using (var s = new TestSession(30))
            {
                s.Feed("KeyA", 1, 0); s.Feed("KeyS", 1, 1000); s.Feed("KeyA", 0, 50_000);
                var c = s.Feed("KeyA", 1, 55_000);
                var sum = s.Summary(["KeyA", "KeyS", "KeyD"]);
                Check("테스트 세션", c.Chatter && sum.MaxRollover == 2 && sum.Untested.SequenceEqual(["KeyD"]) && !sum.Pass);
            }
            var devs = HardwareInput.Devices();
            Check("evdev 장치 목록", true, $"키보드 {devs.Count(d => d.Keyboard)}개 (접근 가능 {devs.Count(d => d.Keyboard && d.Accessible)}개)");
        }
        catch (Exception ex)
        {
            Check("예외", false, ex.ToString());
        }
        Console.WriteLine(fail == 0 ? "selftest: 모두 통과" : $"selftest: {fail}개 실패");
        return fail == 0 ? 0 : 1;
    }

    /// <summary>Avalonia.Headless + Skia로 실제 화면과 같은 렌더링을 PNG로 저장</summary>
    private static int Snapshot(string dir)
    {
        Directory.CreateDirectory(dir);
        // 스냅숏 중 저장되는 파일(에디터 자동 저장·검사 결과 CSV)은 실제 사용자 폴더가 아닌 스냅숏 폴더로
        var sandbox = Path.GetFullPath(Path.Combine(dir, "sandbox"));
        Environment.SetEnvironmentVariable("XDG_CONFIG_HOME", Path.Combine(sandbox, "config"));
        Environment.SetEnvironmentVariable("XDG_DATA_HOME", Path.Combine(sandbox, "data"));
        AppBuilder.Configure<App>().UseSkia()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
            .SetupWithoutStarting();
        var w = new MainWindow { Width = 1520, Height = 980 };
        w.Show();
        Dispatcher.UIThread.RunJobs();

        // 테스터: 키 몇 개 입력 (A·S·D 동시, Q 채터링)
        foreach (var pk in new[] { PhysicalKey.A, PhysicalKey.S, PhysicalKey.D }) w.KeyPressQwerty(pk, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
        Save(w, Path.Combine(dir, "tester-pressed.png"));
        foreach (var pk in new[] { PhysicalKey.A, PhysicalKey.S, PhysicalKey.D }) w.KeyReleaseQwerty(pk, RawInputModifiers.None);
        foreach (var pk in new[] { PhysicalKey.Q, PhysicalKey.Q, PhysicalKey.Enter, PhysicalKey.Space })
        {
            w.KeyPressQwerty(pk, RawInputModifiers.None);
            w.KeyReleaseQwerty(pk, RawInputModifiers.None);
        }
        w.Tester.KeyboardIdBox.Text = "SNAPSHOT-001";
        w.Tester.SaveResultBtn.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
        Console.WriteLine("검사 결과 저장: " + w.Tester.ResultStatus.Text);
        Save(w, Path.Combine(dir, "tester.png"));

        foreach (var tag in new[] { "editor" })
        {
            AppServices.SwitchTab?.Invoke(tag);
            Dispatcher.UIThread.RunJobs();
            Save(w, Path.Combine(dir, tag + ".png"));
        }
        Console.WriteLine("snapshot: " + Path.GetFullPath(dir));
        return 0;
    }

    private static void Save(Window w, string path)
    {
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        w.CaptureRenderedFrame()?.Save(path);
    }
}
