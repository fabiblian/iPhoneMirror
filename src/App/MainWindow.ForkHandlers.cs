using System.Windows;
using IPhoneMirror.App.Localization;
using IPhoneMirror.App.Windows;

namespace IPhoneMirror.App;

// Fork handlers that upstream's version of MainWindow no longer carries:
// the footer version button and clearing Bluetooth bindings in the settings.
public partial class MainWindow
{
    private DateTime _lastVersionClickUtc;
    private int _versionClickCount;

    private void OnVersionClick(object sender, RoutedEventArgs e)
    {
        var now = DateTime.UtcNow;
        if ((now - _lastVersionClickUtc).TotalSeconds > 2) _versionClickCount = 0;
        _lastVersionClickUtc = now;
        if (++_versionClickCount < 5) return;
        _versionClickCount = 0;
        _viewModel.EnableAdvancedMode();
        _viewModel.AddUiLog(LocalizationService.Get("AdvancedModeEnabled"));
        OpenDeveloperTools();
    }

    private async void OnClearBluetoothBindingsClick(object sender, RoutedEventArgs e)
    {
        if (!AppPromptWindow.Confirm(
                LocalizationService.Get("ClearBluetoothBindingsTitle"),
                LocalizationService.Get("ClearBluetoothBindingsBody")))
            return;
        if (!await _viewModel.ClearBluetoothControlBindingsAsync())
            AppPromptWindow.Inform(
                LocalizationService.Get("ClearBluetoothBindingsTitle"),
                LocalizationService.Get("ClearBluetoothBindingsFailed"));
    }
}
