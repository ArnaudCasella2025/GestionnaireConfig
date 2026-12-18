using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using GestionnaireConfig.App.ViewModels;
using GestionnaireConfig.App.Views;
using GestionnaireConfig.Core.Models;
using GestionnaireConfig.Core.Services;

namespace GestionnaireConfig.App;

/// <summary>
/// « --captures &lt;dossier&gt; » : produit les captures d'écran du tutoriel (données de démonstration,
/// dossier de données temporaire : les vrais paramètres ne sont jamais touchés).
/// Les éléments commentés sont entourés en rouge.
/// </summary>
public static class TutorialCaptures
{
    private const double Scale = 2;   // images nettes (192 dpi)

    public static bool IsRunning { get; private set; }
    public static List<string> Errors { get; } = new();

    private sealed class DemoAdb : IAdbClient
    {
        public Task<IReadOnlyList<AdbDevice>> GetDevicesAsync(CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<AdbDevice>>(
            [
                new("PA7L10MGF2080123A", "device", "Pico 4 Ultra", "A9210"),
                new("PA7L10MGF2080456B", "device", "Pico 4 Ultra", "A9210"),
                new("FA4BM3N00012", "unauthorized", "", "")
            ]);
        public Task<bool> IsPackageInstalledAsync(string s, string p, CancellationToken ct = default) => Task.FromResult(true);
        public Task UninstallAsync(string s, string p, CancellationToken ct = default) => Task.CompletedTask;
        public Task InstallAsync(string s, string a, CancellationToken ct = default) => Task.CompletedTask;
        public Task<string> ShellAsync(string s, string c, CancellationToken ct = default) => Task.FromResult("");
        public Task<InstalledApp?> GetInstalledAppAsync(string s, string p, CancellationToken ct = default) => Task.FromResult<InstalledApp?>(null);
    }

    public static int Run(string outputFolder)
    {
        IsRunning = true;
        Application.Current.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        Directory.CreateDirectory(outputFolder);
        var log = Errors;
        Environment.SetEnvironmentVariable(SettingsStore.DataFolderVariable,
            Path.Combine(Path.GetTempPath(), "gc-captures-" + Guid.NewGuid().ToString("N")));
        try
        {
            var store = new SettingsStore();
            var settings = DemoSettings();
            store.Save(settings);
            var profiles = new ProfileStore(store.ResolveProfilesFolder(settings));
            var profile = new Profile
            {
                Name = "Darwin-Testv0.8.28", Experience = "Darwin", Device = DeviceType.PICO,
                VenueSourceFile = @"G:\Drive partagés\Studio\Configs\Venue\RoomSetup.json",
                ConfigSourceFolder = @"G:\Drive partagés\Studio\Configs\Experiences\Darwin",
                MonitoringVersion = "2.0.4", CheckInVersion = "2.0.4", ServerVersion = "0.4.0", BuildVersion = "0.8.28", DaemonVersion = "0.4.0"
            };
            profiles.Save(profile);
            profiles.Save(new Profile { Name = "Darwin-Demo", Experience = "Darwin", Device = DeviceType.HTC });
            profiles.Save(new Profile { Name = "Monet", Experience = "Monet", Device = DeviceType.PICO });

            var main = new MainWindow();
            Application.Current.MainWindow = main;
            main.Show();
            var vm = (MainViewModel)main.DataContext;
            vm.SelectedEntry = vm.Profiles.First(p => p.Name == profile.Name);
            Pump();

            Button Btn(string text) => FindAll<Button>(main).First(b => b.Content as string == text);
            var stageCombo = FindAll<ComboBox>(main).First(c => c.ItemsSource == vm.DeployStages);
            var profileList = FindAll<ListBox>(main).First();
            var info = FindAll<TextBlock>(main).First(t => t.Text == vm.DeployedInfo);

            // 1. Écran principal
            Capture(main, outputFolder, "01-ecran-principal.png");
            Capture(main, outputFolder, "02-profils.png", profileList, Btn("💾  Enregistrer"));

            // 2. Liste des étapes de Deploy (menu ouvert)
            stageCombo.IsDropDownOpen = true;
            Pump(); Thread.Sleep(300); Pump();
            Capture(main, outputFolder, "03-etapes-deploy.png", stageCombo);
            stageCombo.IsDropDownOpen = false;
            Pump();

            // 3. Deploy en cours (avancement de copie)
            vm.Steps.Clear();
            vm.Steps.Add(DeployStep.Done("Vérification des compatibilités", StepStatus.Success, "Aucune incompatibilité détectée."));
            vm.Steps.Add(DeployStep.Done("Venue (PICO)", StepStatus.Success, @"Copié vers C:\Users\studio\AppData\LocalLow\Studio\Server\Venue\RoomSetup.json"));
            vm.Steps.Add(DeployStep.Done("Configs", StepStatus.Success, @"5 fichier(s) copié(s) vers C:\Users\studio\AppData\LocalLow\Studio\Server\Experiences\Darwin — PackageVersion = 0.8.28"));
            vm.Steps.Add(DeployStep.Done("Monitoring", StepStatus.Success, @"Version 2.0.4 : 191 fichier(s) copié(s) vers C:\Users\studio\Documents\Monitoring"));
            vm.Steps.Add(new DeployStep("Check-in") { Status = StepStatus.Running, Message = "Copie 45 % — 86/191 fichier(s), 210 / 466 Mo — UnityPlayer.dll" });
            Pump();
            Capture(main, outputFolder, "04-deploy-en-cours.png", FindAll<ItemsControl>(main).First(i => i.ItemsSource == vm.Steps));

            // 4. Fenêtre des casques
            var hvm = new HeadsetViewModel(new DemoAdb(), profile, settings, withBuild: true, withDaemon: true);
            var hw = new HeadsetWindow { DataContext = hvm, Owner = main };
            hw.Show();
            WaitFor(() => hvm.Devices.Count > 0);
            Capture(hw, outputFolder, "05-casques.png");
            hw.Close();

            // 5. Deploy terminé
            vm.Steps.RemoveAt(vm.Steps.Count - 1);
            vm.Steps.Add(DeployStep.Done("Check-in", StepStatus.Success, @"Version 2.0.4 : 188 fichier(s) copié(s) vers C:\Users\studio\Documents\CheckIn"));
            vm.Steps.Add(DeployStep.Done("Serveur", StepStatus.Success, @"Version 0.4.0 : 203 fichier(s) copié(s) vers C:\Users\studio\Documents\Serveur"));
            vm.Steps.Add(DeployStep.Done("Lecture du package APK", StepStatus.Success, "com.Studio.Darwin  (Darwin_0.8.28.apk)"));
            foreach (var h in new[] { "Pico 4 Ultra [PA7L10MGF2080123A]", "Pico 4 Ultra [PA7L10MGF2080456B]" })
            {
                vm.Steps.Add(DeployStep.Done($"Casque {h} : désinstallation", StepStatus.Success, "com.Studio.Darwin désinstallé."));
                vm.Steps.Add(DeployStep.Done($"Casque {h} : installation", StepStatus.Success, "Darwin_0.8.28.apk installé."));
            }
            vm.Steps.Add(DeployStep.Done("Daemon : lecture du package", StepStatus.Success, "com.LucidRealities.Daemon  (Daemon_0.4.0.apk)"));
            foreach (var h in new[] { "Pico 4 Ultra [PA7L10MGF2080123A]", "Pico 4 Ultra [PA7L10MGF2080456B]" })
            {
                vm.Steps.Add(DeployStep.Done($"Casque {h} : installation du daemon", StepStatus.Success, "Daemon_0.4.0.apk installé."));
                vm.Steps.Add(DeployStep.Done($"Casque {h} : droits du daemon", StepStatus.Success, "5/5 commande(s) réussie(s)."));
            }
            vm.Steps.Add(DeployStep.Done("Déploiement terminé", StepStatus.Success, "Toutes les étapes se sont bien déroulées. Cliquez sur Check pour vérifier puis activer Launch."));
            Pump();
            Capture(main, outputFolder, "06-deploy-termine.png");

            // 6. Check en échec
            vm.Steps.Clear();
            vm.Steps.Add(DeployStep.Done("Check : compatibilité des versions", StepStatus.Success, "Aucune incompatibilité."));
            vm.Steps.Add(DeployStep.Done("Check : Venue (PICO)", StepStatus.Success, @"Identique : C:\Users\studio\AppData\LocalLow\Studio\Server\Venue\RoomSetup.json"));
            vm.Steps.Add(DeployStep.Done("Check : Configs", StepStatus.Error, @"1 différent(s) : Gameplay.json (C:\Users\studio\AppData\LocalLow\Studio\Server\Experiences\Darwin)"));
            vm.Steps.Add(DeployStep.Done("Check : Monitoring", StepStatus.Success, "Version 2.0.4 en place (191 fichier(s) conformes)"));
            vm.Steps.Add(DeployStep.Done("Check : Check-in", StepStatus.Success, "Version 2.0.4 en place (188 fichier(s) conformes)"));
            vm.Steps.Add(DeployStep.Done("Check : Serveur", StepStatus.Success, "Version 0.4.0 en place (203 fichier(s) conformes)"));
            vm.Steps.Add(DeployStep.Done("Check : casque Pico 4 Ultra [PA7L10MGF2080123A] — build Darwin 0.8.28", StepStatus.Success, "0.8.28 (code 128) conforme (com.Studio.Darwin)."));
            vm.Steps.Add(DeployStep.Done("Check : casque Pico 4 Ultra [PA7L10MGF2080456B] — build Darwin 0.8.28", StepStatus.Error, "Installé : 0.8.27 (code 127) — attendu : 0.8.28 (code 128) (com.Studio.Darwin)."));
            vm.Steps.Add(DeployStep.Done("Check : casque FA4BM3N00012", StepStatus.Warning, "Non autorisé (accepter le débogage USB dans le casque) : non vérifié."));
            vm.Steps.Add(DeployStep.Done("Check en échec", StepStatus.Error, "2 contrôle(s) en erreur : Launch reste grisé."));
            Pump();
            Capture(main, outputFolder, "07-check-echec.png", Btn("✔  Check"), Btn("🚀  Launch"));

            // 7. Check réussi : Launch disponible
            vm.Steps.Clear();
            vm.Steps.Add(DeployStep.Done("Check : compatibilité des versions", StepStatus.Success, "Aucune incompatibilité."));
            vm.Steps.Add(DeployStep.Done("Check : Venue (PICO)", StepStatus.Success, @"Identique : C:\Users\studio\AppData\LocalLow\Studio\Server\Venue\RoomSetup.json"));
            vm.Steps.Add(DeployStep.Done("Check : Configs", StepStatus.Success, @"5 fichier(s) identique(s) (C:\Users\studio\AppData\LocalLow\Studio\Server\Experiences\Darwin)"));
            vm.Steps.Add(DeployStep.Done("Check : Monitoring", StepStatus.Success, "Version 2.0.4 en place (191 fichier(s) conformes)"));
            vm.Steps.Add(DeployStep.Done("Check : Check-in", StepStatus.Success, "Version 2.0.4 en place (188 fichier(s) conformes)"));
            vm.Steps.Add(DeployStep.Done("Check : Serveur", StepStatus.Success, "Version 0.4.0 en place (203 fichier(s) conformes)"));
            foreach (var h in new[] { "PA7L10MGF2080123A", "PA7L10MGF2080456B" })
            {
                vm.Steps.Add(DeployStep.Done($"Check : casque Pico 4 Ultra [{h}] — build Darwin 0.8.28", StepStatus.Success, "0.8.28 (code 128) conforme (com.Studio.Darwin)."));
                vm.Steps.Add(DeployStep.Done($"Check : casque Pico 4 Ultra [{h}] — daemon 0.4.0", StepStatus.Success, "0.4.0 (code 40) conforme (com.LucidRealities.Daemon)."));
            }
            vm.Steps.Add(DeployStep.Done("Check réussi", StepStatus.Success, "Launch disponible pendant 15 min."));
            vm.MarkCheckPassedForCaptures();
            Pump();
            info = FindAll<TextBlock>(main).First(t => t.Text == vm.DeployedInfo);
            Capture(main, outputFolder, "08-check-ok.png", Btn("🚀  Launch"), info);

            // 8. Launch
            vm.Steps.Clear();
            vm.Steps.Add(DeployStep.Done("Lancement Serveur", StepStatus.Success, @"C:\Users\studio\Documents\Serveur\Server.exe lancé."));
            vm.Steps.Add(DeployStep.Done("Lancement Monitoring", StepStatus.Success, @"C:\Users\studio\Documents\Monitoring\Monitoring.exe lancé."));
            vm.Steps.Add(DeployStep.Done("Lancement Check-in", StepStatus.Success, @"C:\Users\studio\Documents\CheckIn\CheckIn.exe lancé."));
            vm.Steps.Add(DeployStep.Done("Casque Pico 4 Ultra [PA7L10MGF2080123A] : lancement du daemon", StepStatus.Success, "com.LucidRealities.Daemon lancé."));
            vm.Steps.Add(DeployStep.Done("Casque Pico 4 Ultra [PA7L10MGF2080456B] : lancement du daemon", StepStatus.Success, "com.LucidRealities.Daemon lancé."));
            Pump();
            Capture(main, outputFolder, "09-launch.png");

            // 9. Paramètres : chaque onglet
            var svm = new SettingsViewModel(Json.Clone(settings), store);
            var sw = new SettingsWindow { DataContext = svm, Owner = main };
            sw.Show();
            Pump();
            var tabs = FindAll<TabControl>(sw).First();
            for (var i = 0; i < tabs.Items.Count; i++)
            {
                tabs.SelectedIndex = i;
                Pump(); Thread.Sleep(150); Pump();
                var header = ((TabItem)tabs.Items[i]).Header?.ToString() ?? i.ToString();
                Capture(sw, outputFolder, $"{10 + i}-parametres-{Safe(header)}.png");
            }
            sw.Close();
            main.Close();
            if (log.Count == 0) log.Add("OK");
        }
        catch (Exception ex)
        {
            log.Add("Exception : " + ex);
        }
        File.WriteAllLines(Path.Combine(outputFolder, "captures.log"), log);
        return log.Count == 1 && log[0] == "OK" ? 0 : 1;
    }

    private static AppSettings DemoSettings()
    {
        const string drive = @"G:\Drive partagés\Studio\Builds";
        var s = new AppSettings
        {
            AdbPath = @"C:\Users\studio\AppData\Local\Android\Sdk\platform-tools\adb.exe",
            LaunchValidityMinutes = 5,
            VenueTargetHtc = @"C:\Users\studio\AppData\LocalLow\Studio\Server\Venue",
            VenueTargetPico = @"C:\Users\studio\AppData\LocalLow\Studio\Server\Venue",
            ConfigRoot = @"C:\Users\studio\AppData\LocalLow\Studio\Server\Experiences"
        };
        s.Experiences.Add(new ExperienceDefinition { Name = "Darwin" });
        s.Experiences.Add(new ExperienceDefinition { Name = "Monet" });
        void App(ComponentSettings c, string folder, string name, string exe, params string[] versions)
        {
            c.TargetFolder = $@"C:\Users\studio\Documents\{folder}";
            foreach (var v in versions) c.Versions.Add(new AppVersion { Version = v, DriveFolder = $@"{drive}\{name}\{v}", ExeName = exe });
        }
        App(s.Monitoring, "Monitoring", "Monitoring", "Monitoring.exe", "2.0.3", "2.0.4");
        App(s.CheckIn, "CheckIn", "CheckIn", "CheckIn.exe", "2.0.3", "2.0.4");
        App(s.Server, "Serveur", "Serveur", "Server.exe", "0.4.0-dev1", "0.4.0-rc1", "0.4.0");
        foreach (var v in new[] { "0.8.27", "0.8.28" })
            s.Builds.Add(new BuildVersion { Experience = "Darwin", Version = v, DriveFolder = $@"{drive}\Darwin", ApkName = $"Darwin_{v}.apk", PackageOverride = "com.Studio.Darwin" });
        s.Builds.Add(new BuildVersion { Experience = "Monet", Version = "1.2", DriveFolder = $@"{drive}\Monet", ApkName = "Monet_1.2.apk", PackageOverride = "com.Studio.Monet" });
        foreach (var v in new[] { "0.3.2", "0.4.0" })
            s.Daemons.Add(new BuildVersion { Version = v, DriveFolder = $@"{drive}\Daemon", ApkName = $"Daemon_{v}.apk", PackageOverride = "com.LucidRealities.Daemon" });
        s.CompatibilityRules.Add(new CompatibilityRule
        {
            SourceComponent = ComponentKind.Server, SourceOperator = VersionOperator.GreaterOrEqual, SourceVersion = "0.4.0-dev1",
            TargetComponent = ComponentKind.Monitoring, TargetOperator = VersionOperator.Equal, TargetVersion = "2.0.3"
        });
        s.CompatibilityRules.Add(new CompatibilityRule
        {
            SourceComponent = ComponentKind.Server, SourceOperator = VersionOperator.GreaterOrEqual, SourceVersion = "0.4.0",
            TargetComponent = ComponentKind.Monitoring, TargetOperator = VersionOperator.Equal, TargetVersion = "2.0.4", Comment = "Palier release"
        });
        s.CompatibilityRules.Add(new CompatibilityRule
        {
            SourceComponent = ComponentKind.Build, SourceExperience = "Darwin", SourceOperator = VersionOperator.GreaterOrEqual, SourceVersion = "0.8.28",
            TargetComponent = ComponentKind.Daemon, TargetOperator = VersionOperator.GreaterOrEqual, TargetVersion = "0.4.0"
        });
        return s;
    }

    // ---- Outils ----
    private static void Pump()
    {
        for (var i = 0; i < 3; i++)
            Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
    }

    private static void WaitFor(Func<bool> condition)
    {
        var until = DateTime.UtcNow.AddSeconds(10);
        do { Pump(); Thread.Sleep(50); } while (!condition() && DateTime.UtcNow < until);
        Pump();
    }

    private static string Safe(string s) =>
        new string(s.ToLowerInvariant().Normalize(System.Text.NormalizationForm.FormD)
            .Where(c => char.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.NonSpacingMark)
            .Select(c => char.IsLetterOrDigit(c) ? c : '-').ToArray()).Trim('-').Replace("--", "-");

    private static IEnumerable<T> FindAll<T>(DependencyObject parent) where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var c = VisualTreeHelper.GetChild(parent, i);
            if (c is T t) yield return t;
            foreach (var r in FindAll<T>(c)) yield return r;
        }
    }

    /// <summary>Capture le contenu de la fenêtre (et le menu déroulant ouvert éventuel), éléments signalés entourés en rouge.</summary>
    private static void Capture(Window w, string folder, string file, params FrameworkElement[] highlight)
    {
        w.UpdateLayout();
        var content = (FrameworkElement)w.Content;
        var width = Math.Ceiling(content.ActualWidth);
        var height = Math.Ceiling(content.ActualHeight);
        if (width <= 0 || height <= 0) return;

        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.DrawRectangle(w.Background ?? Brushes.White, null, new Rect(0, 0, width, height));
            dc.DrawRectangle(new VisualBrush(content), null, new Rect(0, 0, width, height));

            // Menus déroulants ouverts (ils vivent dans une fenêtre à part)
            foreach (var combo in FindAll<ComboBox>(w).Where(c => c.IsDropDownOpen))
            {
                if (combo.Template.FindName("PART_Popup", combo) is not Popup { Child: FrameworkElement child }) continue;
                var at = combo.TranslatePoint(new Point(0, combo.ActualHeight), content);
                var r = new Rect(at, new Size(child.ActualWidth, child.ActualHeight));
                dc.DrawRectangle(new VisualBrush(child), null, r);
            }

            var pen = new Pen(new SolidColorBrush(Color.FromRgb(0xE0, 0x1E, 0x2B)), 3);
            foreach (var el in highlight)
            {
                var p = el.TranslatePoint(new Point(0, 0), content);
                var r = new Rect(p, new Size(el.ActualWidth, el.ActualHeight));
                r.Inflate(4, 4);
                // Menu ouvert : le cadre englobe aussi la liste
                if (el is ComboBox { IsDropDownOpen: true } cb && cb.Template.FindName("PART_Popup", cb) is Popup { Child: FrameworkElement pc })
                    r.Union(new Rect(cb.TranslatePoint(new Point(0, cb.ActualHeight), content), new Size(pc.ActualWidth, pc.ActualHeight)));
                dc.DrawRoundedRectangle(null, pen, r, 6, 6);
            }
        }

        var bmp = new RenderTargetBitmap((int)(width * Scale), (int)(height * Scale), 96 * Scale, 96 * Scale, PixelFormats.Pbgra32);
        bmp.Render(visual);
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(bmp));
        using var fs = File.Create(Path.Combine(folder, file));
        enc.Save(fs);
    }
}
