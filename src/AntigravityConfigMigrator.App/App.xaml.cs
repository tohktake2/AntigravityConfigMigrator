using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Threading;
using AntigravityConfigMigrator.Core.Services;

namespace AntigravityConfigMigrator.App;

/// <summary>
/// WPF アプリケーションエントリポイント。
/// 未処理例外を捕捉してログ出力とメッセージ表示を行い、無言終了を防ぐ。
/// </summary>
public partial class App : Application
{
    public App()
    {
        DispatcherUnhandledException += App_DispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += CurrentDomain_UnhandledException;
    }

    private void App_DispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        WriteCrashLog("UI未処理例外", e.Exception);
        MessageBox.Show(
            $"予期しないエラーが発生しました:\n{e.Exception.Message}\n\n詳細はログフォルダ内の crash.log をご確認ください。",
            "Antigravity 設定移行ツール - エラー",
            MessageBoxButton.OK,
            MessageBoxImage.Error);
        e.Handled = true;
    }

    private void CurrentDomain_UnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        if (e.ExceptionObject is Exception ex)
        {
            WriteCrashLog("ドメイン未処理例外", ex);
        }
    }

    private static void WriteCrashLog(string kind, Exception ex)
    {
        try
        {
            var logDir = FileLogSink.GetDefaultLogDirectory();
            Directory.CreateDirectory(logDir);
            var crashLogPath = Path.Combine(logDir, "crash.log");
            var content = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] [{kind}]{Environment.NewLine}{ex}{Environment.NewLine}{Environment.NewLine}";
            File.AppendAllText(crashLogPath, content, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        }
        catch
        {
            // クラッシュログ記録失敗時は握りつぶして二次クラッシュを防ぐ
        }
    }
}
