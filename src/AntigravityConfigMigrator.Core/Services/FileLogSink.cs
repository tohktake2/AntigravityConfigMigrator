using System.Text;
using System.Threading.Channels;
using AntigravityConfigMigrator.Core.Abstractions;

namespace AntigravityConfigMigrator.Core.Services;

/// <summary>
/// メモリ内キュー（Channel）を使って非同期にファイルへログを書き出しつつ、
/// 購読者（GUIログビューア等）へ即座に通知するログシンク。
/// I/O遅延が発生してもUIやコア処理をブロックしない。
/// </summary>
public sealed class FileLogSink : ILogSink, IAsyncDisposable
{
    private readonly string _logFilePath;
    private readonly Channel<string> _channel;
    private readonly Task _writerTask;
    private readonly Action<string>? _onLineLogged;

    public FileLogSink(string? logDirectory = null, Action<string>? onLineLogged = null)
    {
        var dir = string.IsNullOrWhiteSpace(logDirectory)
            ? GetDefaultLogDirectory()
            : logDirectory;
        Directory.CreateDirectory(dir);

        _logFilePath = Path.Combine(dir, $"migrator_{DateTime.Now:yyyyMMdd}.log");
        _onLineLogged = onLineLogged;

        _channel = Channel.CreateUnbounded<string>(new UnboundedChannelOptions
        {
            SingleReader = true,
            SingleWriter = false
        });
        _writerTask = Task.Run(ProcessQueueAsync);
    }

    public string LogFilePath => _logFilePath;

    public static string GetDefaultLogDirectory()
    {
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        return Path.Combine(localAppData, "AntigravityConfigMigrator", "logs");
    }

    public void Info(string message) => Enqueue("INFO", message);

    public void Warn(string message) => Enqueue("WARN", message);

    public void Error(string message, Exception? exception = null)
    {
        var detail = exception == null ? message : $"{message} | {exception.GetType().Name}: {exception.Message}";
        Enqueue("ERROR", detail);
    }

    private void Enqueue(string level, string message)
    {
        var line = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] [{level}] {message}";
        _onLineLogged?.Invoke(line);
        _channel.Writer.TryWrite(line);
    }

    private async Task ProcessQueueAsync()
    {
        try
        {
            await foreach (var line in _channel.Reader.ReadAllAsync())
            {
                try
                {
                    await File.AppendAllTextAsync(
                        _logFilePath,
                        line + Environment.NewLine,
                        new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
                }
                catch
                {
                    // ログ書き込み自体の失敗でプロセス全体を落とさない
                }
            }
        }
        catch
        {
            // チャネルクローズ時
        }
    }

    public async ValueTask DisposeAsync()
    {
        _channel.Writer.TryComplete();
        await _writerTask;
    }
}
