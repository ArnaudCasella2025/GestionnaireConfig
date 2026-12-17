using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using GestionnaireConfig.App.ViewModels;
using GestionnaireConfig.App.Views;
using GestionnaireConfig.Core.Models;
using GestionnaireConfig.Core.Services;

namespace GestionnaireConfig.App;

/// <summary>
/// Contrôle automatique de l'interface : ouvre chaque fenêtre et chaque onglet avec des données
/// d'exemple, échoue sur toute exception ou erreur de liaison (binding), et enregistre des captures.
/// N'utilise qu'un dossier de données temporaire : les vrais paramètres ne sont jamais touchés.
/// </summary>
public static class SmokeTest
{
    public static bool IsRunning { get; private set; }

    private sealed class BindingErrorListener(List<string> errors) : TraceListener
    {
        public override void Write(string? message) { }
        public override void WriteLine(string? message) { if (message is not null) errors.Add("Binding : " + message); }
    }

    private sealed class DemoAdb : IAdbClient
    {
        public Task<IReadOnlyList<AdbDevice>> GetDevicesAsync(CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<AdbDevice>>(
            [
                new("PA7L10MGF2080123A", "device", "Pico 4", "A8150"),
                new("PA7L10MGF2080999B", "device", "Pico 4", "A8150"),
                new("HT85G1A00123", "unauthorized", "", "")
            ]);
        public Task<bool> IsPackageInstalledAsync(string s, string p, CancellationToken ct = default) => Task.FromResult(false);
        public Task UninstallAsync(string s, string p, CancellationToken ct = default) => Task.CompletedTask;
        public Task InstallAsync(string s, string a, CancellationToken ct = default) => Task.CompletedTask;
        public Task<string> ShellAsync(string s, string c, CancellationToken ct = default) => Task.FromResult("");
        public Task<InstalledApp?> GetInstalledAppAsync(string s, string p, CancellationToken ct = default) => Task.FromResult<InstalledApp?>(null);
    }

    public static int Run(string outputFolder)
    {
        IsRunning = true;
        Application.Current.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        var errors = new List<string>();
        Directory.CreateDirectory(outputFolder);
        var data = Path.Combine(Path.GetTempPath(), "gc-smoke-" + Guid.NewGuid().ToString("N"));
        Environment.SetEnvironmentVariable(SettingsStore.DataFolderVariable, data);

        PresentationTraceSources.Refresh();
        PresentationTraceSources.DataBindingSource.Listeners.Add(new BindingErrorListener(errors));
        PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Error;
        Application.Current.DispatcherUnhandledException += (_, e) => { errors.Add("Exception : " + e.Exception); e.Handled = true; };

        try
        {
            var store = new SettingsStore();
            var settings = DemoSettings();
            store.Save(settings);
            var profile = new Profile
            {
                Name = "Salle Paris", Experience = "Space Mission", Device = DeviceType.PICO,
                VenueSourceFile = @"D:\Venues\paris.json", ConfigSourceFolder = @"D:\Configs\Paris",
                MonitoringVersion = "2.1.0", CheckInVersion = "1.4", ServerVersion = "3.0.2", BuildVersion = "1.5", DaemonVersion = "1.2"
            };
            new ProfileStore(store.ResolveProfilesFolder(settings)).Save(profile);
            new ProfileStore(store.ResolveProfilesFolder(settings)).Save(new Profile { Name = "Salle Lyon", Device = DeviceType.HTC });

            // Fenêtre principale + sélection d'un profil
            var main = new MainWindow();
            Application.Current.MainWindow = main;
            main.Show();
            var vm = (MainViewModel)main.DataContext;
            Check(vm.Profiles.Count == 2, "2 profils attendus", errors);
            vm.SelectedEntry = vm.Profiles.First(p => p.Name == "Salle Paris");
            Pump();
            Check(vm.Current?.BuildVersion == "1.5", "le Build du profil doit être conservé au chargement", errors);
            Check(!vm.IsDirty, "un profil juste chargé ne doit pas être marqué modifié", errors);
            Check(vm.BuildVersions.SequenceEqual(["1.6", "1.5"]), "builds filtrés par expérience : " + string.Join(",", vm.BuildVersions), errors);
            // Régression v1.0.4 : enregistrer ne doit pas vider le formulaire
            vm.Current!.ServerVersion = "3.1.0";
            Check(vm.IsDirty, "profil modifié", errors);
            vm.SaveCommand.Execute(null); Pump();
            Check(vm.Current is not null, "le formulaire ne doit pas être vidé après Enregistrer", errors);
            Check(vm.Current?.ServerVersion == "3.1.0" && !vm.IsDirty, "valeurs conservées et profil propre après Enregistrer", errors);
            Check(vm.SelectedEntry?.Name == "Salle Paris", "profil toujours sélectionné après Enregistrer", errors);
            vm.Current!.Name = "Salle Paris B";   // renommage + enregistrement
            vm.SaveCommand.Execute(null); Pump();
            Check(vm.Current?.Name == "Salle Paris B" && vm.SelectedEntry?.Name == "Salle Paris B" && vm.Profiles.Count == 2,
                "renommage enregistré, profil toujours affiché", errors);
            vm.Current!.Name = "Salle Paris";
            vm.Current.ServerVersion = "3.0.2";
            vm.SaveCommand.Execute(null); Pump();
            Check(vm.Current?.BuildVersion == "1.5", "profil complet après plusieurs enregistrements", errors);

            vm.Steps.Add(DeployStep.Done("Vérification des compatibilités", StepStatus.Warning, "Monitoring 2.1.0 requiert Serveur ≥ 3.1 (sélectionné : 3.0.2)."));
            vm.Steps.Add(DeployStep.Done("Venue (PICO)", StepStatus.Success, @"Copié vers C:\Venue\Pico\paris.json"));
            vm.Steps.Add(DeployStep.Done("Configs", StepStatus.Success, @"12 fichier(s) copié(s) vers C:\Configs\Space Mission"));
            vm.Steps.Add(DeployStep.Done("Monitoring", StepStatus.Error, @"Dossier drive introuvable : G:\Drive\Monitoring\2.1.0"));
            vm.Steps.Add(new DeployStep("Check-in") { Status = StepStatus.Running, Message = "En cours…" });
            Pump();
            Check(vm.DeployStages.Count == 9 && vm.SelectedDeployStage == DeployStage.All, "liste des étapes de Deploy", errors);
            var stageCombo = FindAll<ComboBox>(main).FirstOrDefault(c => c.ItemsSource == vm.DeployStages);
            if (stageCombo is null) errors.Add("Échec : liste des étapes introuvable à côté de Deploy");
            else
            {
                stageCombo.SelectedIndex = 4; Pump();
                Check(vm.SelectedDeployStage == DeployStage.Monitoring, $"sélection de l'étape (valeur : {vm.SelectedDeployStage})", errors);
                stageCombo.SelectedIndex = 0; Pump();
            }
            Capture(main, Path.Combine(outputFolder, "01-main.png"));

            // Boutons principaux : visibles, dans la fenêtre, sans chevauchement
            {
                var names = new[] { "▶  Deploy", "✔  Check", "🚀  Launch", "💾  Enregistrer", "Annuler les modifications" };
                var mainButtons = FindAll<Button>(main).Where(b => b.IsVisible && b.Content is string c && names.Contains(c))
                    .Select(b => (Name: (string)b.Content, Rect: new Rect(b.TranslatePoint(new Point(0, 0), main), new Size(b.ActualWidth, b.ActualHeight)))).ToList();
                Check(mainButtons.Count == names.Length, $"boutons principaux trouvés ({string.Join(", ", mainButtons.Select(b => b.Name))})", errors);
                var content = (FrameworkElement)main.Content;
                foreach (var b in mainButtons)
                    Check(b.Rect.Right <= content.ActualWidth + 1, $"bouton « {b.Name} » entièrement visible", errors);
                for (var i = 0; i < mainButtons.Count; i++)
                    for (var j = i + 1; j < mainButtons.Count; j++)
                    {
                        var inter = Rect.Intersect(mainButtons[i].Rect, mainButtons[j].Rect);
                        Check(inter.IsEmpty || inter.Width < 1, $"« {mainButtons[i].Name} » et « {mainButtons[j].Name} » ne se chevauchent pas", errors);
                    }
            }

            // Launch : grisé tant qu'aucun Check n'a réussi ; un Check en échec le laisse grisé
            Check(!vm.LaunchCommand.CanExecute(null), "Launch grisé avant Check", errors);
            Check(vm.DeployedInfo.Contains("Check nécessaire"), $"texte d'état Launch ({vm.DeployedInfo})", errors);
            vm.CheckCommand.Execute(null);
            var until = DateTime.UtcNow.AddSeconds(60);
            do { Pump(); Thread.Sleep(100); } while (vm.IsBusy && DateTime.UtcNow < until);
            Check(!vm.IsBusy, "le Check se termine", errors);
            Check(vm.Steps.Any(st => st.Title == "Check en échec"), $"Check en échec attendu sur les données de démo ({string.Join(" | ", vm.Steps.Select(st => st.Title + ":" + st.Status))})", errors);
            Check(vm.Steps.Any(st => st.Title.StartsWith("Check : Venue")) && vm.Steps.Any(st => st.Title.StartsWith("Check : casque")),
                "le Check couvre Venue et casques", errors);
            Check(!vm.LaunchCommand.CanExecute(null), "Launch toujours grisé après un Check en échec", errors);
            Capture(main, Path.Combine(outputFolder, "01b-check.png"));

            // Changement d'expérience : la liste des builds suit
            vm.Current!.Experience = "Jungle";
            Pump();
            Check(vm.BuildVersions.SequenceEqual(["2.0"]), "builds Jungle", errors);
            Check(vm.Current.BuildVersion == "", "build réinitialisé quand l'expérience change", errors);
            vm.IsDirty = false;

            // Scénario réel souris/clavier jusqu'à l'enregistrement sur disque
            vm.IsDirty = false;
            var info = new List<string>();
            RealInputTest.Run(vm, store, errors, info);
            File.WriteAllLines(Path.Combine(outputFolder, "real-input.log"), info);
            foreach (var line in info) Console.WriteLine(line);

            // Paramètres : chaque onglet
            var svm = new SettingsViewModel(Json.Clone(settings), store);
            var sw = new SettingsWindow { DataContext = svm, Owner = main };
            sw.Show();
            var tabs = FindChild<TabControl>(sw)!;
            var wa = SystemParameters.WorkArea;
            foreach (var win in new Window[] { main, sw })
                Check(win.Left >= wa.Left - 1 && win.Top >= wa.Top - 1 && win.Left + win.ActualWidth <= wa.Right + 1 && win.Top + win.ActualHeight <= wa.Bottom + 1,
                    $"fenêtre {win.GetType().Name} hors écran ({win.Left:0},{win.Top:0} {win.ActualWidth:0}x{win.ActualHeight:0} ; écran {wa.Width:0}x{wa.Height:0})", errors);
            // Boutons de la fenêtre Paramètres : visibles et sans chevauchement (OK était recouvert par Annuler sur petit écran)
            var swButtons = FindAll<Button>(sw).Where(b => b.IsVisible && b.Content is string s && (s == "OK" || s == "Annuler" || s.StartsWith("Importer") || s.StartsWith("Exporter")))
                .Select(b => (Name: (string)b.Content, Rect: new Rect(b.PointToScreen(new Point(0, 0)), new Size(b.ActualWidth, b.ActualHeight)))).ToList();
            Check(swButtons.Count == 4, $"4 boutons du bas des paramètres trouvés ({swButtons.Count})", errors);
            for (var i = 0; i < swButtons.Count; i++)
            {
                for (var j = i + 1; j < swButtons.Count; j++)
                {
                    var inter = Rect.Intersect(swButtons[i].Rect, swButtons[j].Rect);
                    Check(inter.IsEmpty || inter.Width < 1, $"boutons « {swButtons[i].Name} » et « {swButtons[j].Name} » ne se chevauchent pas", errors);
                }
                Check(swButtons[i].Rect.Right <= wa.Right + 1, $"bouton « {swButtons[i].Name} » visible à l'écran", errors);
            }
            CheckGridEditing(tabs, svm, errors);
            for (var i = 0; i < tabs.Items.Count; i++)
            {
                tabs.SelectedIndex = i;
                Pump();
                var header = ((TabItem)tabs.Items[i]).Header?.ToString() ?? i.ToString();
                Capture(sw, Path.Combine(outputFolder, $"02-settings-{i}-{Safe(header)}.png"));
            }
            sw.Close();

            // Popup casques
            Check(vm.DaemonVersions.SequenceEqual(["", "1.2", "1.1"]), $"liste des daemons du profil ({string.Join("|", vm.DaemonVersions)})", errors);
            var hvm = new HeadsetViewModel(new DemoAdb(), profile, settings, withBuild: true, withDaemon: true);
            Check(hvm.BuildInfo.Contains("daemon 1.2"), "fenêtre casques : daemon annoncé", errors);
            var hw = new HeadsetWindow { DataContext = hvm, Owner = main };
            hw.Show();
            Pump(); Thread.Sleep(300); Pump();
            Check(hvm.Devices.Count == 3, "3 casques attendus", errors);
            Check(hvm.Devices.Count(d => d.IsSelected) == 2, "seuls les casques prêts sont pré-sélectionnés", errors);
            Check(hvm.InstallCommand.CanExecute(null), "Installer doit être actif", errors);
            Capture(hw, Path.Combine(outputFolder, "03-headsets.png"));
            hw.Close();
            main.Close();
        }
        catch (Exception ex)
        {
            errors.Add("Exception : " + ex);
        }

        File.WriteAllLines(Path.Combine(outputFolder, "smoke.log"),
            errors.Count == 0 ? ["OK"] : errors);
        try { Directory.Delete(data, true); } catch { }
        return errors.Count == 0 ? 0 : 1;
    }

    /// <summary>
    /// Régression : les valeurs saisies dans les tableaux (chemins drive, listes déroulantes)
    /// doivent arriver dans les paramètres et survivre à un changement d'onglet.
    /// </summary>
    private static void CheckGridEditing(TabControl tabs, SettingsViewModel svm, List<string> errors)
    {
        int Tab(string header) => tabs.Items.Cast<TabItem>().ToList().FindIndex(t => (t.Header as string) == header);
        var mon = svm.Settings.Monitoring;

        tabs.SelectedIndex = Tab("Monitoring"); Pump();
        var grid = FindAll<DataGrid>(tabs).FirstOrDefault();
        var boxes = grid is null ? [] : FindAll<GestionnaireConfig.App.Controls.PathBox>(grid).ToList();
        if (boxes.Count < 2) { errors.Add($"Échec : PathBox du tableau Monitoring introuvables ({boxes.Count})"); return; }

        // saisie clavier dans la zone de texte
        FindAll<TextBox>(boxes[0]).First().Text = @"G:\Test\Saisi";
        // bouton « … » : il affecte directement PathBox.Path
        boxes[1].Path = @"G:\Test\Parcouru";
        Pump();
        Check(mon.Versions[0].DriveFolder == @"G:\Test\Saisi", $"chemin saisi dans le tableau non enregistré (valeur : '{mon.Versions[0].DriveFolder}')", errors);
        Check(mon.Versions[1].DriveFolder == @"G:\Test\Parcouru", $"chemin choisi via « … » non enregistré (valeur : '{mon.Versions[1].DriveFolder}')", errors);

        tabs.SelectedIndex = Tab("Général"); Pump();
        tabs.SelectedIndex = Tab("Monitoring"); Pump();
        Check(mon.Versions[0].DriveFolder == @"G:\Test\Saisi", "chemin perdu après changement d'onglet", errors);

        // liste déroulante « Expérience » du tableau des builds
        tabs.SelectedIndex = Tab("Builds (APK casques)"); Pump();
        var combo = FindAll<ComboBox>(tabs).FirstOrDefault();
        if (combo is null) errors.Add("Échec : liste Expérience des builds introuvable");
        else
        {
            var lire = FindAll<Button>(tabs).Count(b => (b.Content as string) == "Lire");
            Check(lire == svm.Settings.Builds.Count, $"un bouton « Lire » par ligne de build attendu ({lire}/{svm.Settings.Builds.Count})", errors);
            Check(svm.ReadPackageCommand.CanExecute(svm.Settings.Builds[0]) && svm.PickApkCommand.CanExecute(svm.Settings.Builds[0]),
                "commandes Lire / Choisir l'APK", errors);
            combo.SelectedIndex = 1; Pump();
            Check(svm.Settings.Builds[0].Experience == "Jungle", $"expérience du build non enregistrée (valeur : '{svm.Settings.Builds[0].Experience}')", errors);
        }

        // opérateur d'une règle de compatibilité
        tabs.SelectedIndex = Tab("Compatibilité"); Pump();
        var ruleCombos = FindAll<ComboBox>(tabs).ToList();
        if (ruleCombos.Count < 3) errors.Add("Échec : listes des règles introuvables");
        else
        {
            // Expérience active seulement pour Build : règle 0 = Monitoring, règle 1 = Build (données d'exemple)
            var expCombos = ruleCombos.Where(c => c.IsEditable).ToList();
            Check(expCombos.Count >= 4 && !expCombos[0].IsEnabled && expCombos[2].IsEnabled,
                "liste Expérience des règles : désactivée hors Build, active pour Build", errors);
            svm.Settings.CompatibilityRules[1].SourceComponent = ComponentKind.Server; Pump();
            Check(svm.Settings.CompatibilityRules[1].SourceExperience == "" && !expCombos[2].IsEnabled,
                "expérience effacée et désactivée quand le composant n'est plus Build", errors);
            ruleCombos[2].SelectedItem = VersionOperator.Less; Pump();
            Check(svm.Settings.CompatibilityRules[0].SourceOperator == VersionOperator.Less,
                $"opérateur de règle non enregistré (valeur : {svm.Settings.CompatibilityRules[0].SourceOperator})", errors);
        }
    }

    private static IEnumerable<T> FindAll<T>(DependencyObject parent) where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var c = VisualTreeHelper.GetChild(parent, i);
            if (c is T t) yield return t;
            foreach (var r in FindAll<T>(c)) yield return r;
        }
    }

    private static void Check(bool condition, string what, List<string> errors)
    {
        if (!condition) errors.Add("Échec : " + what);
    }

    private static void Pump()
    {
        for (var i = 0; i < 3; i++)
            Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
    }

    private static string Safe(string s) => new(s.Select(c => char.IsLetterOrDigit(c) ? c : '_').ToArray());

    private static void Capture(Window w, string file)
    {
        w.UpdateLayout();
        var content = (FrameworkElement)w.Content;
        var width = (int)Math.Ceiling(content.ActualWidth);
        var height = (int)Math.Ceiling(content.ActualHeight);
        if (width <= 0 || height <= 0) return;
        var bmp = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.DrawRectangle(w.Background ?? Brushes.White, null, new Rect(0, 0, width, height));
            dc.DrawRectangle(new VisualBrush(content), null, new Rect(0, 0, width, height));
        }
        bmp.Render(visual);
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(bmp));
        using var fs = File.Create(file);
        enc.Save(fs);
    }

    private static T? FindChild<T>(DependencyObject parent) where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var c = VisualTreeHelper.GetChild(parent, i);
            if (c is T t) return t;
            if (FindChild<T>(c) is { } r) return r;
        }
        return null;
    }

    private static AppSettings DemoSettings()
    {
        var s = new AppSettings
        {
            AdbPath = @"C:\platform-tools\adb.exe",
            VenueTargetHtc = @"C:\Venue\Htc", VenueTargetPico = @"C:\Venue\Pico", VenueTargetFileName = "venue.json",
            ConfigRoot = @"C:\Configs"
        };
        s.Experiences.Add(new ExperienceDefinition { Name = "Space Mission" });
        s.Experiences.Add(new ExperienceDefinition { Name = "Jungle" });
        s.Monitoring.TargetFolder = @"C:\Apps\Monitoring";
        s.Monitoring.Versions.Add(new AppVersion { Version = "2.0.0", DriveFolder = @"G:\Drive\Monitoring\2.0.0", ExeName = "Monitoring.exe" });
        s.Monitoring.Versions.Add(new AppVersion { Version = "2.1.0", DriveFolder = @"G:\Drive\Monitoring\2.1.0", ExeName = "Monitoring.exe" });
        s.CheckIn.TargetFolder = @"C:\Apps\CheckIn";
        s.CheckIn.Versions.Add(new AppVersion { Version = "1.4", DriveFolder = @"G:\Drive\CheckIn\1.4", ExeName = "CheckIn.exe" });
        s.Server.TargetFolder = @"C:\Apps\Server";
        s.Server.Versions.Add(new AppVersion { Version = "3.0.2", DriveFolder = @"G:\Drive\Server\3.0.2", ExeName = "Server.exe" });
        s.Server.Versions.Add(new AppVersion { Version = "3.1.0", DriveFolder = @"G:\Drive\Server\3.1.0", ExeName = "Server.exe" });
        s.Builds.Add(new BuildVersion { Experience = "Space Mission", Version = "1.5", DriveFolder = @"G:\Drive\Builds\Space", ApkName = "space-1.5.apk" });
        s.Builds.Add(new BuildVersion { Experience = "Space Mission", Version = "1.6", DriveFolder = @"G:\Drive\Builds\Space", ApkName = "space-1.6.apk" });
        s.Builds.Add(new BuildVersion { Experience = "Jungle", Version = "2.0", DriveFolder = @"G:\Drive\Builds\Jungle", ApkName = "jungle.apk" });
        s.Daemons.Add(new BuildVersion { Version = "1.1", DriveFolder = @"G:\Drive\Daemon\1.1", ApkName = "daemon.apk", PackageOverride = "com.LucidRealities.Daemon" });
        s.Daemons.Add(new BuildVersion { Version = "1.2", DriveFolder = @"G:\Drive\Daemon\1.2", ApkName = "daemon.apk", PackageOverride = "com.LucidRealities.Daemon" });
        s.CompatibilityRules.Add(new CompatibilityRule
        {
            SourceComponent = ComponentKind.Monitoring, SourceOperator = VersionOperator.GreaterOrEqual, SourceVersion = "2.1",
            TargetComponent = ComponentKind.Server, TargetOperator = VersionOperator.GreaterOrEqual, TargetVersion = "3.1", Comment = "Nouveau protocole"
        });
        s.CompatibilityRules.Add(new CompatibilityRule
        {
            SourceComponent = ComponentKind.Build, SourceExperience = "Jungle", SourceOperator = VersionOperator.Any,
            TargetComponent = ComponentKind.Server, TargetOperator = VersionOperator.LessOrEqual, TargetVersion = "3.0.2"
        });
        return s;
    }
}
