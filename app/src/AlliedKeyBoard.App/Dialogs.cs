using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;

namespace AlliedKeyBoard.App;

/// <summary>코드로 만든 간단한 대화 상자 모음</summary>
public static class Dialogs
{
    public sealed record DialogButton(string Label, Func<TextBox, Window, Task> OnClick, bool Primary = false);

    private static Window Make(string title, double w, double h) => new()
    {
        Title = title, Width = w, Height = h, CanResize = true, WindowStartupLocation = WindowStartupLocation.CenterOwner,
        ShowInTaskbar = false,
    };

    /// <summary>텍스트를 보여 주거나 입력받는 창 (내보내기·가져오기)</summary>
    public static Task ShowTextAsync(Window owner, string title, string? note, string text, bool readOnly, params DialogButton[] buttons)
    {
        var win = Make(title, 820, 600);
        var box = new TextBox
        {
            Text = text, IsReadOnly = readOnly, AcceptsReturn = true, AcceptsTab = true, TextWrapping = TextWrapping.NoWrap,
            Classes = { "mono" },
        };
        ScrollViewer.SetHorizontalScrollBarVisibility(box, ScrollBarVisibility.Auto);
        var foot = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right };
        foreach (var b in buttons)
        {
            var btn = new Button { Content = b.Label };
            if (b.Primary) btn.Classes.Add("primary");
            btn.Click += async (_, _) => await b.OnClick(box, win);
            foot.Children.Add(btn);
        }
        var close = new Button { Content = "닫기" };
        close.Click += (_, _) => win.Close();
        foot.Children.Add(close);

        var grid = new Grid { RowDefinitions = new RowDefinitions("Auto,*,Auto"), Margin = new Thickness(16) };
        if (!string.IsNullOrEmpty(note))
            grid.Children.Add(new TextBlock { Text = note, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10), Classes = { "muted" } });
        Grid.SetRow(box, 1);
        Grid.SetRow(foot, 2);
        foot.Margin = new Thickness(0, 12, 0, 0);
        grid.Children.Add(box);
        grid.Children.Add(foot);
        win.Content = grid;
        return win.ShowDialog(owner);
    }

    public static Task MessageAsync(Window owner, string title, string message) =>
        ChoiceAsync(owner, title, message, "확인", null);

    public static async Task<bool> ConfirmAsync(Window owner, string title, string message, string ok = "확인") =>
        await ChoiceAsync(owner, title, message, ok, "취소");

    private static async Task<bool> ChoiceAsync(Window owner, string title, string message, string ok, string? cancel)
    {
        var win = Make(title, 520, 240);
        win.SizeToContent = SizeToContent.Height;
        var result = false;
        var foot = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0) };
        var okBtn = new Button { Content = ok, Classes = { "primary" }, IsDefault = true };
        okBtn.Click += (_, _) => { result = true; win.Close(); };
        foot.Children.Add(okBtn);
        if (cancel != null)
        {
            var c = new Button { Content = cancel, IsCancel = true };
            c.Click += (_, _) => win.Close();
            foot.Children.Add(c);
        }
        win.Content = new StackPanel
        {
            Margin = new Thickness(20),
            Children =
            {
                new SelectableTextBlock { Text = message, TextWrapping = TextWrapping.Wrap },
                foot,
            },
        };
        await win.ShowDialog(owner);
        return result;
    }

    public static async Task<string?> OpenTextFileAsync(TopLevel top, string title)
    {
        var files = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = title, AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType("레이아웃 (JSON, KLE)") { Patterns = ["*.json", "*.txt"] }, FilePickerFileTypes.All],
        });
        if (files.Count == 0) return null;
        await using var s = await files[0].OpenReadAsync();
        using var r = new StreamReader(s);
        return await r.ReadToEndAsync();
    }

    public static async Task<bool> SaveTextFileAsync(TopLevel top, string suggestedName, string text)
    {
        var file = await top.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "파일로 저장", SuggestedFileName = suggestedName, ShowOverwritePrompt = true,
        });
        if (file == null) return false;
        await using var s = await file.OpenWriteAsync();
        s.SetLength(0);
        await using var w = new StreamWriter(s);
        await w.WriteAsync(text);
        return true;
    }
}
