using System;
using System.IO;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Platform.Storage;
using LibnfcSharp.Mifare.Enums;
using YetAnotherMifareTool.Services;

namespace YetAnotherMifareTool.Avalonia;

public partial class MainWindow : Window
{
    private readonly YamtNfcService _nfcService = new();

    private string? _selectedDumpPath;

    public MainWindow()
    {
        InitializeComponent();
        Opened += OnWindowOpened;
    }

    private void OnWindowOpened(object? sender, EventArgs e)
    {
        Opened -= OnWindowOpened;
        AppendLog(
            rtb_logIdentify,
            sv_logIdentify,
            Environment.NewLine + Environment.NewLine +
            "Yet Another Mifare Tool (YAMT) supports ACR122U and PN532 V2.0 NFC devices." +
            Environment.NewLine +
            "You can write to Mifare S50 1K Gen1 UID Unlocked, Gen1 UID Locked and Gen2 CUID tags." +
            Environment.NewLine +
            "This software is intended for Skylanders games only, as it processes data specific to the games." +
            Environment.NewLine,
            LogLevel.Debug);
    }

    private static IBrush BrushForLevel(LogLevel level) => level switch
    {
        LogLevel.Trace => Brushes.Gray,
        LogLevel.Debug => Brushes.Blue,
        LogLevel.Information => Brushes.Green,
        LogLevel.Warning => Brushes.Orange,
        LogLevel.Error => Brushes.Red,
        LogLevel.Critical => Brushes.DarkRed,
        _ => Brushes.Black
    };

    private void AppendLog(StackPanel panel, ScrollViewer scroller, string message, LogLevel level)
    {
        panel.Children.Add(new SelectableTextBlock
        {
            Text = $"{DateTime.Now} - {message}",
            Foreground = BrushForLevel(level),
            FontFamily = new FontFamily("monospace"),
            FontSize = 17,
            TextWrapping = TextWrapping.Wrap
        });
        scroller.ScrollToEnd();
    }

    private void ClearLog(StackPanel panel) => panel.Children.Clear();

    private void SetBusy(bool busy)
    {
        btn_identifyCard.IsEnabled = !busy;
        btn_readCard.IsEnabled = !busy;
        btn_dumpSelect.IsEnabled = !busy;
        btn_dumpWrite.IsEnabled = !busy;
        btn_resetCard.IsEnabled = !busy;
        btn_setUid.IsEnabled = !busy;
    }

    // ---------- Identify Tab ----------
    private async void btn_identifyCard_Click(object? sender, RoutedEventArgs e)
    {
        await RunCardTaskAsync(rtb_logIdentify, sv_logIdentify, log => _nfcService.IdentifyTag(log));
    }

    private void btn_clearLogIdentify_Click(object? sender, RoutedEventArgs e) =>
        ClearLog(rtb_logIdentify);

    // ---------- Read Tab ----------
    private async void btn_readCard_Click(object? sender, RoutedEventArgs e)
    {
        string outDir = Path.Combine(AppContext.BaseDirectory, "dumps");

        await RunCardTaskAsync(rtb_logRead, sv_logRead, log => _nfcService.DumpTag(outDir, log));
    }

    private void btn_clearLogRead_Click(object? sender, RoutedEventArgs e) =>
        ClearLog(rtb_logRead);

    // ---------- Write Tab ----------
    private async void btn_dumpSelect_Click(object? sender, RoutedEventArgs e)
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "SELECT DUMP",
            AllowMultiple = false,
            FileTypeFilter = new[]
            {
                new FilePickerFileType("Dumps") { Patterns = new[] { "*.dump" } },
                FilePickerFileTypes.All
            }
        });

        if (files.Count == 0)
            return;

        string? localPath = files[0].TryGetLocalPath() ?? files[0].Path.LocalPath;
        if (string.IsNullOrWhiteSpace(localPath))
            return;

        try
        {
            var summary = _nfcService.Inspect(localPath);
            if (!summary.IsValid)
                throw new InvalidDataException("Invalid dump.");

            _selectedDumpPath = localPath;
            tb_dumpSelect.Text = localPath;
            AppendLog(rtb_logWrite, sv_logWrite, $"Valid dump loaded: {localPath}", LogLevel.Information);
        }
        catch
        {
            _selectedDumpPath = null;
            tb_dumpSelect.Text = string.Empty;
            AppendLog(
                rtb_logWrite,
                sv_logWrite,
                "Failed to load Skylanders dump. The file may be corrupted.",
                LogLevel.Error);
        }
    }

    private async void btn_dumpWrite_Click(object? sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(_selectedDumpPath) || !File.Exists(_selectedDumpPath))
        {
            AppendLog(rtb_logWrite, sv_logWrite, "No Skylanders dump selected.", LogLevel.Error);
            return;
        }

        string dumpPath = _selectedDumpPath;
        await RunCardTaskAsync(rtb_logWrite, sv_logWrite, log => _nfcService.WriteDump(dumpPath, log));
    }

    private void btn_clearLogWrite_Click(object? sender, RoutedEventArgs e) =>
        ClearLog(rtb_logWrite);

    // ---------- Reset Tab ----------
    private async void btn_resetCard_Click(object? sender, RoutedEventArgs e)
    {
        bool confirmed = await ConfirmAsync(
            "Confirm Tag Reset",
            "Resetting the NFC tag will erase all character progress.\nThe Skylander on it will be reset to level one.\nDo you wish to continue?");
        if (!confirmed)
            return;

        await RunCardTaskAsync(rtb_logReset, sv_logReset, log => _nfcService.ResetTag(log));
    }

    private void btn_clearLogReset_Click(object? sender, RoutedEventArgs e) =>
        ClearLog(rtb_logReset);

    // ---------- Format Tab ----------
    private async void btn_setUid_Click(object? sender, RoutedEventArgs e)
    {
        bool confirmed = await ConfirmAsync(
            "Confirm Factory Format",
            "Factory format the tag and erase everything.\nDo you wish to continue?");
        if (!confirmed)
            return;

        await RunCardTaskAsync(rtb_logSetUid, sv_logSetUid, log => _nfcService.FormatTag(log));
    }

    private void btn_clearLogSetUid_Click(object? sender, RoutedEventArgs e) =>
        ClearLog(rtb_logSetUid);

    private async Task RunCardTaskAsync(
        StackPanel logPanel,
        ScrollViewer logScroller,
        Action<IProgress<YamtNfcService.LogEntry>> work)
    {
        var log = new Progress<YamtNfcService.LogEntry>(entry =>
            AppendLog(logPanel, logScroller, entry.Message, entry.Level));

        SetBusy(true);
        try
        {
            await Task.Run(() => work(log));
        }
        catch (InvalidOperationException ex)
        {
            // Expected failures show only the message, as on Windows.
            AppendLog(logPanel, logScroller, ex.Message, LogLevel.Error);
        }
        catch (Exception ex)
        {
            AppendLog(logPanel, logScroller, $"{ex.GetType()}: {ex.Message}", LogLevel.Error);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async Task<bool> ConfirmAsync(string title, string message)
    {
        var tcs = new TaskCompletionSource<bool>();
        var yesBtn = new Button { Content = "Yes", Width = 80, HorizontalContentAlignment = HorizontalAlignment.Center };
        var noBtn = new Button { Content = "No", Width = 80, HorizontalContentAlignment = HorizontalAlignment.Center };

        var dialog = new Window
        {
            Title = title,
            Width = 420,
            Height = 180,
            FontSize = 18,
            RequestedThemeVariant = ThemeVariant.Light,
            Background = Brushes.White,
            Foreground = Brushes.Black,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            CanResize = false
        };

        yesBtn.Click += (_, _) => { tcs.TrySetResult(true); dialog.Close(); };
        noBtn.Click += (_, _) => { tcs.TrySetResult(false); dialog.Close(); };

        dialog.Content = new StackPanel
        {
            Margin = new(16),
            Spacing = 16,
            Children =
            {
                new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap },
                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    Spacing = 8,
                    Children = { yesBtn, noBtn }
                }
            }
        };

        dialog.Closed += (_, _) => tcs.TrySetResult(false);
        await dialog.ShowDialog(this);
        return await tcs.Task;
    }
}