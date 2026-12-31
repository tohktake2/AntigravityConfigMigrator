using System.Collections.ObjectModel;
using AntigravityConfigMigrator.Core.Models;

namespace AntigravityConfigMigrator.App.ViewModels;

/// <summary>
/// ツリービューのカテゴリ親ノード（3状態チェックボックス対応）。
/// </summary>
public sealed class CategoryNodeViewModel : ObservableObject
{
    private bool? _isChecked;
    private bool _isExpanded = true;
    private bool _isUpdatingFromChildren;
    private readonly Action _onSelectionChanged;

    public CategoryNodeViewModel(ConfigItemCategory category, Action onSelectionChanged)
    {
        Category = category;
        DisplayName = ConfigCategoryMetadata.GetDisplayName(category);
        _onSelectionChanged = onSelectionChanged;
    }

    public ConfigItemCategory Category { get; }

    public string DisplayName { get; }

    public ObservableCollection<ItemNodeViewModel> Children { get; } = new();

    public string HeaderSummary => $"{DisplayName} ({Children.Count(c => c.IsChecked)}/{Children.Count})";

    public bool IsExpanded
    {
        get => _isExpanded;
        set => SetProperty(ref _isExpanded, value);
    }

    public bool? IsChecked
    {
        get => _isChecked;
        set
        {
            if (SetProperty(ref _isChecked, value) && !_isUpdatingFromChildren)
            {
                bool target = value ?? false;
                foreach (var child in Children)
                {
                    child.SetCheckedSilent(target);
                }

                OnPropertyChanged(nameof(HeaderSummary));
                _onSelectionChanged();
            }
        }
    }

    public void AddChild(ItemNodeViewModel child)
    {
        Children.Add(child);
        SyncCheckStateFromChildren();
    }

    public void SyncCheckStateFromChildren()
    {
        _isUpdatingFromChildren = true;
        try
        {
            int checkedCount = Children.Count(c => c.IsChecked);
            if (checkedCount == 0)
            {
                IsChecked = false;
            }
            else if (checkedCount == Children.Count)
            {
                IsChecked = true;
            }
            else
            {
                IsChecked = null;
            }

            OnPropertyChanged(nameof(HeaderSummary));
        }
        finally
        {
            _isUpdatingFromChildren = false;
        }
    }
}

/// <summary>
/// ツリービューの個別設定項目ノード。
/// </summary>
public sealed class ItemNodeViewModel : ObservableObject
{
    private bool _isChecked;
    private bool _hasConflict;
    private readonly CategoryNodeViewModel _parent;
    private readonly Action _onSelectionChanged;

    public ItemNodeViewModel(
        MigrationItem item,
        CategoryNodeViewModel parent,
        bool initialChecked,
        Action onSelectionChanged)
    {
        Item = item;
        _parent = parent;
        _isChecked = initialChecked;
        _onSelectionChanged = onSelectionChanged;
    }

    public MigrationItem Item { get; }

    public string DisplayName => Item.DisplayName;

    public string RelativePath => Item.RelativePath;

    public string Description => Item.Description;

    public string WarningMessage => Item.WarningMessage;

    public bool HasWarning => Item.Sensitivity != SensitivityLevel.Normal;

    public string SensitivityBadge => Item.Sensitivity switch
    {
        SensitivityLevel.CautionSecrets => "機密注意",
        SensitivityLevel.CautionPathOrEnv => "環境依存注意",
        _ => string.Empty
    };

    public string SizeSummary => Item.IsDirectory
        ? $"{Item.FileCount} ファイル / {FormatBytes(Item.TotalSizeBytes)}"
        : FormatBytes(Item.TotalSizeBytes);

    public string LastModifiedText => Item.LastModifiedUtc == default
        ? "-"
        : Item.LastModifiedUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm");

    public bool HasConflict
    {
        get => _hasConflict;
        set
        {
            if (SetProperty(ref _hasConflict, value))
            {
                OnPropertyChanged(nameof(ConflictBadge));
            }
        }
    }

    public string ConflictBadge => HasConflict ? "既存あり" : string.Empty;

    public bool IsChecked
    {
        get => _isChecked;
        set
        {
            if (SetProperty(ref _isChecked, value))
            {
                _parent.SyncCheckStateFromChildren();
                _onSelectionChanged();
            }
        }
    }

    public void SetCheckedSilent(bool value)
    {
        SetProperty(ref _isChecked, value, nameof(IsChecked));
    }

    public static string FormatBytes(long bytes)
    {
        if (bytes < 1024) return $"{bytes} B";
        if (bytes < 1024 * 1024) return $"{bytes / 1024.0:F1} KB";
        return $"{bytes / (1024.0 * 1024.0):F2} MB";
    }
}
