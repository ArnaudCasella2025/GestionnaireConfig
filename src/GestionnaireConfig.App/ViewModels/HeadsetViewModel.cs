using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GestionnaireConfig.Core.Models;
using GestionnaireConfig.Core.Services;

namespace GestionnaireConfig.App.ViewModels;

public sealed partial class SelectableDevice : ObservableObject
{
    public SelectableDevice(AdbDevice device) { Device = device; _isSelected = device.IsReady; }
    public AdbDevice Device { get; }
    [ObservableProperty] private bool _isSelected;
}

public sealed partial class HeadsetViewModel : ObservableObject
{
    private readonly IAdbClient _adb;

    public HeadsetViewModel(IAdbClient adb, Profile profile, AppSettings settings)
    {
        _adb = adb;
        var build = settings.FindBuild(profile.Experience, profile.BuildVersion);
        BuildInfo = build is null
            ? $"⚠ Aucun build « {profile.BuildVersion} » trouvé pour {profile.Experience} dans les paramètres."
            : $"{profile.Experience} — build {build.Version}\n{build.ApkPath}";
        HasBuild = build is not null;
    }

    public string BuildInfo { get; }
    public bool HasBuild { get; }
    public ObservableCollection<SelectableDevice> Devices { get; } = new();

    [ObservableProperty] private string _status = "";
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RefreshCommand), nameof(InstallCommand))]
    private bool _isLoading;

    /// <summary>Casques choisis (null ou vide = étape ignorée).</summary>
    public List<AdbDevice>? Result { get; private set; }
    public event Action? RequestClose;

    [RelayCommand(CanExecute = nameof(CanRefresh))]
    public async Task Refresh()
    {
        IsLoading = true;
        Status = "Recherche des casques…";
        try
        {
            var previous = Devices.Where(d => !d.IsSelected).Select(d => d.Device.Serial).ToHashSet();
            var list = await Task.Run(() => _adb.GetDevicesAsync());
            Devices.Clear();
            foreach (var d in list)
            {
                var sd = new SelectableDevice(d);
                if (previous.Contains(d.Serial)) sd.IsSelected = false;
                sd.PropertyChanged += (_, _) => InstallCommand.NotifyCanExecuteChanged();
                Devices.Add(sd);
            }
            Status = list.Count == 0 ? "Aucun casque détecté. Branchez un casque puis cliquez sur Réactualiser."
                : $"{list.Count} casque(s) détecté(s), {list.Count(d => d.IsReady)} prêt(s).";
        }
        catch (Exception ex)
        {
            Status = "Erreur ADB : " + ex.Message;
        }
        finally
        {
            IsLoading = false;
            InstallCommand.NotifyCanExecuteChanged();
        }
    }
    private bool CanRefresh() => !IsLoading;

    [RelayCommand(CanExecute = nameof(CanInstall))]
    private void Install()
    {
        Result = Devices.Where(d => d.IsSelected && d.Device.IsReady).Select(d => d.Device).ToList();
        RequestClose?.Invoke();
    }
    private bool CanInstall() => !IsLoading && HasBuild && Devices.Any(d => d.IsSelected && d.Device.IsReady);

    [RelayCommand]
    private void Skip()
    {
        Result = null;
        RequestClose?.Invoke();
    }

    [RelayCommand]
    private void SelectAll()
    {
        var all = Devices.Where(d => d.Device.IsReady).All(d => d.IsSelected);
        foreach (var d in Devices.Where(d => d.Device.IsReady)) d.IsSelected = !all;
    }
}
