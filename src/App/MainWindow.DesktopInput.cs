using System.Windows.Input;
using IPhoneMirror.App.Controls;
using IPhoneMirror.App.Services;

namespace IPhoneMirror.App;

public partial class MainWindow
{
    private Action<MappedKey, bool> _keyboardReplay = ReplayKeyboardEvent;
    private async Task SendIphoneSearchAsync(DirectKeyboardRoute route, Func<bool> canSend)
    {
        var gate = KeyboardSessionGate(route);
        await _systemShortcutGate.WaitAsync();
        var gateHeld = false;
        var pressed = false;
        try
        {
            await gate.WaitAsync();
            gateHeld = true;
            if (!canSend() || !route.IsCurrent()) return;
            _directKeyboardRoute = route;
            pressed = true;
            // Apple's external-keyboard Search shortcut is Command-Space.
            // USB carries modifiers as usages; Bluetooth has a modifier byte.
            var commandOnly = route.Transport == "BluetoothDirect" ? Array.Empty<byte>() : [(byte)0xE3];
            await route.SendAsync(0x08, commandOnly, canSend);
            await Task.Delay(20);
            if (!canSend() || !route.IsCurrent()) return;
            await route.SendAsync(0x08, route.Transport == "BluetoothDirect" ? [(byte)0x2C] : [(byte)0xE3, (byte)0x2C], canSend);
            await Task.Delay(20);
            if (!canSend() || !route.IsCurrent()) return;
            await route.SendAsync(0x08, commandOnly, canSend);
        }
        finally
        {
            try
            {
                if (pressed) await route.SendAsync(0, [], null);
                if (gateHeld) await RestoreDirectKeyboardStateAsync(route, canSend);
            }
            finally { if (gateHeld) gate.Release(); _systemShortcutGate.Release(); }
        }
    }
}
