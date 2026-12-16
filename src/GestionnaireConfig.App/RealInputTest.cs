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

    public const string NewRowPath = @"G:\Drive partagés\Lucid Realities\UCA [2026]\04_Build\Monitoring\2.0.3";

    private static List<string>? Info;

    public static void Run(MainViewModel vm, SettingsStore store, List<string> errors, List<string> info)
    {
        Info = info;
        // 1re ouverture : saisie dans une ligne existante + ajout d'une ligne, puis OK
        RunDialog(vm, () => FirstOpening(errors, info), errors);
        var disk = Json.Load<AppSettings>(store.SettingsPath).Monitoring.Versions;
        info.Add($"Après OK, sur disque : {string.Join(" | ", disk.Select(v => $"{v.Version}='{v.DriveFolder}'"))}");
        if (disk.Count < 2 || disk[1].DriveFolder != TypedPath)
            errors.Add("Échec : chemin saisi au clavier absent de settings.json après OK");
        if (disk.Count < 3 || disk[2].Version != "2.0.3" || disk[2].DriveFolder != NewRowPath)
            errors.Add("Échec : ligne ajoutée (version + chemin) absente de settings.json après OK");

        // 2e ouverture : les chemins doivent être affichés ; on ressort par OK sans rien toucher
        RunDialog(vm, () => SecondOpening(errors, info), errors);
        disk = Json.Load<AppSettings>(store.SettingsPath).Monitoring.Versions;
        info.Add($"Après 2e OK, sur disque : {string.Join(" | ", disk.Select(v => $"{v.Version}='{v.DriveFolder}'"))}");
        if (disk.Count < 3 || disk[1].DriveFolder != TypedPath || disk[2].DriveFolder != NewRowPath)
            errors.Add("Échec : chemins perdus après réouverture des paramètres puis OK");
    }

    private static void RunDialog(MainViewModel vm, Func<Task> script, List<string> errors)
    {
        Task? task = null;
        Application.Current.Dispatcher.BeginInvoke(() => task = script());
        vm.OpenSettingsCommand.Execute(null);   // ShowDialog : le script pilote la fenêtre pendant ce temps
        var frame = new DispatcherFrame();
        if (task is { IsCompleted: false })
        {
            task.ContinueWith(_ => frame.Continue = false, TaskScheduler.FromCurrentSynchronizationContext());
            Dispatcher.PushFrame(frame);
        }
    }

    private static async Task<(SettingsWindow, TabControl)?> OpenMonitoringTab(List<string> errors)
    {
        SettingsWindow? sw = null;
        for (var i = 0; i < 50 && sw is null; i++)
        {
            await Task.Delay(100);
            sw = Application.Current.Windows.OfType<SettingsWindow>().FirstOrDefault(w => w.IsLoaded);
        }
        if (sw is null) { errors.Add("Échec : fenêtre Paramètres non ouverte"); return null; }
        sw.Activate();
        SetForegroundWindow(new WindowInteropHelper(sw).Handle);
        await Task.Delay(300);
        var tabs = Find<TabControl>(sw).First();
        // clic souris sur l'onglet, comme l'utilisateur
        Click(tabs.Items.Cast<TabItem>().First(t => (t.Header as string) == "Monitoring"));
        await Task.Delay(600);
        return (sw, tabs);
    }

    private static TextBox PathCell(TabControl tabs, int row) =>
        Find<TextBox>(Find<PathBox>(Find<DataGrid>(tabs).First()).ElementAt(row)).First();

    private static TextBox VersionCell(TabControl tabs, int row) =>
        Find<TextBox>(Find<DataGrid>(tabs).First()).Where(t => Find<PathBox>(t).Any() == false && !IsInPathBox(t)).ElementAt(row * 2);

    private static bool IsInPathBox(DependencyObject d)
    {
        for (var p = VisualTreeHelper.GetParent(d); p is not null; p = VisualTreeHelper.GetParent(p))
            if (p is PathBox) return true;
        return false;
    }

    private static async Task TypeInto(Func<TextBox> cell, string text)
    {
        Click(cell()); await Task.Delay(400);
        Click(cell()); await Task.Delay(400);
        Keys(0x11, 0x41); await Task.Delay(150);   // Ctrl+A
        TypeText(text); await Task.Delay(600);
    }

    private static async Task ClickOk(SettingsWindow sw, List<string> errors)
    {
        // jusqu'à 3 clics : un clic simulé peut se perdre sur le runner CI (fenêtre pas encore au premier plan)
        Find<Button>(sw).First(b => (b.Content as string) == "Annuler").Click += (_, _) => Info?.Add("Diagnostic : c'est Annuler qui a reçu le clic");
        sw.PreviewKeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Escape) Info?.Add("Diagnostic : touche Échap reçue"); };
        sw.Closed += (_, _) => Info?.Add($"Diagnostic : fenêtre fermée, DialogResult={sw.DialogResult?.ToString() ?? "null"}");
        for (var attempt = 0; attempt < 3 && sw.IsVisible; attempt++)
        {
            sw.Activate();
            SetForegroundWindow(new WindowInteropHelper(sw).Handle);
            await Task.Delay(200);
            var ok = Find<Button>(sw).First(b => (b.Content as string) == "OK");
            var cancel = Find<Button>(sw).First(b => (b.Content as string) == "Annuler");
            var wa = SystemParameters.WorkArea;
            var okPt = ok.PointToScreen(new Point(0, 0));
            var caPt = cancel.PointToScreen(new Point(0, 0));
            Info?.Add($"Clic OK #{attempt + 1} : zone écran {wa}, fenêtre {sw.Left},{sw.Top} {sw.ActualWidth}x{sw.ActualHeight}, " +
                      $"OK écran {okPt} {ok.ActualWidth}x{ok.ActualHeight}, Annuler écran {caPt}, DPI {VisualTreeHelper.GetDpi(sw).DpiScaleX}");
            Click(ok);
            for (var i = 0; i < 20 && sw.IsVisible; i++) await Task.Delay(100);
        }
        if (sw.IsVisible) { errors.Add("Échec : le clic souris sur OK n'a pas fermé la fenêtre"); sw.DialogResult = true; }
    }

    private static async Task FirstOpening(List<string> errors, List<string> info)
    {
        SettingsWindow? sw = null;
        try
        {
            var opened = await OpenMonitoringTab(errors);
            if (opened is null) return;
            var (w, tabs) = opened.Value;
            sw = w;
            await TypeInto(() => PathCell(tabs, 1), TypedPath);
            info.Add($"Cellule ligne 2 après saisie : '{PathCell(tabs, 1).Text}'");

            Click(Find<Button>(tabs).First(b => (b.Content as string) == "Ajouter une version"));
            await Task.Delay(600);
            await TypeInto(() => VersionCell(tabs, 2), "2.0.3");
            await TypeInto(() => PathCell(tabs, 2), NewRowPath);
            info.Add($"Nouvelle ligne après saisie : version '{VersionCell(tabs, 2).Text}', chemin '{PathCell(tabs, 2).Text}'");
            await ClickOk(sw, errors);
        }
        catch (Exception ex)
        {
            errors.Add("Exception (1re ouverture) : " + ex);
            if (sw is { IsVisible: true }) sw.DialogResult = false;
        }
    }

    private static async Task SecondOpening(List<string> errors, List<string> info)
    {
        SettingsWindow? sw = null;
        try
        {
            var opened = await OpenMonitoringTab(errors);
            if (opened is null) return;
            var (w, tabs) = opened.Value;
            sw = w;
            var shown1 = PathCell(tabs, 1).Text;
            var shown2 = PathCell(tabs, 2).Text;
            info.Add($"Réouverture, affiché : ligne 2 = '{shown1}', ligne 3 = '{shown2}'");
            if (shown1 != TypedPath) errors.Add($"Échec : à la réouverture, chemin ligne 2 affiché vide/faux ('{shown1}')");
            if (shown2 != NewRowPath) errors.Add($"Échec : à la réouverture, chemin ligne ajoutée affiché vide/faux ('{shown2}')");
            await ClickOk(sw, errors);
        }
        catch (Exception ex)
        {
            errors.Add("Exception (2e ouverture) : " + ex);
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
