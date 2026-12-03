using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;

namespace AlliedKeyBoard.App;

public partial class MainWindow : Window
{
    private readonly DispatcherTimer _toastTimer;

    public MainWindow()
    {
        InitializeComponent();
        var info = AppServices.Info;
        Title = $"{info.App} {info.Version} {info.Channel}";
        AppNameText.Text = info.App;
        VersionText.Text = info.Version;
        ChannelText.Text = info.Channel;

        _toastTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3.5) };
        _toastTimer.Tick += (_, _) => { ToastBox.IsVisible = false; _toastTimer.Stop(); };

        AppServices.Toast = ShowToast;
        AppServices.SwitchTab = tag =>
        {
            foreach (var item in Tabs.Items.OfType<TabItem>())
                if ((string?)item.Tag == tag) Tabs.SelectedItem = item;
        };
        Tabs.SelectionChanged += (_, _) =>
        {
            var tag = (Tabs.SelectedItem as TabItem)?.Tag as string;
            Tester.SetActive(tag == "tester");
            Editor.SetActive(tag == "editor");
        };
        AboutBtn.Click += async (_, _) => await ShowAboutAsync();
        Opened += (_, _) => Tester.SetActive(true);
    }

    public void ShowToast(string message, bool bad)
    {
        ToastText.Text = message;
        ToastBox.BorderBrush = new SolidColorBrush(Color.Parse(bad ? "#FF5470" : "#344063"));
        ToastBox.IsVisible = true;
        _toastTimer.Stop();
        _toastTimer.Start();
    }

    private Task ShowAboutAsync()
    {
        var i = AppServices.Info;
        return Dialogs.MessageAsync(this, "프로그램 정보",
            $"{i.App}  {i.Version} {i.Channel}\n\n" +
            "Allied   테스터와 에디터가 하나의 레이아웃 데이터를 함께 씁니다.\n" +
            "         C#(Avalonia) 화면과 Rust 코어가 C ABI로 결합된 구조입니다.\n" +
            "26.12    2026년 12월 릴리스\n" +
            ".1       해당 릴리스의 첫 번째 패치\n" +
            $"LTS      장기 지원 버전. 저장 형식 v{i.FormatVersion}을 고정해 이후 버전에서도 그대로 불러올 수 있습니다.\n\n" +
            $"에디터 자동 저장: {AppServices.ConfigDir}\n" +
            $"검사 결과(CSV): {TestResultLog.FilePath}");
    }
}
