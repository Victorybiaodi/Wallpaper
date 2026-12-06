using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WallpaperApp.Models;

namespace WallpaperApp.ViewModels;

/// <summary>
/// 单套来源配置的 ViewModel：来源、密钥、级别（含全选/半选）、Tag 增删、尺寸。
/// </summary>
public sealed partial class SourceConfigViewModel : ViewModelBase
{
    private bool _suppressAllSync;
    private bool _loading;

    /// <summary>任一来源字段变化时通知所属页面标记「待保存」。</summary>
    public event Action? Changed;

    [ObservableProperty] private SourceKind kind = SourceKind.Wallhaven;
    [ObservableProperty] private string apiKey = string.Empty;
    [ObservableProperty] private bool puritySafe;
    [ObservableProperty] private bool puritySketchy;
    [ObservableProperty] private bool purityNsfw;
    [ObservableProperty] private string newTag = string.Empty;
    [ObservableProperty] private string atLeast = "1920x1080";

    /// <summary>可增删的 Tag ID 集合。</summary>
    public ObservableCollection<string> TagIds { get; } = new();

    /// <summary>全选复选框状态：null 表示半选态。</summary>
    public bool? PurityAll
    {
        get
        {
            if (PuritySafe && PuritySketchy && PurityNsfw) return true;
            if (!PuritySafe && !PuritySketchy && !PurityNsfw) return false;
            return null;
        }
        set
        {
            if (_suppressAllSync) return;
            // 半选态（null）是三个子项的派生显示状态，不能反向清空子项。
            // 来源切换折叠/展开时三态 CheckBox 会写入 null，若按 false 处理会把用户已选级别清零。
            if (value is null)
            {
                OnPropertyChanged(nameof(PurityAll));
                return;
            }

            _suppressAllSync = true;
            var flag = value.Value;
            PuritySafe = flag;
            PuritySketchy = flag;
            PurityNsfw = flag;
            _suppressAllSync = false;
            OnPropertyChanged(nameof(PurityAll));
            OnPropertyChanged(nameof(PurityHint));
        }
    }

    /// <summary>级别提示：未勾选时给出「默认安全(SFW)」语义。</summary>
    public string PurityHint =>
        PuritySafe || PuritySketchy || PurityNsfw
            ? "已选择相应级别"
            : "未勾选时默认仅使用安全（SFW）";

    // 三个级别任一变化时，同步全选态与提示
    partial void OnPuritySafeChanged(bool value) { SyncPurityState(); MarkChanged(); }
    partial void OnPuritySketchyChanged(bool value) { SyncPurityState(); MarkChanged(); }
    partial void OnPurityNsfwChanged(bool value) { SyncPurityState(); MarkChanged(); }

    partial void OnKindChanged(SourceKind value) => MarkChanged();
    partial void OnApiKeyChanged(string value) => MarkChanged();
    partial void OnAtLeastChanged(string value) => MarkChanged();

    private void MarkChanged()
    {
        if (!_loading) Changed?.Invoke();
    }

    private void SyncPurityState()
    {
        OnPropertyChanged(nameof(PurityAll));
        OnPropertyChanged(nameof(PurityHint));
    }

    /// <summary>添加 Tag（去重、去空）。</summary>
    [RelayCommand]
    private void AddTag()
    {
        var tag = NewTag?.Trim() ?? string.Empty;
        if (tag.Length == 0) return;
        if (!TagIds.Any(t => string.Equals(t, tag, StringComparison.OrdinalIgnoreCase)))
        {
            TagIds.Add(tag);
        }
        NewTag = string.Empty;
    }

    /// <summary>删除 Tag（XAML 通过 CommandParameter 传入 tag）。</summary>
    [RelayCommand]
    private void RemoveTag(string tag)
    {
        if (string.IsNullOrEmpty(tag)) return;
        var existing = TagIds.FirstOrDefault(t => string.Equals(t, tag, StringComparison.OrdinalIgnoreCase));
        if (existing is not null) TagIds.Remove(existing);
    }

    public SourceConfigViewModel()
    {
        TagIds.CollectionChanged += (_, _) => MarkChanged();
    }

    /// <summary>从模型加载（加载过程不触发待保存状态）。</summary>
    public void Load(SourceConfig model)
    {
        _loading = true;
        try
        {
            Kind = model.Kind;
            ApiKey = model.ApiKey;
            PuritySafe = model.Purity.Any(p => p == nameof(PurityLevel.Safe));
            PuritySketchy = model.Purity.Any(p => p == nameof(PurityLevel.Sketchy));
            PurityNsfw = model.Purity.Any(p => p == nameof(PurityLevel.Nsfw));
            AtLeast = string.IsNullOrWhiteSpace(model.AtLeast) ? "1920x1080" : NormalizeSize(model.AtLeast);
            TagIds.Clear();
            foreach (var tag in model.TagIds.Where(t => !string.IsNullOrWhiteSpace(t)))
            {
                TagIds.Add(tag);
            }
            OnPropertyChanged(nameof(PurityAll));
            OnPropertyChanged(nameof(PurityHint));
        }
        finally
        {
            _loading = false;
        }
    }

    /// <summary>导出为模型（密钥保留运行时明文，由 ConfigService 加密落盘）。</summary>
    public SourceConfig ToModel()
    {
        var purity = new List<string>();
        if (PuritySafe) purity.Add(nameof(PurityLevel.Safe));
        if (PuritySketchy) purity.Add(nameof(PurityLevel.Sketchy));
        if (PurityNsfw) purity.Add(nameof(PurityLevel.Nsfw));

        return new SourceConfig
        {
            Kind = Kind,
            ApiKey = ApiKey,
            Purity = purity,
            TagIds = TagIds.ToList(),
            AtLeast = NormalizeSize(AtLeast),
            Ratios = "16x9,16x10,3x2,4x3,5x4,21x9"
        };
    }

    private static string NormalizeSize(string size) => size.Replace('×', 'x');
}
