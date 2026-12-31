namespace AntigravityConfigMigrator.App.Services;

/// <summary>
/// WPF ファイル・フォルダ選択ダイアログおよびメッセージ確認の抽象化インターフェース。
/// </summary>
public interface IDialogService
{
    string? PickFolder(string title, string? initialDirectory = null);
    string? PickOpenZipFile(string title, string? initialDirectory = null);
    string? PickSaveZipFile(string title, string defaultFileName, string? initialDirectory = null);
    bool Confirm(string title, string message);
    void ShowInfo(string title, string message);
    void ShowWarning(string title, string message);
    void ShowError(string title, string message);
}
