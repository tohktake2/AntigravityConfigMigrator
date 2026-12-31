using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows;
using AntigravityConfigMigrator.App.Services;
using AntigravityConfigMigrator.Core.Abstractions;
using AntigravityConfigMigrator.Core.Models;
using AntigravityConfigMigrator.Core.Services;

namespace AntigravityConfigMigrator.App.ViewModels;

/// <summary>
/// メインウィンドウの ViewModel（エクスポート・インポート両タブの状態管理と非同期コマンド実行を担当）。
/// </summary>
public sealed class MainViewModel : ObservableObject
{
    private readonly IGeminiConfigScanner _scanner;
    private readonly IMigrationPackageService _packageService;
    private readonly IAppSettingsStore _settingsStore;
    private readonly IDialogService _dialogService;
    private readonly FileLogSink _logSink;

    private CancellationTokenSource? _operationCts;
    private CancellationTokenSource? _previewCts;

    private string _geminiRootPath;
    private string _exportFilterText = string.Empty;
    private bool _exportAsZip = true;
    private string _exportOutputPath = string.Empty;
    private ItemNodeViewModel? _selectedExportItem;
    private string _exportPreviewText = "左のツリーから項目を選択すると詳細とプレビューが表示されます。";

    private string _importPackagePath = string.Empty;
    private string _importPackageInfo = "移行パッケージ（ZIP またはフォルダ）を選択してください。";
    private ConflictPolicy _selectedConflictPolicy = ConflictPolicy.BackupAndOverwrite;
    private ItemNodeViewModel? _selectedImportItem;

    private bool _isBusy;
    private double _progressValue;
    private string _statusMessage = "準備完了";
    private readonly StringBuilder _logBuilder = new();
    private string _logText = string.Empty;

    // 検索フィルタ適用時もチェック状態を維持するためのマスターデータ
    private List<MigrationItem> _allExportItems = new();
    private readonly Dictionary<string, bool> _exportSelectionMap = new(StringComparer.OrdinalIgnoreCase);

    public MainViewModel(
        IGeminiConfigScanner scanner,
        IMigrationPackageService packageService,
        IAppSettingsStore settingsStore,
        IDialogService dialogService,
        FileLogSink logSink)
    {
        _scanner = scanner;
        _packageService = packageService;
        _settingsStore = settingsStore;
        _dialogService = dialogService;
        _logSink = logSink;

        _geminiRootPath = GeminiPathResolver.GetDefaultGeminiRootPath();
        _exportOutputPath = BuildDefaultExportPath(asZip: true);

        ExportCategories = new ObservableCollection<CategoryNodeViewModel>();
        ImportCategories = new ObservableCollection<CategoryNodeViewModel>();

        ConflictPolicyOptions = new[]
        {
            new ConflictPolicyOption(ConflictPolicy.BackupAndOverwrite, "既存をバックアップして上書き（推奨）"),
            new ConflictPolicyOption(ConflictPolicy.Skip, "既存をスキップ（新規のみ追加）"),
            new ConflictPolicyOption(ConflictPolicy.Overwrite, "そのまま上書き（バックアップなし）")
        };

        // コマンド初期化
        ChangeGeminiRootCommand = new RelayCommand(ChangeGeminiRoot, () => !IsBusy);
        ResetGeminiRootCommand = new AsyncRelayCommand(ResetGeminiRootAsync, () => !IsBusy);
        RescanCommand = new AsyncRelayCommand(ScanExportItemsAsync, () => !IsBusy);

        SelectRecommendedExportCommand = new RelayCommand(SelectRecommendedExport, () => !IsBusy);
        SelectAllExportCommand = new RelayCommand(() => SetAllExportSelection(true), () => !IsBusy);
        DeselectAllExportCommand = new RelayCommand(() => SetAllExportSelection(false), () => !IsBusy);
        BrowseExportOutputCommand = new RelayCommand(BrowseExportOutput, () => !IsBusy);
        RunExportCommand = new AsyncRelayCommand(RunExportAsync, () => !IsBusy && GetSelectedExportItems().Count > 0);

        BrowseImportZipCommand = new AsyncRelayCommand(BrowseImportZipAsync, () => !IsBusy);
        BrowseImportFolderCommand = new AsyncRelayCommand(BrowseImportFolderAsync, () => !IsBusy);
        SelectAllImportCommand = new RelayCommand(() => SetAllImportSelection(true), () => !IsBusy);
        DeselectAllImportCommand = new RelayCommand(() => SetAllImportSelection(false), () => !IsBusy);
        SelectNonConflictingImportCommand = new RelayCommand(SelectNonConflictingImport, () => !IsBusy);
        RunImportCommand = new AsyncRelayCommand(RunImportAsync, () => !IsBusy && GetSelectedImportItems().Count > 0);

        CancelOperationCommand = new RelayCommand(CancelCurrentOperation, () => IsBusy);
        OpenLogFolderCommand = new RelayCommand(OpenLogFolder);
    }

    public ObservableCollection<CategoryNodeViewModel> ExportCategories { get; }
    public ObservableCollection<CategoryNodeViewModel> ImportCategories { get; }
    public IReadOnlyList<ConflictPolicyOption> ConflictPolicyOptions { get; }

    public RelayCommand ChangeGeminiRootCommand { get; }
    public AsyncRelayCommand ResetGeminiRootCommand { get; }
    public AsyncRelayCommand RescanCommand { get; }
    public RelayCommand SelectRecommendedExportCommand { get; }
    public RelayCommand SelectAllExportCommand { get; }
    public RelayCommand DeselectAllExportCommand { get; }
    public RelayCommand BrowseExportOutputCommand { get; }
    public AsyncRelayCommand RunExportCommand { get; }

    public AsyncRelayCommand BrowseImportZipCommand { get; }
    public AsyncRelayCommand BrowseImportFolderCommand { get; }
    public RelayCommand SelectAllImportCommand { get; }
    public RelayCommand DeselectAllImportCommand { get; }
    public RelayCommand SelectNonConflictingImportCommand { get; }
    public AsyncRelayCommand RunImportCommand { get; }

    public RelayCommand CancelOperationCommand { get; }
    public RelayCommand OpenLogFolderCommand { get; }

    public string GeminiRootPath
    {
        get => _geminiRootPath;
        set => SetProperty(ref _geminiRootPath, value);
    }

    public string ExportFilterText
    {
        get => _exportFilterText;
        set
        {
            if (SetProperty(ref _exportFilterText, value))
            {
                RebuildExportTree();
            }
        }
    }

    public bool ExportAsZip
    {
        get => _exportAsZip;
        set
        {
            if (SetProperty(ref _exportAsZip, value))
            {
                OnPropertyChanged(nameof(ExportAsFolder));
                AdjustExportPathExtension();
            }
        }
    }

    public bool ExportAsFolder
    {
        get => !_exportAsZip;
        set
        {
            if (value == _exportAsZip)
            {
                ExportAsZip = !value;
            }
        }
    }

    public string ExportOutputPath
    {
        get => _exportOutputPath;
        set => SetProperty(ref _exportOutputPath, value);
    }

    public ItemNodeViewModel? SelectedExportItem
    {
        get => _selectedExportItem;
        set
        {
            if (SetProperty(ref _selectedExportItem, value))
            {
                _ = LoadExportPreviewAsync(value);
            }
        }
    }

    public string ExportPreviewText
    {
        get => _exportPreviewText;
        set => SetProperty(ref _exportPreviewText, value);
    }

    public string ExportSelectionSummary
    {
        get
        {
            var selected = GetSelectedExportItems();
            int files = selected.Sum(x => x.FileCount);
            long bytes = selected.Sum(x => x.TotalSizeBytes);
            return $"選択中: {selected.Count} / {_allExportItems.Count} 項目 ({files} ファイル / {ItemNodeViewModel.FormatBytes(bytes)})";
        }
    }

    public string ImportPackagePath
    {
        get => _importPackagePath;
        set => SetProperty(ref _importPackagePath, value);
    }

    public string ImportPackageInfo
    {
        get => _importPackageInfo;
        set => SetProperty(ref _importPackageInfo, value);
    }

    public ConflictPolicy SelectedConflictPolicy
    {
        get => _selectedConflictPolicy;
        set => SetProperty(ref _selectedConflictPolicy, value);
    }

    public ItemNodeViewModel? SelectedImportItem
    {
        get => _selectedImportItem;
        set => SetProperty(ref _selectedImportItem, value);
    }

    public string ImportSelectionSummary
    {
        get
        {
            var allNodes = ImportCategories.SelectMany(c => c.Children).ToList();
            var selected = allNodes.Where(n => n.IsChecked).ToList();
            int conflicts = selected.Count(n => n.HasConflict);
            return $"インポート対象: {selected.Count} / {allNodes.Count} 項目（既存と競合: {conflicts} 件）";
        }
    }

    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (SetProperty(ref _isBusy, value))
            {
                RaiseAllCanExecuteChanged();
            }
        }
    }

    public double ProgressValue
    {
        get => _progressValue;
        private set => SetProperty(ref _progressValue, value);
    }

    public string StatusMessage
    {
        get => _statusMessage;
        private set => SetProperty(ref _statusMessage, value);
    }

    public string LogText
    {
        get => _logText;
        private set => SetProperty(ref _logText, value);
    }

    /// <summary>
    /// 起動時の非同期初期化（設定読み込み＆初回スキャン）。
    /// </summary>
    public async Task InitializeAsync()
    {
        var settings = await _settingsStore.LoadAsync();
        if (!string.IsNullOrWhiteSpace(settings.CustomGeminiRootPath) &&
            Directory.Exists(settings.CustomGeminiRootPath))
        {
            GeminiRootPath = settings.CustomGeminiRootPath;
        }

        ExportAsZip = settings.DefaultExportAsZip;
        SelectedConflictPolicy = settings.DefaultConflictPolicy;

        if (!string.IsNullOrWhiteSpace(settings.LastExportPath))
        {
            ExportOutputPath = settings.LastExportPath;
        }

        if (!string.IsNullOrWhiteSpace(settings.LastImportPath))
        {
            ImportPackagePath = settings.LastImportPath;
        }

        await ScanExportItemsAsync();
    }

    /// <summary>
    /// 終了時にユーザー設定を保存する。
    /// </summary>
    public async Task SaveSettingsAsync()
    {
        var defaultRoot = GeminiPathResolver.GetDefaultGeminiRootPath();
        var settings = new AppSettings
        {
            LastExportPath = ExportOutputPath,
            LastImportPath = ImportPackagePath,
            DefaultExportAsZip = ExportAsZip,
            DefaultConflictPolicy = SelectedConflictPolicy,
            CustomGeminiRootPath = string.Equals(GeminiRootPath, defaultRoot, StringComparison.OrdinalIgnoreCase)
                ? null
                : GeminiRootPath
        };

        await _settingsStore.SaveAsync(settings);
    }

    /// <summary>
    /// FileLogSink からのログ行を UI スレッドでログパネルに追記する。
    /// </summary>
    public void AppendLogLine(string line)
    {
        void Append()
        {
            _logBuilder.AppendLine(line);
            LogText = _logBuilder.ToString();
        }

        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher == null || dispatcher.CheckAccess())
        {
            Append();
        }
        else
        {
            dispatcher.BeginInvoke(Append);
        }
    }

    private async Task ScanExportItemsAsync()
    {
        IsBusy = true;
        ProgressValue = 0;
        StatusMessage = "Antigravity 設定をスキャン中...";
        _operationCts = new CancellationTokenSource();

        try
        {
            var items = await _scanner.ScanAsync(GeminiRootPath, _operationCts.Token);
            _allExportItems = items.ToList();
            _exportSelectionMap.Clear();
            foreach (var item in _allExportItems)
            {
                _exportSelectionMap[item.Id] = item.DefaultSelected;
            }

            RebuildExportTree();
            StatusMessage = $"スキャン完了: {_allExportItems.Count} 件の設定項目を検出しました。";
            ProgressValue = 100;

            if (ImportCategories.Count > 0)
            {
                await RefreshImportConflictsAsync();
            }
        }
        catch (OperationCanceledException)
        {
            StatusMessage = "スキャンがキャンセルされました。";
        }
        catch (Exception ex)
        {
            _logSink.Error("スキャン中にエラーが発生しました。", ex);
            StatusMessage = $"スキャンエラー: {ex.Message}";
            _dialogService.ShowError("スキャンエラー", $"設定フォルダのスキャンに失敗しました。\n{ex.Message}");
        }
        finally
        {
            _operationCts?.Dispose();
            _operationCts = null;
            IsBusy = false;
        }
    }

    private void RebuildExportTree()
    {
        // 既存ノードの選択状態をマップに反映
        foreach (var node in ExportCategories.SelectMany(c => c.Children))
        {
            _exportSelectionMap[node.Item.Id] = node.IsChecked;
        }

        ExportCategories.Clear();
        var filter = ExportFilterText.Trim();

        var filtered = string.IsNullOrEmpty(filter)
            ? _allExportItems
            : _allExportItems.Where(i =>
                i.DisplayName.Contains(filter, StringComparison.OrdinalIgnoreCase) ||
                i.RelativePath.Contains(filter, StringComparison.OrdinalIgnoreCase) ||
                i.Description.Contains(filter, StringComparison.OrdinalIgnoreCase)).ToList();

        foreach (var group in filtered.GroupBy(x => x.Category)
                     .OrderBy(g => ConfigCategoryMetadata.GetSortOrder(g.Key)))
        {
            var catNode = new CategoryNodeViewModel(group.Key, OnExportSelectionChanged);
            foreach (var item in group)
            {
                bool isChecked = _exportSelectionMap.TryGetValue(item.Id, out var saved)
                    ? saved
                    : item.DefaultSelected;
                catNode.AddChild(new ItemNodeViewModel(item, catNode, isChecked, OnExportSelectionChanged));
            }

            ExportCategories.Add(catNode);
        }

        OnExportSelectionChanged();
    }

    private void OnExportSelectionChanged()
    {
        foreach (var node in ExportCategories.SelectMany(c => c.Children))
        {
            _exportSelectionMap[node.Item.Id] = node.IsChecked;
        }

        OnPropertyChanged(nameof(ExportSelectionSummary));
        RunExportCommand.RaiseCanExecuteChanged();
    }

    private void SelectRecommendedExport()
    {
        foreach (var item in _allExportItems)
        {
            _exportSelectionMap[item.Id] = item.DefaultSelected;
        }

        foreach (var cat in ExportCategories)
        {
            foreach (var child in cat.Children)
            {
                child.SetCheckedSilent(child.Item.DefaultSelected);
            }

            cat.SyncCheckStateFromChildren();
        }

        OnExportSelectionChanged();
    }

    private void SetAllExportSelection(bool isChecked)
    {
        foreach (var cat in ExportCategories)
        {
            foreach (var child in cat.Children)
            {
                child.SetCheckedSilent(isChecked);
                _exportSelectionMap[child.Item.Id] = isChecked;
            }

            cat.SyncCheckStateFromChildren();
        }

        OnExportSelectionChanged();
    }

    private List<MigrationItem> GetSelectedExportItems()
    {
        return _allExportItems
            .Where(item => _exportSelectionMap.TryGetValue(item.Id, out var selected) && selected)
            .ToList();
    }

    private async Task LoadExportPreviewAsync(ItemNodeViewModel? node)
    {
        _previewCts?.Cancel();
        _previewCts?.Dispose();
        _previewCts = new CancellationTokenSource();
        var ct = _previewCts.Token;

        if (node == null)
        {
            ExportPreviewText = "左のツリーから項目を選択すると詳細とプレビューが表示されます。";
            return;
        }

        var targetFile = node.Item.SourceFullPath;
        if (node.Item.IsDirectory)
        {
            var skillMd = Path.Combine(targetFile, "SKILL.md");
            var pluginJson = Path.Combine(targetFile, "plugin.json");
            if (File.Exists(skillMd))
            {
                targetFile = skillMd;
            }
            else if (File.Exists(pluginJson))
            {
                targetFile = pluginJson;
            }
            else
            {
                var files = Directory.Exists(targetFile)
                    ? Directory.EnumerateFiles(targetFile, "*", SearchOption.AllDirectories)
                        .Take(30)
                        .Select(f => "  - " + Path.GetRelativePath(targetFile, f))
                        .ToList()
                    : new List<string>();
                ExportPreviewText = files.Count > 0
                    ? "フォルダ内の主なファイル:\n" + string.Join("\n", files)
                    : "（ファイルが見つかりません）";
                return;
            }
        }

        try
        {
            var text = await Task.Run(() => ReadPreviewSafely(targetFile, maxBytes: 16 * 1024), ct);
            if (!ct.IsCancellationRequested)
            {
                ExportPreviewText = text;
            }
        }
        catch (OperationCanceledException)
        {
            // 新しい選択に切り替わったため無視
        }
        catch (Exception ex)
        {
            ExportPreviewText = $"プレビュー読み込みに失敗しました: {ex.Message}";
        }
    }

    private static string ReadPreviewSafely(string filePath, int maxBytes)
    {
        if (!File.Exists(filePath))
        {
            return "（ファイルが存在しません）";
        }

        using var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        var buffer = new byte[Math.Min(maxBytes, fs.Length)];
        int read = fs.Read(buffer, 0, buffer.Length);
        var text = Encoding.UTF8.GetString(buffer, 0, read);
        if (fs.Length > maxBytes)
        {
            text += "\n\n...（先頭 16 KB のみプレビュー表示）";
        }

        return text;
    }

    private void BrowseExportOutput()
    {
        if (ExportAsZip)
        {
            var initDir = Path.GetDirectoryName(ExportOutputPath);
            var fileName = Path.GetFileName(ExportOutputPath);
            if (string.IsNullOrWhiteSpace(fileName) || !fileName.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            {
                fileName = $"AntigravityConfig_{DateTime.Now:yyyyMMdd_HHmm}.zip";
            }

            var picked = _dialogService.PickSaveZipFile("エクスポート先 ZIP ファイルを指定", fileName, initDir);
            if (!string.IsNullOrWhiteSpace(picked))
            {
                ExportOutputPath = picked;
            }
        }
        else
        {
            var picked = _dialogService.PickFolder("エクスポート先フォルダを選択", ExportOutputPath);
            if (!string.IsNullOrWhiteSpace(picked))
            {
                ExportOutputPath = picked;
            }
        }
    }

    private async Task RunExportAsync()
    {
        var selected = GetSelectedExportItems();
        if (selected.Count == 0)
        {
            _dialogService.ShowWarning("未選択", "エクスポートする項目を1つ以上選択してください。");
            return;
        }

        if (string.IsNullOrWhiteSpace(ExportOutputPath))
        {
            _dialogService.ShowWarning("出力先未指定", "エクスポート先のパスを指定してください。");
            return;
        }

        // 機密情報を含む項目が選択されている場合は事前確認
        var sensitiveItems = selected.Where(x => x.Sensitivity == SensitivityLevel.CautionSecrets).ToList();
        if (sensitiveItems.Count > 0)
        {
            var names = string.Join("\n・", sensitiveItems.Select(x => x.DisplayName));
            var ok = _dialogService.Confirm(
                "機密情報の可能性の確認",
                $"以下の項目には API キーや認証設定が含まれる可能性があります:\n・{names}\n\nパッケージの共有・持ち運び先にご注意ください。続行しますか？");
            if (!ok)
            {
                return;
            }
        }

        IsBusy = true;
        ProgressValue = 0;
        StatusMessage = "エクスポートを開始しています...";
        _operationCts = new CancellationTokenSource();

        var progress = new Progress<OperationProgress>(p =>
        {
            ProgressValue = p.Total > 0 ? (double)p.Current / p.Total * 100.0 : 0;
            StatusMessage = $"{p.Message} ({p.Current}/{p.Total})";
        });

        try
        {
            OperationResult result = ExportAsZip
                ? await _packageService.ExportToZipAsync(
                    GeminiRootPath, selected, ExportOutputPath, progress, _operationCts.Token)
                : await _packageService.ExportToFolderAsync(
                    GeminiRootPath, selected, ExportOutputPath, progress, _operationCts.Token);

            if (result.WasCanceled)
            {
                StatusMessage = "エクスポートがキャンセルされました。";
                return;
            }

            if (result.Succeeded)
            {
                ProgressValue = 100;
                StatusMessage = $"エクスポート完了: {result.CopiedItems.Count} 項目を出力しました。";
                _dialogService.ShowInfo(
                    "エクスポート完了",
                    $"設定パッケージを作成しました。\n\n出力先: {result.OutputPath}\nコピー済み: {result.CopiedItems.Count} 項目\nスキップ: {result.SkippedItems.Count} 項目");
            }
            else
            {
                StatusMessage = $"エクスポート失敗: {result.ErrorMessage}";
                _dialogService.ShowError("エクスポート失敗", result.ErrorMessage ?? "不明なエラーが発生しました。");
            }
        }
        finally
        {
            _operationCts?.Dispose();
            _operationCts = null;
            IsBusy = false;
        }
    }

    private async Task BrowseImportZipAsync()
    {
        var initDir = Path.GetDirectoryName(ImportPackagePath);
        var picked = _dialogService.PickOpenZipFile("移行パッケージ (ZIP) を選択", initDir);
        if (!string.IsNullOrWhiteSpace(picked))
        {
            await LoadImportPackageAsync(picked);
        }
    }

    private async Task BrowseImportFolderAsync()
    {
        var picked = _dialogService.PickFolder("移行パッケージフォルダを選択", ImportPackagePath);
        if (!string.IsNullOrWhiteSpace(picked))
        {
            await LoadImportPackageAsync(picked);
        }
    }

    private async Task LoadImportPackageAsync(string packagePath)
    {
        IsBusy = true;
        ProgressValue = 0;
        StatusMessage = "移行パッケージを読み込んでいます...";
        _operationCts = new CancellationTokenSource();

        try
        {
            var inspected = await _packageService.InspectPackageAsync(packagePath, _operationCts.Token);
            ImportPackagePath = packagePath;

            if (inspected.HasManifest && inspected.Manifest != null)
            {
                var createdLocal = inspected.Manifest.CreatedAtUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm");
                ImportPackageInfo =
                    $"作成元PC: {inspected.Manifest.SourceMachineName} / 作成日時: {createdLocal} / 収録項目: {inspected.Items.Count} 件";
            }
            else
            {
                ImportPackageInfo = $"マニフェストなし（自動検出モード） / 検出項目: {inspected.Items.Count} 件";
            }

            ImportCategories.Clear();
            foreach (var group in inspected.Items.GroupBy(x => x.Category)
                         .OrderBy(g => ConfigCategoryMetadata.GetSortOrder(g.Key)))
            {
                var catNode = new CategoryNodeViewModel(group.Key, OnImportSelectionChanged);
                foreach (var item in group)
                {
                    catNode.AddChild(new ItemNodeViewModel(item, catNode, initialChecked: true, OnImportSelectionChanged));
                }

                ImportCategories.Add(catNode);
            }

            await RefreshImportConflictsAsync();
            OnImportSelectionChanged();
            ProgressValue = 100;
            StatusMessage = $"パッケージ読み込み完了: {inspected.Items.Count} 項目";
        }
        catch (OperationCanceledException)
        {
            StatusMessage = "パッケージ読み込みがキャンセルされました。";
        }
        catch (Exception ex)
        {
            _logSink.Error($"パッケージ読み込みエラー ({packagePath})", ex);
            StatusMessage = $"読み込みエラー: {ex.Message}";
            _dialogService.ShowError("パッケージ読み込みエラー", $"パッケージを読み込めませんでした。\n{ex.Message}");
        }
        finally
        {
            _operationCts?.Dispose();
            _operationCts = null;
            IsBusy = false;
        }
    }

    private async Task RefreshImportConflictsAsync()
    {
        var allNodes = ImportCategories.SelectMany(c => c.Children).ToList();
        if (allNodes.Count == 0)
        {
            return;
        }

        var conflicts = await _packageService.DetectConflictsAsync(
            GeminiRootPath,
            allNodes.Select(n => n.Item).ToList());

        var conflictMap = conflicts.ToDictionary(c => c.ItemId, c => c.ExistsAtTarget, StringComparer.OrdinalIgnoreCase);
        foreach (var node in allNodes)
        {
            node.HasConflict = conflictMap.TryGetValue(node.Item.Id, out var exists) && exists;
        }

        OnPropertyChanged(nameof(ImportSelectionSummary));
    }

    private void OnImportSelectionChanged()
    {
        OnPropertyChanged(nameof(ImportSelectionSummary));
        RunImportCommand.RaiseCanExecuteChanged();
    }

    private void SetAllImportSelection(bool isChecked)
    {
        foreach (var cat in ImportCategories)
        {
            foreach (var child in cat.Children)
            {
                child.SetCheckedSilent(isChecked);
            }

            cat.SyncCheckStateFromChildren();
        }

        OnImportSelectionChanged();
    }

    private void SelectNonConflictingImport()
    {
        foreach (var cat in ImportCategories)
        {
            foreach (var child in cat.Children)
            {
                child.SetCheckedSilent(!child.HasConflict);
            }

            cat.SyncCheckStateFromChildren();
        }

        OnImportSelectionChanged();
    }

    private List<MigrationItem> GetSelectedImportItems()
    {
        return ImportCategories
            .SelectMany(c => c.Children)
            .Where(n => n.IsChecked)
            .Select(n => n.Item)
            .ToList();
    }

    private async Task RunImportAsync()
    {
        var selectedNodes = ImportCategories
            .SelectMany(c => c.Children)
            .Where(n => n.IsChecked)
            .ToList();

        if (selectedNodes.Count == 0)
        {
            _dialogService.ShowWarning("未選択", "インポートする項目を1つ以上選択してください。");
            return;
        }

        int conflictCount = selectedNodes.Count(n => n.HasConflict);
        var policyText = ConflictPolicyOptions.First(o => o.Policy == SelectedConflictPolicy).Label;
        var confirmMessage =
            $"移行先: {GeminiRootPath}\n対象項目: {selectedNodes.Count} 件（うち既存と競合: {conflictCount} 件）\n衝突時の動作: {policyText}\n\nインポートを実行しますか？";

        if (!_dialogService.Confirm("インポート確認", confirmMessage))
        {
            return;
        }

        IsBusy = true;
        ProgressValue = 0;
        StatusMessage = "インポートを実行中...";
        _operationCts = new CancellationTokenSource();

        var progress = new Progress<OperationProgress>(p =>
        {
            ProgressValue = p.Total > 0 ? (double)p.Current / p.Total * 100.0 : 0;
            StatusMessage = $"{p.Message} ({p.Current}/{p.Total})";
        });

        try
        {
            var result = await _packageService.ImportFromPackageAsync(
                ImportPackagePath,
                GeminiRootPath,
                selectedNodes.Select(n => n.Item).ToList(),
                SelectedConflictPolicy,
                progress,
                _operationCts.Token);

            if (result.WasCanceled)
            {
                StatusMessage = "インポートがキャンセルされました。";
                return;
            }

            await RefreshImportConflictsAsync();

            var summary = new StringBuilder();
            summary.AppendLine($"インポート先: {result.OutputPath}");
            summary.AppendLine($"復元済み: {result.CopiedItems.Count} 項目");
            summary.AppendLine($"スキップ: {result.SkippedItems.Count} 項目");
            if (result.FailedItems.Count > 0)
            {
                summary.AppendLine($"失敗: {result.FailedItems.Count} 項目");
            }

            if (!string.IsNullOrWhiteSpace(result.BackupDirectoryPath))
            {
                summary.AppendLine();
                summary.AppendLine($"既存ファイルのバックアップ先:\n{result.BackupDirectoryPath}");
            }

            if (result.Succeeded)
            {
                ProgressValue = 100;
                StatusMessage = $"インポート完了: {result.CopiedItems.Count} 項目を復元しました。";
                _dialogService.ShowInfo("インポート完了", summary.ToString());
                // エクスポートタブ側も最新状態に更新
                await ScanExportItemsAsync();
            }
            else
            {
                StatusMessage = $"インポート一部失敗: {result.ErrorMessage}";
                _dialogService.ShowWarning("インポート結果（一部エラー）", summary.ToString());
            }
        }
        finally
        {
            _operationCts?.Dispose();
            _operationCts = null;
            IsBusy = false;
        }
    }

    private void ChangeGeminiRoot()
    {
        var picked = _dialogService.PickFolder(".gemini フォルダを選択", GeminiRootPath);
        if (!string.IsNullOrWhiteSpace(picked))
        {
            GeminiRootPath = picked;
            _ = ScanExportItemsAsync();
        }
    }

    private async Task ResetGeminiRootAsync()
    {
        GeminiRootPath = GeminiPathResolver.GetDefaultGeminiRootPath();
        await ScanExportItemsAsync();
    }

    private void CancelCurrentOperation()
    {
        _operationCts?.Cancel();
        StatusMessage = "キャンセル要求を送信しました...";
    }

    private void OpenLogFolder()
    {
        try
        {
            var dir = Path.GetDirectoryName(_logSink.LogFilePath);
            if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir))
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = dir,
                    UseShellExecute = true
                });
            }
        }
        catch (Exception ex)
        {
            _dialogService.ShowError("フォルダ起動エラー", ex.Message);
        }
    }

    private void AdjustExportPathExtension()
    {
        if (string.IsNullOrWhiteSpace(ExportOutputPath))
        {
            ExportOutputPath = BuildDefaultExportPath(ExportAsZip);
            return;
        }

        if (ExportAsZip && !ExportOutputPath.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
        {
            ExportOutputPath = ExportOutputPath.TrimEnd('\\', '/') + ".zip";
        }
        else if (!ExportAsZip && ExportOutputPath.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
        {
            ExportOutputPath = ExportOutputPath[..^4];
        }
    }

    private static string BuildDefaultExportPath(bool asZip)
    {
        var desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        var stamp = DateTime.Now.ToString("yyyyMMdd_HHmm");
        return asZip
            ? Path.Combine(desktop, $"AntigravityConfig_{stamp}.zip")
            : Path.Combine(desktop, $"AntigravityConfig_{stamp}");
    }

    private void RaiseAllCanExecuteChanged()
    {
        ChangeGeminiRootCommand.RaiseCanExecuteChanged();
        ResetGeminiRootCommand.RaiseCanExecuteChanged();
        RescanCommand.RaiseCanExecuteChanged();
        SelectRecommendedExportCommand.RaiseCanExecuteChanged();
        SelectAllExportCommand.RaiseCanExecuteChanged();
        DeselectAllExportCommand.RaiseCanExecuteChanged();
        BrowseExportOutputCommand.RaiseCanExecuteChanged();
        RunExportCommand.RaiseCanExecuteChanged();
        BrowseImportZipCommand.RaiseCanExecuteChanged();
        BrowseImportFolderCommand.RaiseCanExecuteChanged();
        SelectAllImportCommand.RaiseCanExecuteChanged();
        DeselectAllImportCommand.RaiseCanExecuteChanged();
        SelectNonConflictingImportCommand.RaiseCanExecuteChanged();
        RunImportCommand.RaiseCanExecuteChanged();
        CancelOperationCommand.RaiseCanExecuteChanged();
    }
}

public sealed record ConflictPolicyOption(ConflictPolicy Policy, string Label);
