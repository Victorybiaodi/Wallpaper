using System.Windows;
using System.Windows.Controls;
using WallpaperApp.ViewModels;

namespace WallpaperApp.Views.Controls;

/// <summary>常规页：主题定制开关控制单/双来源块的显隐。</summary>
public partial class GeneralPage : UserControl
{
    public GeneralPage()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.OldValue is GeneralViewModel oldVm) oldVm.PropertyChanged -= Vm_PropertyChanged;
        if (e.NewValue is GeneralViewModel vm)
        {
            vm.PropertyChanged += Vm_PropertyChanged;
            UpdateSourceVisibility(vm.ThemeCustomization);
        }
    }

    private void Vm_PropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (sender is GeneralViewModel vm && e.PropertyName == nameof(GeneralViewModel.ThemeCustomization))
        {
            UpdateSourceVisibility(vm.ThemeCustomization);
        }
    }

    private void UpdateSourceVisibility(bool themeCustomization)
    {
        DualSources.Visibility = themeCustomization ? Visibility.Visible : Visibility.Collapsed;
        SingleSource.Visibility = themeCustomization ? Visibility.Collapsed : Visibility.Visible;
    }
}
