using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using GestionnaireConfig.App.Controls;
using GestionnaireConfig.App.ViewModels;
using GestionnaireConfig.App.Views;
using GestionnaireConfig.Core.Models;
using GestionnaireConfig.Core.Services;

namespace GestionnaireConfig.App;

/// <summary>
/// Scénario de bout en bout avec de VRAIES entrées souris/clavier (SendInput) :
/// Paramètres → onglet Monitoring → clics dans la cellule « Emplacement sur le drive » → frappe
/// au clavier → clic sur OK → relecture de settings.json sur le disque.
/// </summary>
public static class RealInputTest
{
    public const string TypedPath = @"G:\Drive partagés\Lucid Realities\UCA [2026]\04_Build\Monitoring\2.1.0";

    public static void Run(MainViewModel vm, SettingsStore store, List<string> errors, List<string> info)
    {
        var script = Script(errors, info);
        vm.OpenSettingsCommand.Execute(null);   // ShowDialog : le script pilote la fenêtre pendant ce temps

        var frame = new DispatcherFrame();
        var timeout = DateTime.Now.AddSeconds(30);
        script.ContinueWith(_ => frame.Continue = false, TaskScheduler.FromCurrentSynchronizationContext());
        if (!script.IsCompleted) Dispatcher.PushFrame(frame);
        if (DateTime.Now > timeout) errors.Add("Échec : scénario clavier/souris trop long");

        var inMemory = vm.Settings.Monitoring.Versions[1].DriveFolder;
        var onDisk = Json.Load<AppSettings>(store.SettingsPath).Monitoring.Versions[1].DriveFolder;
        info.Add($"Saisie réelle : en mémoire = '{inMemory}', sur disque = '{onDisk}'");
        if (onDisk != TypedPath)
            errors.Add($"Échec : chemin saisi au clavier perdu après OK (mémoire : '{inMemory}', disque : '{onDisk}')");
    }

    private static async Task Script(List<string> errors, List<string> info)
    {
        SettingsWindow? sw = null;
        try
        {
            for (var i = 0; i < 40 && sw is null; i++)
            {
                await Task.Delay(100);
                sw = Application.Current.Windows.OfType<SettingsWindow>().FirstOrDefault(w => w.IsLoaded);
            }
            if (sw is null) { errors.Add("Échec : fenêtre Paramètres non ouverte"); return; }
            sw.Activate();
            SetForegroundWindow(new WindowInteropHelper(sw).Handle);
            await Task.Delay(300);

            var tabs = Find<TabControl>(sw).First();
            tabs.SelectedIndex = tabs.Items.Cast<TabItem>().ToList().FindIndex(t => (t.Header as string) == "Monitoring");
            await Task.Delay(500);

            TextBox Cell() => Find<TextBox>(Find<PathBox>(Find<DataGrid>(tabs).First()).ElementAt(1)).First();

            // Comme un utilisateur : clic, re-clic (peut faire passer la cellule en édition), puis saisie
            Click(Cell()); await Task.Delay(400);
            Click(Cell()); await Task.Delay(400);
            Click(Cell()); await Task.Delay(300);
            Keys(0x11, 0x41);           // Ctrl+A
            await Task.Delay(150);
            TypeText(TypedPath);
            await Task.Delay(600);
            info.Add($"Texte affiché dans la cellule après saisie : '{Cell().Text}'");
            if (Cell().Text != TypedPath) info.Add("ATTENTION : la saisie clavier simulée n'a pas abouti (bureau non interactif ?)");

            var ok = Find<Button>(sw).First(b => (b.Content as string) == "OK");
            Click(ok);
            for (var i = 0; i < 30 && sw.IsVisible; i++) await Task.Delay(100);
            if (sw.IsVisible)
            {
                errors.Add("Échec : le clic souris sur OK n'a pas fermé la fenêtre");
                sw.DialogResult = true;
            }
        }
        catch (Exception ex)
        {
            errors.Add("Exception (scénario réel) : " + ex);
            if (sw is { IsVisible: true }) sw.DialogResult = false;
        }
    }

    private static IEnumerable<T> Find<T>(DependencyObject parent) where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var c = VisualTreeHelper.GetChild(parent, i);
            if (c is T t) yield return t;
            foreach (var r in Find<T>(c)) yield return r;
        }
    }

    // ---- Entrées Win32 ----
    [DllImport("user32.dll")] private static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern void mouse_event(uint flags, uint dx, uint dy, uint data, UIntPtr extra);
    [DllImport("user32.dll")] private static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);
    [DllImport("user32.dll", SetLastError = true)] private static extern uint SendInput(uint n, INPUT[] inputs, int size);

    [StructLayout(LayoutKind.Sequential)] private struct INPUT { public uint type; public InputUnion u; }
    [StructLayout(LayoutKind.Explicit)] private struct InputUnion { [FieldOffset(0)] public MOUSEINPUT mi; [FieldOffset(0)] public KEYBDINPUT ki; }
    [StructLayout(LayoutKind.Sequential)] private struct MOUSEINPUT { public int dx, dy; public uint mouseData, dwFlags, time; public IntPtr extra; }
    [StructLayout(LayoutKind.Sequential)] private struct KEYBDINPUT { public ushort wVk, wScan; public uint dwFlags, time; public IntPtr extra; }

    private static void Click(FrameworkElement el)
    {
        var p = el.PointToScreen(new Point(Math.Min(20, el.ActualWidth / 2), el.ActualHeight / 2));
        SetCursorPos((int)p.X, (int)p.Y);
        mouse_event(0x0002, 0, 0, 0, UIntPtr.Zero);  // gauche enfoncé
        mouse_event(0x0004, 0, 0, 0, UIntPtr.Zero);  // gauche relâché
    }

    private static void Keys(byte modifier, byte key)
    {
        keybd_event(modifier, 0, 0, UIntPtr.Zero);
        keybd_event(key, 0, 0, UIntPtr.Zero);
        keybd_event(key, 0, 2, UIntPtr.Zero);
        keybd_event(modifier, 0, 2, UIntPtr.Zero);
    }

    private static void TypeText(string text)
    {
        var inputs = new List<INPUT>();
        foreach (var c in text)
        {
            inputs.Add(new INPUT { type = 1, u = new InputUnion { ki = new KEYBDINPUT { wScan = c, dwFlags = 0x0004 } } });          // KEYEVENTF_UNICODE
            inputs.Add(new INPUT { type = 1, u = new InputUnion { ki = new KEYBDINPUT { wScan = c, dwFlags = 0x0004 | 0x0002 } } }); // + KEYUP
        }
        SendInput((uint)inputs.Count, inputs.ToArray(), Marshal.SizeOf<INPUT>());
    }
}
