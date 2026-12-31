using System.ComponentModel;
using System.Windows;
using AntigravityConfigMigrator.App.Services;
using AntigravityConfigMigrator.App.ViewModels;
using AntigravityConfigMigrator.Core.Services;

namespace AntigravityConfigMigrator.App;

/// <summary>
/// メインウィンドウのコードビハインド。
/// 業務ロジックはすべて Core / ViewModel に委譲し、ライフサイクル接続のみを担う。
/// </summary>
public partial class MainWindow : Window
{
    private readonly FileLogSink _logSink;
    private readonly MainViewModel _viewModel;
    private bool _isClosingHandled;

    public MainWindow()
    {
        InitializeComponent();

        MainViewModel? vmRef = null;
        _logSink = new FileLogSink(onLineLogged: line => vmRef?.AppendLogLine(line));
        var scanner = new GeminiConfigScanner(_logSink);
        var packageService = new MigrationPackageService(scanner, _logSink);
        var settingsStore = new FileAppSettingsStore(log: _logSink);
        var dialogService = new WpfDialogService();

        _viewModel = new MainViewModel(scanner, packageService, settingsStore, dialogService, _logSink);
        vmRef = _viewModel;
        DataContext = _viewModel;

        Loaded += MainWindow_Loaded;
        Closing += MainWindow_Closing;
    }

    private async void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        await _viewModel.InitializeAsync();
    }

    private async void MainWindow_Closing(object? sender, CancelEventArgs e)
    {
        if (_isClosingHandled)
        {
            return;
        }

        _isClosingHandled = true;
        try
        {
            await _viewModel.SaveSettingsAsync();
            await _logSink.DisposeAsync();
        }
        catch
        {
            // 終了時の設定保存・ログフラッシュ失敗でアプリ終了を妨げない
        }
    }

    private void ExportTreeView_SelectedItemChanged(object sender, RoutedPropertyChangedEventArgs<object> e)
    {
        _viewModel.SelectedExportItem = e.NewValue as ItemNodeViewModel;
    }

    private void ImportTreeView_SelectedItemChanged(object sender, RoutedPropertyChangedEventArgs<object> e)
    {
        _viewModel.SelectedImportItem = e.NewValue as ItemNodeViewModel;
    }
}
